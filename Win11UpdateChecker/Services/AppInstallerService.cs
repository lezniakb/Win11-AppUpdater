using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record InstallRequest(
    AppEntry App,
    string TargetFolder,
    bool AddToUserPath,
    bool UsePortableDirectDownload,
    bool CreateStartMenuShortcut = true,
    bool CreateDesktopShortcut = true);

public sealed class AppInstallerService
{
    private readonly WingetService _wingetService;
    private readonly VersionCheckService? _versionCheckService;
    private readonly HttpClient _httpClient;
    private readonly HttpClient _noRedirectHttpClient;

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, UIntPtr wParam, string lParam,
        uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private static readonly IntPtr HWND_BROADCAST = new(0xffff);

    public AppInstallerService(WingetService wingetService, VersionCheckService? versionCheckService = null)
    {
        _wingetService = wingetService;
        _versionCheckService = versionCheckService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));

        _noRedirectHttpClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        })
        {
            Timeout = TimeSpan.FromMinutes(10)
        };
        _noRedirectHttpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));
    }

    public async Task<(bool Success, string Message)> UpdateExistingAppAsync(
        AppEntry app,
        AppSettings settings,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        app.IsBusy = true;
        try
        {
            // 1. Direct command updater (e.g. wsl --update)
            if (app.UpdateMethod == AppUpdateMethod.DirectCommand && !string.IsNullOrWhiteSpace(app.SelfUpdateCommand))
            {
                onLog?.Invoke($"Updating {app.Name} via '{app.SelfUpdateCommand} {app.SelfUpdateArgs}'...");
                var res = await ProcessRunner.RunAsync(app.SelfUpdateCommand, app.SelfUpdateArgs ?? string.Empty, timeoutMs: 300_000, onOutputLine: onLog, cancellationToken: ct);
                return res.ExitCode == 0
                    ? (true, $"{app.Name} updated successfully.")
                    : (false, $"Update failed for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure(app.SelfUpdateCommand, app.SelfUpdateArgs ?? string.Empty, res)}");
            }

            // 2. Portable self-updater (e.g. yt-dlp -U)
            if (app.IsPortable && !string.IsNullOrWhiteSpace(app.SelfUpdateCommand) && !string.IsNullOrWhiteSpace(app.InstallPath))
            {
                var exePath = Path.Combine(app.InstallPath, app.SelfUpdateCommand);
                if (File.Exists(exePath))
                {
                    if (settings.AutoBackupPortableBeforeUpdate)
                        BackupPortableFolder(app, NormalizePortableRootFolder(app, app.InstallPath), settings, onLog);

                    onLog?.Invoke($"Running built-in updater: \"{exePath}\" {app.SelfUpdateArgs}");
                    var res = await ProcessRunner.RunAsync(exePath, app.SelfUpdateArgs ?? string.Empty, app.InstallPath, timeoutMs: 300_000, onOutputLine: onLog, cancellationToken: ct);
                    if (res.ExitCode == 0)
                    {
                        if (settings.AutoEnsurePortableInPathOnUpdate)
                            AddDirectoryToUserPath(app.InstallPath, onLog, prepend: true);
                        return (true, $"{app.Name} updated in-place successfully.");
                    }
                    onLog?.Invoke($"Built-in updater exited with {res.ExitCode}; falling back to direct download...");
                }
            }

            // 3. GitHub Direct Release deployment (portable .zip/.exe OR Windows .msi/.exe installer!)
            if ((app.IsPortable || app.UpdateMethod == AppUpdateMethod.GitHubInstaller) && !string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
            {
                var folder = !string.IsNullOrWhiteSpace(app.InstallPath)
                    ? NormalizePortableRootFolder(app, app.InstallPath)
                    : Path.Combine(settings.DefaultPortableRoot, string.IsNullOrWhiteSpace(app.DefaultFolderName) ? CatalogService.SanitizeFolderName(app.Name) : app.DefaultFolderName);

                if (app.IsPortable && settings.AutoBackupPortableBeforeUpdate && Directory.Exists(folder))
                    BackupPortableFolder(app, folder, settings, onLog);

                return await DownloadAndDeployGitHubAssetAsync(
                    app,
                    folder,
                    addToPath: app.IsPortable && settings.AutoEnsurePortableInPathOnUpdate,
                    createStartMenuShortcut: app.IsPortable && settings.CreateStartMenuShortcutsForTools,
                    createDesktopShortcut: false, // don't recreate Desktop shortcuts on routine updates if user deleted them
                    onLog,
                    ct,
                    settings);
            }

            // 4. Winget upgrade (with automatic fallback to `winget install` when winget says 0x8A150014 No installed package found!)
            if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
            {
                var res = await _wingetService.UpgradePackageAsync(app.WingetId, onLog, ct);
                if (res.ExitCode == 0)
                {
                    if (app.WingetId.Equals("IrfanSkiljan.IrfanView", StringComparison.OrdinalIgnoreCase))
                    {
                        onLog?.Invoke("Updating companion package: IrfanView 64-bit PlugIns (IrfanSkiljan.IrfanView.PlugIns)...");
                        await _wingetService.InstallPackageAsync("IrfanSkiljan.IrfanView.PlugIns", null, onLog, ct);
                    }
                    return (true, $"{app.Name} upgraded via winget.");
                }

                // 0x8A150014 = app was installed via external MSI/EXE not linked to winget ARP -> try `winget install --id` to upgrade in-place!
                if (res.ExitCode == WingetService.ExitCodeNoAppFound)
                {
                    onLog?.Invoke($"winget upgrade did not find an ARP link for {app.WingetId} (0x8A150014); retrying with 'winget install --id' to upgrade in-place...");
                    var instRes = await _wingetService.InstallPackageAsync(app.WingetId, null, onLog, ct);
                    if (instRes.ExitCode == 0)
                        return (true, $"{app.Name} updated in-place via winget install.");

                    return (false, $"winget upgrade & install fallback failed for {app.Name} ({app.WingetId}).\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"install --id \"{app.WingetId}\" -e", instRes)}");
                }

                // 0x8A15002B = winget repository doesn't yet have a newer package than installed (e.g., official feed is ahead of winget)
                if (res.ExitCode == WingetService.ExitCodeNoApplicableUpdate)
                {
                    var url = app.ReleaseNotesUrl ?? app.HomepageUrl;
                    var hint = $"winget reports no newer manifest yet for {app.WingetId} (official feed may be ahead of winget, or your version is already the latest MSI revision).";
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        ProcessRunner.OpenUrl(url);
                        return (true, $"{hint}\n\nOpened official download page: {url}");
                    }
                    return (false, $"{hint}\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"upgrade --id \"{app.WingetId}\" -e", res)}");
                }

                // 0x8A150006 = installer itself returned an error (commonly app is currently running, e.g. OBS Studio exit code 6)
                var extraTip = res.ExitCode == WingetService.ExitCodeInstallFailed
                    ? "\n\nTip: Make sure the application (and any background/tray processes like OBS Virtual Camera) is completely closed before updating."
                    : string.Empty;

                return (false, $"winget upgrade failed for {app.Name} ({app.WingetId}).{extraTip}\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"upgrade --id \"{app.WingetId}\" -e", res)}");
            }

            // 5. Fallback: open release page
            if (!string.IsNullOrWhiteSpace(app.ReleaseNotesUrl ?? app.HomepageUrl))
            {
                ProcessRunner.OpenUrl(app.ReleaseNotesUrl ?? app.HomepageUrl);
                return (true, $"Opened official download page for {app.Name}.");
            }

            return (false, $"No automated update source configured for {app.Name}.");
        }
        finally
        {
            app.IsBusy = false;
        }
    }

    public async Task<(bool Success, string Message)> InstallAndPrepareAppAsync(
        InstallRequest request,
        Action<string>? onLog = null,
        CancellationToken ct = default,
        AppSettings? settings = null)
    {
        var app = request.App;
        app.IsBusy = true;
        try
        {
            // Case 0: Windows System Service / Feature / System Runtime (WSL, OpenSSH, Node.js, OpenSSL)
            // NEVER install into C:\Tools — install natively as a Windows feature or machine-wide runtime!
            if (app.IsSystemService)
            {
                if (!string.IsNullOrWhiteSpace(app.SystemInstallCommand))
                {
                    var cmdArgs = app.SystemInstallArgs ?? string.Empty;
                    onLog?.Invoke($"Installing Windows system feature/service for {app.Name}: {app.SystemInstallCommand} {cmdArgs}");
                    var sysRes = await ProcessRunner.RunAsync(app.SystemInstallCommand, cmdArgs, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
                    if (sysRes.ExitCode is 0 or 3010)
                    {
                        var rebootNote = sysRes.ExitCode == 3010 ? " A Windows restart may be required to complete activation." : string.Empty;
                        return (true, $"{app.Name} installed as a native Windows system service/feature.{rebootNote}");
                    }

                    // For OpenSSH, if DISM capability fails, fall back to Win32-OpenSSH via winget
                    if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
                    {
                        onLog?.Invoke($"Native feature command returned {sysRes.ExitCode}; falling back to winget ({app.WingetId})...");
                        var wRes = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: null, onLog, ct);
                        if (wRes.ExitCode is 0 or 3010 or WingetService.ExitCodeNoApplicableUpdate)
                            return (true, $"{app.Name} installed via winget ({app.WingetId}).");
                    }

                    return (false, $"System service installation failed for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure(app.SystemInstallCommand, cmdArgs, sysRes)}");
                }

                if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
                {
                    onLog?.Invoke($"Installing system runtime {app.Name} machine-wide via winget ({app.WingetId})...");
                    var res = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: null, onLog, ct);
                    if (res.ExitCode is 0 or 3010 or WingetService.ExitCodeNoApplicableUpdate)
                    {
                        var extraNote = string.Empty;
                        if (app.WingetId.Equals("Microsoft.PowerShell", StringComparison.OrdinalIgnoreCase))
                        {
                            var (_, defMsg) = ConfigurePowerShell7AsDefault(onLog);
                            extraNote = $" {defMsg}";
                        }
                        return (true, $"{app.Name} installed system-wide successfully.{extraNote}");
                    }
                    return (false, $"System runtime installation failed for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"install --id \"{app.WingetId}\" -e", res)}");
                }
            }

            if (request.UsePortableDirectDownload && !string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
            {
                return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, request.CreateStartMenuShortcut, request.CreateDesktopShortcut, onLog, ct, settings);
            }

            // Prepare dedicated folder in C:\Tools\<AppName> for ALL non-service apps (both portable & installable)
            bool hasTargetFolder = !app.IsSystemService && !string.IsNullOrWhiteSpace(request.TargetFolder);
            bool folderCreatedNow = false;
            if (hasTargetFolder)
            {
                folderCreatedNow = !Directory.Exists(request.TargetFolder);
                Directory.CreateDirectory(request.TargetFolder);
                onLog?.Invoke($"Prepared installation directory: {request.TargetFolder}");
            }

            // Install via winget (prefer C:\Tools\<AppName> via --location, with smart fallback on 0x8A150014 or unsupported --location)
            if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
            {
                var customLoc = hasTargetFolder ? request.TargetFolder : null;
                var res = await _wingetService.InstallPackageAsync(app.WingetId, customLoc, onLog, ct);
                bool usedNativeFallback = false;

                // If winget says 0x8A150014 (No package found matching input criteria), do NOT retry the same missing ID!
                // Instead, auto-search winget by name OR fall back directly to GitHub Releases!
                if (res.ExitCode == WingetService.ExitCodeNoAppFound)
                {
                    onLog?.Invoke($"Package ID '{app.WingetId}' was not found in winget (0x8A150014). Checking winget by name & GitHub Releases...");

                    var resolvedPkg = await _wingetService.TryAutoResolvePackageAsync(app.Name, ct);
                    if (resolvedPkg is not null &&
                        !string.IsNullOrWhiteSpace(resolvedPkg.Id) &&
                        !resolvedPkg.Id.Equals(app.WingetId, StringComparison.OrdinalIgnoreCase))
                    {
                        onLog?.Invoke($"Resolved alternative winget package '{resolvedPkg.Id}' for {app.Name}; installing...");
                        app.WingetId = resolvedPkg.Id;
                        res = await _wingetService.InstallPackageAsync(app.WingetId, customLoc, onLog, ct);
                        if (res.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate) && !string.IsNullOrWhiteSpace(customLoc))
                        {
                            TryDeleteEmptyDirectory(customLoc, folderCreatedNow);
                            res = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: null, onLog, ct);
                            usedNativeFallback = true;
                        }
                    }

                    // If winget still didn't succeed, fall back directly to GitHub Release download (resolving asset URL on the fly!)
                    if (res.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate))
                    {
                        if (string.IsNullOrWhiteSpace(app.DirectDownloadUrl) && !string.IsNullOrWhiteSpace(app.GithubRepo) && _versionCheckService is not null)
                        {
                            onLog?.Invoke($"Resolving latest Windows release from GitHub ({app.GithubRepo})...");
                            await _versionCheckService.ResolveGitHubAssetDownloadUrlAsync(app, settings ?? new AppSettings(), ct);
                        }

                        if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
                        {
                            onLog?.Invoke($"Downloading {app.Name} directly from GitHub Releases...");
                            return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, request.CreateStartMenuShortcut, request.CreateDesktopShortcut, onLog, ct, settings);
                        }

                        if (!string.IsNullOrWhiteSpace(app.HomepageUrl))
                        {
                            TryDeleteEmptyDirectory(request.TargetFolder, folderCreatedNow);
                            ProcessRunner.OpenUrl(app.HomepageUrl);
                            return (true, $"{app.Name} is not currently hosted in winget (0x8A150014). Opened its official download page:\n{app.HomepageUrl}");
                        }
                    }
                }
                else if (res.ExitCode == WingetService.ExitCodeAdminNotPermittedUserScope)
                {
                    onLog?.Invoke($"winget blocked user-scope package '{app.WingetId}' in Administrator context (0x8A15007D). Trying direct download or machine scope...");

                    // 1. Prefer direct ZIP / GitHub release download if available (works cleanly as Admin into C:\Tools!)
                    if (string.IsNullOrWhiteSpace(app.DirectDownloadUrl) && !string.IsNullOrWhiteSpace(app.GithubRepo) && _versionCheckService is not null)
                        await _versionCheckService.ResolveGitHubAssetDownloadUrlAsync(app, settings ?? new AppSettings(), ct);

                    if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
                    {
                        onLog?.Invoke($"Deploying {app.Name} directly into {request.TargetFolder}...");
                        return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, request.CreateStartMenuShortcut, request.CreateDesktopShortcut, onLog, ct, settings);
                    }

                    // 2. Retry winget with explicit --scope machine
                    res = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: customLoc, onLog: onLog, ct: ct, scope: "machine");
                    if (res.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate) && !string.IsNullOrWhiteSpace(customLoc))
                    {
                        TryDeleteEmptyDirectory(customLoc, folderCreatedNow);
                        res = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: null, onLog: onLog, ct: ct, scope: "machine");
                        usedNativeFallback = true;
                    }

                    if (res.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate) && !string.IsNullOrWhiteSpace(app.HomepageUrl))
                    {
                        TryDeleteEmptyDirectory(request.TargetFolder, folderCreatedNow);
                        ProcessRunner.OpenUrl(app.HomepageUrl);
                        return (true, $"{app.Name} is a user-scope-only winget/Store package that Windows blocks from elevated Administrator prompts (0x8A15007D). Opened its official download page:\n{app.HomepageUrl}");
                    }
                }
                else if (res.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate) && !string.IsNullOrWhiteSpace(customLoc))
                {
                    onLog?.Invoke($"Installer for {app.Name} did not accept custom location '{customLoc}' (exit {res.ExitCode}); retrying native Windows installation...");
                    TryDeleteEmptyDirectory(customLoc, folderCreatedNow);
                    res = await _wingetService.InstallPackageAsync(app.WingetId, customLocation: null, onLog, ct);
                    usedNativeFallback = true;
                }

                if (res.ExitCode is 0 or 3010 or WingetService.ExitCodeNoApplicableUpdate)
                {
                    var effectiveFolder = !usedNativeFallback && hasTargetFolder && Directory.Exists(request.TargetFolder) &&
                                          Directory.EnumerateFileSystemEntries(request.TargetFolder).Any()
                        ? request.TargetFolder
                        : null;

                    if (effectiveFolder is null && hasTargetFolder)
                        TryDeleteEmptyDirectory(request.TargetFolder, folderCreatedNow);

                    if (effectiveFolder is not null && request.AddToUserPath)
                    {
                        var pathToAdd = Directory.Exists(Path.Combine(effectiveFolder, "bin"))
                            ? Path.Combine(effectiveFolder, "bin")
                            : effectiveFolder;
                        AddDirectoryToUserPath(pathToAdd, onLog, prepend: true);
                    }

                    if (!app.IsSystemService)
                    {
                        if (request.CreateStartMenuShortcut)
                            TryCreateStartMenuShortcut(app, effectiveFolder, onLog);
                        if (request.CreateDesktopShortcut)
                            TryCreateDesktopShortcut(app, effectiveFolder, onLog);
                    }

                    // Companion package: IrfanView 64-bit PlugIns installed automatically right after IrfanView!
                    string companionNote = string.Empty;
                    if (app.WingetId.Equals("IrfanSkiljan.IrfanView", StringComparison.OrdinalIgnoreCase))
                    {
                        onLog?.Invoke("Installing companion package: IrfanView 64-bit PlugIns (IrfanSkiljan.IrfanView.PlugIns)...");
                        var plugRes = await _wingetService.InstallPackageAsync("IrfanSkiljan.IrfanView.PlugIns", effectiveFolder, onLog, ct);
                        if (plugRes.ExitCode is not (0 or 3010 or WingetService.ExitCodeNoApplicableUpdate) && effectiveFolder is not null)
                            plugRes = await _wingetService.InstallPackageAsync("IrfanSkiljan.IrfanView.PlugIns", customLocation: null, onLog, ct);
                        companionNote = plugRes.ExitCode is 0 or 3010 or WingetService.ExitCodeNoApplicableUpdate
                            ? " IrfanView 64-bit PlugIns installed too."
                            : " (Note: IrfanView PlugIns returned a warning — check Activity Log.)";
                    }

                    var locNote = effectiveFolder is not null
                        ? $" Installed into {effectiveFolder}."
                        : usedNativeFallback
                            ? " Installed natively (installer does not support custom folder)."
                            : string.Empty;
                    return (true, $"{app.Name} installed successfully.{locNote}{companionNote}");
                }

                // Fallback to direct download if winget failed and direct URL exists
                if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
                {
                    onLog?.Invoke("winget install returned non-zero; trying direct GitHub release download...");
                    return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, request.CreateStartMenuShortcut, request.CreateDesktopShortcut, onLog, ct, settings);
                }

                TryDeleteEmptyDirectory(request.TargetFolder, folderCreatedNow);
                return (false, $"winget install failed for {app.Name} ({app.WingetId}).\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"install --id \"{app.WingetId}\" -e", res)}");
            }

            if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
            {
                return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, request.CreateStartMenuShortcut, request.CreateDesktopShortcut, onLog, ct, settings);
            }

            if (!string.IsNullOrWhiteSpace(app.HomepageUrl))
            {
                ProcessRunner.OpenUrl(app.HomepageUrl);
                return (true, $"Prepared folder '{request.TargetFolder}' and opened official download page for {app.Name}.");
            }

            return (false, $"No download URL or winget package ID available for {app.Name}.");
        }
        finally
        {
            app.IsBusy = false;
        }
    }

    private async Task<(bool Success, string Message)> DownloadAndDeployGitHubAssetAsync(
        AppEntry app,
        string targetFolder,
        bool addToPath,
        bool createStartMenuShortcut,
        bool createDesktopShortcut,
        Action<string>? onLog,
        CancellationToken ct,
        AppSettings? settings = null)
    {
        var downloadUrl = app.DirectDownloadUrl!;
        var authLabel = GitHubAuthHelper.HasAnyAuth(settings) && GitHubAuthHelper.IsGitHubOriginHost(new Uri(downloadUrl))
            ? " (authenticated GitHub session)"
            : string.Empty;
        onLog?.Invoke($"Downloading {app.Name} from {downloadUrl}{authLabel}...");

        var fileName = Path.GetFileName(new Uri(downloadUrl).LocalPath);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = app.ExecutableName ?? $"{app.Id}.bin";

        var tempFile = Path.Combine(Path.GetTempPath(), $"Win11UC_{Guid.NewGuid():N}_{fileName}");

        try
        {
            const int maxAttempts = 3;
            Exception? lastEx = null;
            bool downloadedOk = false;

            for (int attempt = 1; attempt <= maxAttempts && !downloadedOk; attempt++)
            {
                try
                {
                    if (attempt > 1)
                    {
                        onLog?.Invoke($"Retrying download for {app.Name} (attempt {attempt}/{maxAttempts})...");
                        await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
                    }

                    bool useApiAsset = false;
                    HttpResponseMessage resp = await GitHubAuthHelper.SendWithSafeGitHubAuthAsync(
                        _noRedirectHttpClient, downloadUrl, settings, acceptHeader: null, ct);

                    // If github.com browser_download_url returns 401/403/404 and we have a GitHub token + API asset URL
                    // (e.g. private repo or gated release), switch seamlessly to api.github.com asset stream!
                    if (!resp.IsSuccessStatusCode &&
                        (int)resp.StatusCode is 401 or 403 or 404 &&
                        (settings?.UseGitHubApiAssetDownloads ?? true) &&
                        GitHubAuthHelper.HasToken(settings) &&
                        !string.IsNullOrWhiteSpace(app.DirectDownloadApiUrl))
                    {
                        resp.Dispose();
                        useApiAsset = true;
                        onLog?.Invoke($"Switching to authenticated GitHub API asset stream for {app.Name}...");
                        resp = await GitHubAuthHelper.SendWithSafeGitHubAuthAsync(
                            _noRedirectHttpClient, app.DirectDownloadApiUrl!, settings, acceptHeader: "application/octet-stream", ct);
                    }

                    using (resp)
                    {
                        resp.EnsureSuccessStatusCode();
                        if (useApiAsset)
                            DiagnosticLogger.Debug("GitHubDownload", $"Authenticated API asset download succeeded for '{app.Name}'.");

                        var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
                        await using var input = await resp.Content.ReadAsStreamAsync(ct);
                        await using var output = File.Create(tempFile);

                        var buffer = new byte[81920];
                        long downloaded = 0;
                        int lastReportedPct = -1;
                        int bytesRead;
                        while ((bytesRead = await input.ReadAsync(buffer, ct)) > 0)
                        {
                            await output.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                            downloaded += bytesRead;
                            if (totalBytes > 0)
                            {
                                int pct = (int)(downloaded * 100L / totalBytes);
                                if (pct >= lastReportedPct + 5 || pct == 100)
                                {
                                    lastReportedPct = pct;
                                    onLog?.Invoke($"Downloading {app.Name}: {pct}% ({downloaded / 1048576.0:F1} MB / {totalBytes / 1048576.0:F1} MB)");
                                }
                            }
                        }
                    }

                    downloadedOk = true;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (attempt < maxAttempts && (ex is HttpRequestException or IOException))
                {
                    lastEx = ex;
                    DiagnosticLogger.Warn("GitHubDownload", $"Transient download interruption for '{app.Name}' on attempt {attempt}/{maxAttempts}: {ex.Message}");
                }
            }

            if (!downloadedOk && lastEx is not null)
                throw lastEx;

            // Case A: Windows MSI Installer (.msi)
            if (fileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            {
                onLog?.Invoke($"Download complete. Launching Windows Installer (.msi) for {app.Name}...");
                var msiArgs = $"/i \"{tempFile}\" /passive /norestart";
                var res = await ProcessRunner.RunAsync("msiexec.exe", msiArgs, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
                if (res.ExitCode is 0 or 3010)
                {
                    var note = res.ExitCode == 3010 ? " (a reboot may be required to finalize)" : string.Empty;
                    if (createDesktopShortcut && !app.IsSystemService)
                        TryCreateDesktopShortcut(app, null, onLog);
                    onLog?.Invoke($"{app.Name} MSI installed successfully{note}.");
                    return (true, $"{app.Name} installed successfully via GitHub .msi release{note}.");
                }
                return (false, $"MSI installer failed for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure("msiexec.exe", msiArgs, res)}");
            }

            // Case B: Windows Setup EXE Installer (filename looks like setup/installer rather than standalone portable exe)
            if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IsWindowsSetupExecutable(fileName, app))
            {
                onLog?.Invoke($"Download complete. Running Windows installer '{fileName}' for {app.Name}...");
                var res = await ProcessRunner.RunAsync(tempFile, string.Empty, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
                if (res.ExitCode == 0)
                {
                    if (createDesktopShortcut && !app.IsSystemService)
                        TryCreateDesktopShortcut(app, null, onLog);
                    onLog?.Invoke($"{app.Name} setup installer completed cleanly.");
                    return (true, $"{app.Name} installed successfully via GitHub .exe installer.");
                }
                return (false, $"Setup installer exited with code {res.ExitCode} for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure(fileName, string.Empty, res)}");
            }

            // Case C: Portable Archive (.zip or .7z) -> deploy directly into C:\Tools\<AppName>
            Directory.CreateDirectory(targetFolder);
            onLog?.Invoke($"Download complete. Deploying into {targetFolder}...");

            if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
            {
                var extractDir = Path.Combine(Path.GetTempPath(), $"Win11UC_Extract_{Guid.NewGuid():N}");
                Directory.CreateDirectory(extractDir);
                try
                {
                    if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        ZipFile.ExtractToDirectory(tempFile, extractDir, overwriteFiles: true);
                    }
                    else
                    {
                        var (extOk, extErr) = await Extract7zArchiveAsync(tempFile, extractDir, onLog, ct);
                        if (!extOk)
                            return (false, $"Downloaded '{fileName}' for {app.Name}, but failed to extract .7z archive:\n\n{extErr}");
                    }

                    var topDirs = Directory.GetDirectories(extractDir);
                    var topFiles = Directory.GetFiles(extractDir);
                    var sourceRoot = (topDirs.Length == 1 && topFiles.Length == 0) ? topDirs[0] : extractDir;

                    CopyDirectoryRecursive(sourceRoot, targetFolder);
                }
                finally
                {
                    try { Directory.Delete(extractDir, recursive: true); } catch { }
                }
            }
            else
            {
                // Case D: Standalone portable executable (e.g. yt-dlp.exe)
                var targetExeName = !string.IsNullOrWhiteSpace(app.ExecutableName) ? app.ExecutableName : fileName;
                var destPath = Path.Combine(targetFolder, targetExeName);
                if (File.Exists(destPath))
                {
                    var backup = destPath + ".bak";
                    File.Copy(destPath, backup, overwrite: true);
                }
                File.Copy(tempFile, destPath, overwrite: true);
            }

            var pathEntry = Directory.Exists(Path.Combine(targetFolder, "bin"))
                ? Path.Combine(targetFolder, "bin")
                : targetFolder;

            if (addToPath)
            {
                AddDirectoryToUserPath(pathEntry, onLog, prepend: true);
            }

            if (createStartMenuShortcut)
            {
                TryCreateStartMenuShortcut(app, targetFolder, onLog);
            }

            if (createDesktopShortcut && !app.IsSystemService)
            {
                TryCreateDesktopShortcut(app, targetFolder, onLog);
            }

            app.InstallPath = pathEntry;
            onLog?.Invoke($"{app.Name} deployed to {targetFolder}.");
            return (true, $"{app.Name} installed/updated successfully in {targetFolder}.");
        }
        catch (Exception ex)
        {
            var full = DiagnosticLogger.FormatExceptionFull(ex);
            DiagnosticLogger.Error("Installer", $"GitHub deployment failed for {app.Name} ({downloadUrl} -> {targetFolder})", ex);
            return (false, $"GitHub deployment failed for {app.Name}.\nURL: {downloadUrl}\nTarget: {targetFolder}\n\n{full}");
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    private static bool IsWindowsSetupExecutable(string fileName, AppEntry app)
    {
        if (app.UpdateMethod == AppUpdateMethod.GitHubInstaller)
            return true;
        if (!string.IsNullOrWhiteSpace(app.ExecutableName) && fileName.Equals(app.ExecutableName, StringComparison.OrdinalIgnoreCase))
            return false;

        var lower = fileName.ToLowerInvariant();
        return lower.Contains("setup") || lower.Contains("installer") || lower.Contains("install");
    }

    private static string NormalizePortableRootFolder(AppEntry app, string detectedPath)
    {
        // If detectedPath ends in "\bin" (e.g., E:\Software\ffmpeg\bin), deploy zip to parent folder E:\Software\ffmpeg
        if (app.UpdateMethod == AppUpdateMethod.GitHubPortableZip &&
            Path.GetFileName(detectedPath.TrimEnd('\\')).Equals("bin", StringComparison.OrdinalIgnoreCase))
        {
            return Directory.GetParent(detectedPath.TrimEnd('\\'))?.FullName ?? detectedPath;
        }
        return detectedPath;
    }

    private static async Task<(bool Success, string Error)> Extract7zArchiveAsync(
        string archivePath,
        string destinationDir,
        Action<string>? onLog,
        CancellationToken ct)
    {
        // 1. Prefer 7-Zip CLI if installed (fast, handles all 7z compression methods)
        var sevenZipPaths = new[]
        {
            @"C:\Program Files\7-Zip\7z.exe",
            @"C:\Program Files (x86)\7-Zip\7z.exe",
            ProcessRunner.FindExecutableInPath("7z.exe")
        };

        var sevenZip = sevenZipPaths.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
        if (!string.IsNullOrWhiteSpace(sevenZip))
        {
            onLog?.Invoke($"Extracting .7z archive with 7-Zip ({sevenZip})...");
            var res = await ProcessRunner.RunAsync(sevenZip, $"x \"{archivePath}\" -o\"{destinationDir}\" -y", timeoutMs: 300_000, cancellationToken: ct);
            if (res.ExitCode == 0)
                return (true, string.Empty);
            DiagnosticLogger.Warn("Extract7z", $"7z.exe exited {res.ExitCode}; trying Windows 11 native tar.exe...");
        }

        // 2. Fallback: Windows 11 built-in bsdtar (tar.exe supports .7z natively on Win11!)
        onLog?.Invoke("Extracting .7z archive with Windows built-in tar.exe...");
        var tarRes = await ProcessRunner.RunAsync("tar.exe", $"-xf \"{archivePath}\" -C \"{destinationDir}\"", timeoutMs: 300_000, cancellationToken: ct);
        if (tarRes.ExitCode == 0)
            return (true, string.Empty);

        return (false, DiagnosticLogger.FormatProcessFailure("tar.exe", $"-xf \"{archivePath}\" -C \"{destinationDir}\"", tarRes));
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: true);
        }
        foreach (var sub in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
        }
    }

    private static void TryDeleteEmptyDirectory(string? dir, bool createdNow)
    {
        if (!createdNow || string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
        try
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
        catch { }
    }

    /// <summary>
    /// Creates a searchable Windows Start Menu Programs shortcut (.lnk) for ANY newly installed non-service app
    /// (C:\Tools or native install) so it immediately shows up when searched in Windows Start.
    /// Skips creating a duplicate if the installer already registered a Start Menu Programs shortcut.
    /// </summary>
    public static void TryCreateStartMenuShortcut(AppEntry app, string? preferredFolder, Action<string>? onLog = null)
    {
        if (app.IsSystemService) return;

        object? shellObj = null;
        try
        {
            var programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var commonProgramsDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            Directory.CreateDirectory(programsDir);

            var safeName = CatalogService.SanitizeFolderName(app.Name);
            var shortcutPath = Path.Combine(programsDir, $"{safeName}.lnk");

            // Avoid duplicating Start Menu shortcuts already created by MSI/EXE installers
            if (File.Exists(shortcutPath) ||
                StartMenuAlreadyHasShortcutForApp(programsDir, app.Name) ||
                StartMenuAlreadyHasShortcutForApp(commonProgramsDir, app.Name))
            {
                DiagnosticLogger.Debug("StartMenu", $"Start Menu Programs shortcut already exists for '{app.Name}'; skipping duplicate.");
                return;
            }

            var exePath = ResolveExecutableForShortcut(app, preferredFolder);
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                DiagnosticLogger.Debug("StartMenu", $"No executable found for '{app.Name}' to add to Start Menu Programs.");
                return;
            }

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null) return;

            var shortcut = ComHelper.Invoke(shellObj, "CreateShortcut", shortcutPath);
            if (shortcut is null) return;

            ComHelper.SetProp(shortcut, "TargetPath", exePath);
            ComHelper.SetProp(shortcut, "WorkingDirectory", Path.GetDirectoryName(exePath) ?? preferredFolder ?? programsDir);
            ComHelper.SetProp(shortcut, "Description", string.IsNullOrWhiteSpace(app.Description) ? app.Name : app.Description);
            ComHelper.SetProp(shortcut, "IconLocation", $"{exePath},0");
            ComHelper.Invoke(shortcut, "Save");

            onLog?.Invoke($"Added Start Menu Programs shortcut: '{shortcutPath}' → '{exePath}' (searchable via Windows Start).");
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("StartMenu", $"Could not create Start Menu shortcut for {app.Name}: {DiagnosticLogger.FormatException(ex)}");
        }
        finally
        {
            if (shellObj is not null && Marshal.IsComObject(shellObj))
                Marshal.ReleaseComObject(shellObj);
        }
    }

    private static bool StartMenuAlreadyHasShortcutForApp(string programsRoot, string appName)
    {
        if (string.IsNullOrWhiteSpace(programsRoot) || !Directory.Exists(programsRoot)) return false;
        try
        {
            var cleanApp = KnownAppsResolver.NormalizeAppName(appName);
            if (cleanApp.Length < 3) return false;

            // Check root Programs folder + 1 level of subfolders (where installers put vendor folders)
            if (Directory.GetFiles(programsRoot, "*.lnk")
                .Any(f => Path.GetFileNameWithoutExtension(f).Contains(cleanApp, StringComparison.OrdinalIgnoreCase)))
                return true;

            foreach (var sub in Directory.GetDirectories(programsRoot))
            {
                try
                {
                    if (Directory.GetFiles(sub, "*.lnk")
                        .Any(f => Path.GetFileNameWithoutExtension(f).Contains(cleanApp, StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
                catch { }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Creates a Desktop shortcut (.lnk) for a newly installed application if a launchable .exe can be located
    /// and a shortcut doesn't already exist on User Desktop or Public Desktop.
    /// </summary>
    public static void TryCreateDesktopShortcut(AppEntry app, string? preferredFolder, Action<string>? onLog = null)
    {
        if (app.IsSystemService) return;

        object? shellObj = null;
        try
        {
            var safeName = CatalogService.SanitizeFolderName(app.Name);
            var userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

            var shortcutPath = Path.Combine(userDesktop, $"{safeName}.lnk");
            var publicShortcutPath = Path.Combine(publicDesktop, $"{safeName}.lnk");

            // Avoid duplicating shortcuts already created by the app's own MSI/EXE installer
            if (File.Exists(shortcutPath) || File.Exists(publicShortcutPath) ||
                DesktopAlreadyHasShortcutForApp(userDesktop, app.Name) ||
                DesktopAlreadyHasShortcutForApp(publicDesktop, app.Name))
            {
                DiagnosticLogger.Debug("DesktopShortcut", $"Desktop shortcut already exists for '{app.Name}'; skipping duplicate.");
                return;
            }

            var exePath = ResolveExecutableForShortcut(app, preferredFolder);
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                DiagnosticLogger.Debug("DesktopShortcut", $"No launchable executable located for '{app.Name}'; skipping Desktop shortcut.");
                return;
            }

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null) return;

            var shortcut = ComHelper.Invoke(shellObj, "CreateShortcut", shortcutPath);
            if (shortcut is null) return;

            ComHelper.SetProp(shortcut, "TargetPath", exePath);
            ComHelper.SetProp(shortcut, "WorkingDirectory", Path.GetDirectoryName(exePath) ?? userDesktop);
            ComHelper.SetProp(shortcut, "Description", string.IsNullOrWhiteSpace(app.Description) ? app.Name : app.Description);
            ComHelper.SetProp(shortcut, "IconLocation", $"{exePath},0");
            ComHelper.Invoke(shortcut, "Save");

            onLog?.Invoke($"Created Desktop shortcut: '{shortcutPath}' → '{exePath}'.");
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("DesktopShortcut", $"Could not create Desktop shortcut for {app.Name}: {DiagnosticLogger.FormatException(ex)}");
        }
        finally
        {
            if (shellObj is not null && Marshal.IsComObject(shellObj))
                Marshal.ReleaseComObject(shellObj);
        }
    }

    private static bool DesktopAlreadyHasShortcutForApp(string desktopDir, string appName)
    {
        if (string.IsNullOrWhiteSpace(desktopDir) || !Directory.Exists(desktopDir)) return false;
        try
        {
            var cleanApp = KnownAppsResolver.NormalizeAppName(appName);
            if (cleanApp.Length < 3) return false;
            return Directory.GetFiles(desktopDir, "*.lnk")
                .Any(f => Path.GetFileNameWithoutExtension(f).Contains(cleanApp, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    private static string? ResolveExecutableForShortcut(AppEntry app, string? preferredFolder)
    {
        if (!string.IsNullOrWhiteSpace(preferredFolder) && Directory.Exists(preferredFolder))
        {
            var found = FindPrimaryExecutableForShortcut(app, preferredFolder);
            if (!string.IsNullOrWhiteSpace(found)) return found;
        }

        if (!string.IsNullOrWhiteSpace(app.InstallPath) && Directory.Exists(app.InstallPath))
        {
            var found = FindPrimaryExecutableForShortcut(app, app.InstallPath);
            if (!string.IsNullOrWhiteSpace(found)) return found;
        }

        // Check freshly written Registry Uninstall keys (DisplayIcon / InstallLocation) for newly installed winget apps
        var fromReg = FindExecutableFromRegistry(app);
        if (!string.IsNullOrWhiteSpace(fromReg) && File.Exists(fromReg))
            return fromReg;

        var sig = KnownAppsResolver.FindSignature(app.Name);
        if (sig?.KnownFolders is not null)
        {
            foreach (var kf in sig.KnownFolders)
            {
                if (!Directory.Exists(kf)) continue;
                var found = FindPrimaryExecutableForShortcut(app, kf);
                if (!string.IsNullOrWhiteSpace(found)) return found;
            }
        }

        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folderName = string.IsNullOrWhiteSpace(app.DefaultFolderName) ? CatalogService.SanitizeFolderName(app.Name) : app.DefaultFolderName;

        foreach (var dir in new[]
        {
            Path.Combine(@"C:\Tools", folderName),
            Path.Combine(pf, folderName),
            Path.Combine(pf86, folderName),
            Path.Combine(localApp, "Programs", folderName),
            Path.Combine(localApp, folderName)
        })
        {
            if (!Directory.Exists(dir)) continue;
            var found = FindPrimaryExecutableForShortcut(app, dir);
            if (!string.IsNullOrWhiteSpace(found)) return found;
        }

        if (!string.IsNullOrWhiteSpace(app.ExecutableName))
        {
            var inPath = ProcessRunner.FindExecutableInPath(app.ExecutableName);
            if (!string.IsNullOrWhiteSpace(inPath)) return inPath;
        }

        return null;
    }

    private static string? FindExecutableFromRegistry(AppEntry app)
    {
        try
        {
            var search = KnownAppsResolver.NormalizeAppName(!string.IsNullOrWhiteSpace(app.RegistryMatchName) ? app.RegistryMatchName : app.Name);
            if (search.Length < 3) return null;

            var roots = new[]
            {
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
            };

            foreach (var (hive, subPath) in roots)
            {
                using var key = hive.OpenSubKey(subPath);
                if (key is null) continue;
                foreach (var subName in key.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = key.OpenSubKey(subName);
                        var displayName = appKey?.GetValue("DisplayName")?.ToString();
                        if (string.IsNullOrWhiteSpace(displayName)) continue;

                        if (!displayName.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;

                        var icon = appKey?.GetValue("DisplayIcon")?.ToString()?.Split(',')[0].Trim('"');
                        if (!string.IsNullOrWhiteSpace(icon) && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) &&
                            !Path.GetFileName(icon).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
                            return icon;

                        var loc = appKey?.GetValue("InstallLocation")?.ToString()?.Trim('"');
                        if (!string.IsNullOrWhiteSpace(loc) && Directory.Exists(loc))
                        {
                            var exe = FindPrimaryExecutableForShortcut(app, loc);
                            if (!string.IsNullOrWhiteSpace(exe)) return exe;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        return null;
    }

    private static string? FindPrimaryExecutableForShortcut(AppEntry app, string folder)
    {
        if (!string.IsNullOrWhiteSpace(app.ExecutableName))
        {
            var p1 = Path.Combine(folder, app.ExecutableName);
            if (File.Exists(p1)) return p1;
            var p2 = Path.Combine(folder, "bin", app.ExecutableName);
            if (File.Exists(p2)) return p2;
        }

        var candidates = Directory.GetFiles(folder, "*.exe", SearchOption.TopDirectoryOnly)
            .Concat(Directory.Exists(Path.Combine(folder, "bin"))
                ? Directory.GetFiles(Path.Combine(folder, "bin"), "*.exe", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>())
            .Where(f => !Path.GetFileName(f).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0) return null;

        var folderName = Path.GetFileName(folder.TrimEnd('\\'));
        return candidates.FirstOrDefault(c => Path.GetFileNameWithoutExtension(c).Equals(folderName, StringComparison.OrdinalIgnoreCase))
               ?? candidates.FirstOrDefault(c => Path.GetFileNameWithoutExtension(c).Equals(CatalogService.SanitizeFolderName(app.Name), StringComparison.OrdinalIgnoreCase))
               ?? candidates.First();
    }

    public static bool IsDirectoryInUserPath(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            var normalized = directory.TrimEnd('\\');
            using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: false);
            var userPath = envKey?.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? string.Empty;
            var sysPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? string.Empty;
            return (userPath + ";" + sysPath)
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(e => e.Trim('"').TrimEnd('\\').Equals(normalized, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    public static void AddDirectoryToUserPath(string directory, Action<string>? onLog = null, bool prepend = false)
    {
        try
        {
            var normalized = directory.Trim().TrimEnd('\\');
            if (string.IsNullOrWhiteSpace(normalized)) return;

            using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
            if (envKey is null) return;

            var current = envKey.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? string.Empty;
            var entries = current.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            var existingIdx = entries.FindIndex(e => e.Trim('"').TrimEnd('\\').Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (existingIdx < 0)
            {
                if (prepend) entries.Insert(0, normalized);
                else entries.Add(normalized);

                envKey.SetValue("Path", string.Join(";", entries), RegistryValueKind.ExpandString);
                // Also update current process PATH so immediately launched child tools see it too
                var procPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                Environment.SetEnvironmentVariable("PATH", normalized + ";" + procPath);

                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 3000, out _);
                onLog?.Invoke($"Added '{normalized}' to User PATH (new terminals will use this version automatically).");
            }
            else if (prepend && existingIdx > 0)
            {
                entries.RemoveAt(existingIdx);
                entries.Insert(0, normalized);
                envKey.SetValue("Path", string.Join(";", entries), RegistryValueKind.ExpandString);
                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 3000, out _);
                onLog?.Invoke($"Prioritized '{normalized}' at front of User PATH.");
            }
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"Could not update User PATH: {ex.Message}");
        }
    }

    // ==================== PORTABLE AUTO-BACKUP & 1-CLICK ROLLBACK ====================

    public static string GetBackupsRoot(AppSettings settings)
    {
        var root = string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot;
        return Path.Combine(root, "_Backups");
    }

    private static string GetBackupPrefix(AppEntry app)
    {
        var folderKey = !string.IsNullOrWhiteSpace(app.DefaultFolderName)
            ? CatalogService.SanitizeFolderName(app.DefaultFolderName)
            : CatalogService.SanitizeFolderName(app.Name);
        return $"{folderKey}__";
    }

    public static string? BackupPortableFolder(AppEntry app, string sourceFolder, AppSettings settings, Action<string>? onLog = null)
    {
        if (string.IsNullOrWhiteSpace(sourceFolder) || !Directory.Exists(sourceFolder))
            return null;

        try
        {
            var backupsRoot = GetBackupsRoot(settings);
            Directory.CreateDirectory(backupsRoot);

            var prefix = GetBackupPrefix(app);
            var safeVer = CatalogService.SanitizeFolderName(string.IsNullOrWhiteSpace(app.InstalledVersion) ? "prev" : app.InstalledVersion);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backupDir = Path.Combine(backupsRoot, $"{prefix}{safeVer}__{stamp}");

            onLog?.Invoke($"Backing up current {app.Name} ({app.DisplayInstalledVersion}) → {backupDir}...");
            CopyDirectoryRecursive(sourceFolder, backupDir);
            onLog?.Invoke($"Portable backup saved: {backupDir}");

            // Prune older backups beyond retention count
            int keep = Math.Max(1, settings.PortableBackupRetentionCount);
            var existing = Directory.GetDirectories(backupsRoot, $"{prefix}*")
                .Select(d => new DirectoryInfo(d))
                .OrderByDescending(d => d.CreationTimeUtc)
                .ToList();

            foreach (var old in existing.Skip(keep))
            {
                try
                {
                    old.Delete(recursive: true);
                    DiagnosticLogger.Debug("Backup", $"Pruned old backup: {old.FullName}");
                }
                catch { }
            }

            return backupDir;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Backup", $"Could not back up {app.Name} before update: {DiagnosticLogger.FormatException(ex)}");
            onLog?.Invoke($"Warning: portable backup failed ({ex.Message}); continuing update.");
            return null;
        }
    }

    public static (string BackupPath, string VersionLabel, DateTime CreatedAt)? GetLatestBackupForApp(AppEntry app, AppSettings settings)
    {
        try
        {
            var backupsRoot = GetBackupsRoot(settings);
            if (!Directory.Exists(backupsRoot)) return null;

            var prefix = GetBackupPrefix(app);
            var latest = Directory.GetDirectories(backupsRoot, $"{prefix}*")
                .Select(d => new DirectoryInfo(d))
                .OrderByDescending(d => d.CreationTimeUtc)
                .FirstOrDefault();

            if (latest is null) return null;

            // Format: <FolderKey>__<Version>__<yyyyMMdd-HHmmss>
            var parts = latest.Name.Split("__", StringSplitOptions.RemoveEmptyEntries);
            var verLabel = parts.Length >= 2 ? parts[1] : "previous";
            return (latest.FullName, verLabel, latest.CreationTime);
        }
        catch
        {
            return null;
        }
    }

    public async Task<(bool Success, string Message)> RollbackPortableAppAsync(
        AppEntry app,
        AppSettings settings,
        Action<string>? onLog = null)
    {
        var backup = GetLatestBackupForApp(app, settings);
        if (backup is null || !Directory.Exists(backup.Value.BackupPath))
            return (false, $"No rollback backup found for {app.Name} in {GetBackupsRoot(settings)}.");

        var targetFolder = !string.IsNullOrWhiteSpace(app.InstallPath)
            ? NormalizePortableRootFolder(app, app.InstallPath)
            : Path.Combine(string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot,
                string.IsNullOrWhiteSpace(app.DefaultFolderName) ? CatalogService.SanitizeFolderName(app.Name) : app.DefaultFolderName);

        if (!IsSafeToDeleteAppDirectory(targetFolder, settings))
            return (false, $"Safety block: refusing to overwrite protected directory '{targetFolder}'.");

        app.IsBusy = true;
        try
        {
            return await Task.Run(() =>
            {
                onLog?.Invoke($"Rolling back {app.Name} to backup v{backup.Value.VersionLabel} ({backup.Value.CreatedAt:yyyy-MM-dd HH:mm})...");
                if (Directory.Exists(targetFolder))
                {
                    foreach (var file in Directory.GetFiles(targetFolder))
                    {
                        try { File.Delete(file); } catch { }
                    }
                    foreach (var dir in Directory.GetDirectories(targetFolder))
                    {
                        try { Directory.Delete(dir, recursive: true); } catch { }
                    }
                }
                else
                {
                    Directory.CreateDirectory(targetFolder);
                }

                CopyDirectoryRecursive(backup.Value.BackupPath, targetFolder);
                app.InstallPath = targetFolder;

                if (settings.AutoEnsurePortableInPathOnUpdate)
                {
                    var pathDir = Directory.Exists(Path.Combine(targetFolder, "bin"))
                        ? Path.Combine(targetFolder, "bin")
                        : targetFolder;
                    AddDirectoryToUserPath(pathDir, onLog, prepend: true);
                }

                onLog?.Invoke($"Rollback complete: restored {app.Name} v{backup.Value.VersionLabel} into {targetFolder}.");
                return (true, $"{app.Name} rolled back to v{backup.Value.VersionLabel} (from {backup.Value.CreatedAt:yyyy-MM-dd HH:mm}) in {targetFolder}.");
            });
        }
        catch (Exception ex)
        {
            var err = DiagnosticLogger.FormatException(ex);
            DiagnosticLogger.Error("Rollback", $"Failed rolling back {app.Name}", ex);
            return (false, $"Rollback failed for {app.Name} (close the app first if files are locked):\n\n{err}");
        }
        finally
        {
            app.IsBusy = false;
        }
    }

    // ==================== CLEAN UNINSTALL WITH PATH & SHORTCUT CLEANUP ====================

    public async Task<(bool Success, string Message)> UninstallAppAsync(
        AppEntry app,
        AppSettings settings,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (app.IsSystemService)
            return (false, $"{app.Name} is a Windows system service/runtime. Uninstall it via Windows Optional Features or Settings → Installed Apps to avoid breaking system dependencies.");

        app.IsBusy = true;
        var summaryNotes = new List<string>();
        try
        {
            var installFolder = !string.IsNullOrWhiteSpace(app.InstallPath)
                ? NormalizePortableRootFolder(app, app.InstallPath)
                : null;

            bool uninstalledViaWinget = false;

            // 1. If standard (non-portable) app has a real WingetId, run winget uninstall first
            if (!app.IsPortable && !string.IsNullOrWhiteSpace(app.WingetId) &&
                !KnownAppsResolver.IsSyntheticWingetId(app.WingetId) && _wingetService.IsAvailable)
            {
                onLog?.Invoke($"Uninstalling {app.Name} via winget ({app.WingetId})...");
                var res = await _wingetService.UninstallPackageAsync(app.WingetId, onLog, ct);
                if (res.ExitCode is 0 or 3010)
                {
                    uninstalledViaWinget = true;
                    summaryNotes.Add($"Uninstalled via winget ({app.WingetId}).");
                }
                else if (res.ExitCode == WingetService.ExitCodeNoAppFound)
                {
                    onLog?.Invoke($"winget did not find an ARP entry for {app.WingetId}; checking dedicated folder cleanup...");
                }
                else
                {
                    return (false, $"winget uninstall failed for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"uninstall --id \"{app.WingetId}\" -e --silent", res)}");
                }
            }

            // 2. Delete dedicated portable / C:\Tools folder if safe
            if (!string.IsNullOrWhiteSpace(installFolder) && Directory.Exists(installFolder))
            {
                var root = string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot.TrimEnd('\\');
                bool isInsideToolsRoot = installFolder.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);

                if ((app.IsPortable || isInsideToolsRoot) && IsSafeToDeleteAppDirectory(installFolder, settings))
                {
                    onLog?.Invoke($"Removing application folder: {installFolder}...");
                    try
                    {
                        Directory.Delete(installFolder, recursive: true);
                        summaryNotes.Add($"Removed folder '{installFolder}'.");
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLogger.Warn("Uninstall", $"Could not completely delete '{installFolder}': {ex.Message}");
                        return (false, $"Could not delete '{installFolder}' (make sure {app.Name} is closed first):\n\n{DiagnosticLogger.FormatException(ex)}");
                    }
                }
            }

            // 3. Clean up User PATH entries pointing to this app's folder or \bin subfolder
            if (!string.IsNullOrWhiteSpace(installFolder))
            {
                if (RemoveDirectoryFromUserPath(installFolder, onLog))
                    summaryNotes.Add($"Removed '{installFolder}' from User PATH.");
                var binDir = Path.Combine(installFolder, "bin");
                if (RemoveDirectoryFromUserPath(binDir, onLog))
                    summaryNotes.Add($"Removed '{binDir}' from User PATH.");
            }

            // 4. Clean up Start Menu Programs shortcut & Desktop shortcut
            if (RemoveStartMenuShortcut(app, onLog))
                summaryNotes.Add("Removed Start Menu Programs shortcut.");
            if (RemoveDesktopShortcut(app, onLog))
                summaryNotes.Add("Removed Desktop shortcut.");

            if (!uninstalledViaWinget && summaryNotes.Count == 0)
                return (false, $"Could not automatically uninstall {app.Name} (no winget ID or removable portable folder found). Uninstall it via Windows Settings → Installed Apps.");

            var finalMsg = $"{app.Name} cleanly uninstalled:\n• " + string.Join("\n• ", summaryNotes);
            onLog?.Invoke(finalMsg.Replace("\n", " "));
            return (true, finalMsg);
        }
        finally
        {
            app.IsBusy = false;
        }
    }

    public static bool RemoveDirectoryFromUserPath(string directory, Action<string>? onLog = null)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            var normalized = directory.Trim().TrimEnd('\\');
            using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
            if (envKey is null) return false;

            var current = envKey.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? string.Empty;
            var entries = current.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            int removed = entries.RemoveAll(e => e.Trim('"').TrimEnd('\\').Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                envKey.SetValue("Path", string.Join(";", entries), RegistryValueKind.ExpandString);
                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 3000, out _);
                onLog?.Invoke($"Removed '{normalized}' from User PATH.");
                return true;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("PATH", $"Failed removing '{directory}' from User PATH: {ex.Message}");
        }
        return false;
    }

    public static bool RemoveStartMenuShortcut(AppEntry app, Action<string>? onLog = null)
    {
        bool removedAny = false;
        var safeName = CatalogService.SanitizeFolderName(app.Name);
        var cleanApp = KnownAppsResolver.NormalizeAppName(app.Name);

        foreach (var dir in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
        })
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            try
            {
                var exact = Path.Combine(dir, $"{safeName}.lnk");
                if (File.Exists(exact))
                {
                    File.Delete(exact);
                    onLog?.Invoke($"Deleted Start Menu shortcut: {exact}");
                    removedAny = true;
                }
                else if (cleanApp.Length >= 4)
                {
                    foreach (var f in Directory.GetFiles(dir, "*.lnk"))
                    {
                        if (Path.GetFileNameWithoutExtension(f).Equals(cleanApp, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(f);
                            onLog?.Invoke($"Deleted Start Menu shortcut: {f}");
                            removedAny = true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Warn("StartMenu", $"Could not delete Start Menu shortcut for {app.Name}: {ex.Message}");
            }
        }
        return removedAny;
    }

    public static bool RemoveDesktopShortcut(AppEntry app, Action<string>? onLog = null)
    {
        bool removedAny = false;
        var safeName = CatalogService.SanitizeFolderName(app.Name);
        var cleanApp = KnownAppsResolver.NormalizeAppName(app.Name);

        foreach (var dir in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        })
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            try
            {
                var exact = Path.Combine(dir, $"{safeName}.lnk");
                if (File.Exists(exact))
                {
                    File.Delete(exact);
                    onLog?.Invoke($"Deleted Desktop shortcut: {exact}");
                    removedAny = true;
                }
                else if (cleanApp.Length >= 4)
                {
                    foreach (var f in Directory.GetFiles(dir, "*.lnk"))
                    {
                        if (Path.GetFileNameWithoutExtension(f).Equals(cleanApp, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(f);
                            onLog?.Invoke($"Deleted Desktop shortcut: {f}");
                            removedAny = true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Warn("DesktopShortcut", $"Could not delete Desktop shortcut for {app.Name}: {ex.Message}");
            }
        }
        return removedAny;
    }

    private static bool IsSafeToDeleteAppDirectory(string path, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\');
            var root = Path.GetPathRoot(full)?.TrimEnd('\\');
            if (string.IsNullOrWhiteSpace(full) || full.Equals(root, StringComparison.OrdinalIgnoreCase))
                return false;

            var forbidden = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                string.IsNullOrWhiteSpace(settings.DefaultPortableRoot) ? @"C:\Tools" : settings.DefaultPortableRoot,
                GetBackupsRoot(settings),
                @"E:\Software"
            }.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => Path.GetFullPath(f).TrimEnd('\\'));

            if (forbidden.Any(f => full.Equals(f, StringComparison.OrdinalIgnoreCase)))
                return false;

            // Never delete anything inside C:\Windows
            var winDir = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            if (full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Configures PowerShell 7 (pwsh.exe) as the default Windows Terminal profile
    /// (official dynamic GUID {574e775e-4f2a-5b96-ac1e-a2962a402336}) and sets Windows Terminal
    /// as Windows 11's default console host under HKCU\Console\%%Startup.
    /// </summary>
    public static (bool Success, string Message) ConfigurePowerShell7AsDefault(Action<string>? onLog = null)
    {
        const string officialPwshGuid = "{574e775e-4f2a-5b96-ac1e-a2962a402336}";
        const string wtDelegationConsole = "{2EACA947-7F5F-4CFA-BA87-8F7FBEEFBE69}";
        const string wtDelegationTerminal = "{E12CFF52-A866-4C77-9A90-F43CFAA645B7}";

        try
        {
            var pwshProgramFiles = @"C:\Program Files\PowerShell\7\pwsh.exe";
            var pwshPath = File.Exists(pwshProgramFiles)
                ? pwshProgramFiles
                : ProcessRunner.FindExecutableInPath("pwsh");

            if (string.IsNullOrWhiteSpace(pwshPath))
            {
                return (false, "PowerShell 7 (pwsh.exe) is not installed yet. Install 'PowerShell 7 (Default Shell)' first.");
            }

            if (File.Exists(pwshProgramFiles))
                AddDirectoryToUserPath(@"C:\Program Files\PowerShell\7", onLog, prepend: false);

            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var candidateSettings = new[]
            {
                Path.Combine(localAppData, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
                Path.Combine(localAppData, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
                Path.Combine(localAppData, "Microsoft", "Windows Terminal", "settings.json")
            };

            int updatedTerminals = 0;
            foreach (var settingsPath in candidateSettings)
            {
                if (!File.Exists(settingsPath)) continue;

                try
                {
                    // Keep a safety backup right beside settings.json
                    File.Copy(settingsPath, settingsPath + ".bak", overwrite: true);

                    var raw = File.ReadAllText(settingsPath);
                    var docOpts = new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    };
                    var root = JsonNode.Parse(raw, documentOptions: docOpts) as JsonObject;
                    if (root is null) continue;

                    var profilesObj = root["profiles"] as JsonObject ?? new JsonObject();
                    root["profiles"] = profilesObj;
                    var listArr = profilesObj["list"] as JsonArray ?? new JsonArray();
                    profilesObj["list"] = listArr;

                    string? chosenGuid = null;
                    foreach (var node in listArr)
                    {
                        if (node is not JsonObject pObj) continue;
                        var source = pObj["source"]?.GetValue<string>();
                        var cmd = pObj["commandline"]?.GetValue<string>();
                        var guid = pObj["guid"]?.GetValue<string>();

                        if (string.Equals(source, "Windows.Terminal.PowershellCore", StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(cmd) && cmd.Contains("pwsh", StringComparison.OrdinalIgnoreCase)))
                        {
                            pObj["hidden"] = false;
                            if (!string.IsNullOrWhiteSpace(guid))
                                chosenGuid = guid;
                            break;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(chosenGuid))
                    {
                        chosenGuid = officialPwshGuid;
                        listArr.Add(new JsonObject
                        {
                            ["guid"] = chosenGuid,
                            ["name"] = "PowerShell 7",
                            ["source"] = "Windows.Terminal.PowershellCore",
                            ["hidden"] = false
                        });
                    }

                    root["defaultProfile"] = chosenGuid;

                    var writeOpts = new JsonSerializerOptions { WriteIndented = true };
                    File.WriteAllText(settingsPath, root.ToJsonString(writeOpts));
                    updatedTerminals++;
                    onLog?.Invoke($"Set Windows Terminal defaultProfile to PowerShell 7 ({chosenGuid}) in {settingsPath}");
                }
                catch (Exception ex)
                {
                    onLog?.Invoke($"Could not update Windows Terminal settings at '{settingsPath}': {ex.Message}");
                }
            }

            // Set Windows Terminal as Windows 11's default terminal host so PowerShell 7 opens by default
            if (updatedTerminals > 0)
            {
                try
                {
                    using var startupKey = Registry.CurrentUser.CreateSubKey(@"Console\%%Startup");
                    startupKey?.SetValue("DelegationConsole", wtDelegationConsole, RegistryValueKind.String);
                    startupKey?.SetValue("DelegationTerminal", wtDelegationTerminal, RegistryValueKind.String);
                    onLog?.Invoke("Configured Windows 11 default terminal host (HKCU\\Console\\%%Startup) to Windows Terminal.");
                }
                catch (Exception ex)
                {
                    onLog?.Invoke($"Note: Could not update HKCU\\Console\\%%Startup: {ex.Message}");
                }

                return (true, "PowerShell 7 is now configured as the default shell in Windows Terminal (and Windows 11 default console host).");
            }

            return (true, $"PowerShell 7 detected at '{pwshPath}'. Open Windows Terminal once to generate settings.json, then click 'Set PowerShell 7 as Default' in Options.");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to set PowerShell 7 as default: {ex.Message}");
        }
    }
}
