using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record InstallRequest(
    AppEntry App,
    string TargetFolder,
    bool AddToUserPath,
    bool UsePortableDirectDownload);

public sealed class AppInstallerService
{
    private readonly WingetService _wingetService;
    private readonly HttpClient _httpClient;

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, UIntPtr wParam, string lParam,
        uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private static readonly IntPtr HWND_BROADCAST = new(0xffff);

    public AppInstallerService(WingetService wingetService)
    {
        _wingetService = wingetService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));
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
                return await DownloadAndDeployGitHubAssetAsync(app, folder, addToPath: app.IsPortable && settings.AutoEnsurePortableInPathOnUpdate, onLog, ct);
            }

            // 4. Winget upgrade (with automatic fallback to `winget install` when winget says 0x8A150014 No installed package found!)
            if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
            {
                var res = await _wingetService.UpgradePackageAsync(app.WingetId, onLog, ct);
                if (res.ExitCode == 0)
                    return (true, $"{app.Name} upgraded via winget.");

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
        CancellationToken ct = default)
    {
        var app = request.App;
        app.IsBusy = true;
        try
        {
            if (request.UsePortableDirectDownload && !string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
            {
                return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, onLog, ct);
            }

            // Prepare dedicated folder first if requested
            if (!string.IsNullOrWhiteSpace(request.TargetFolder))
            {
                Directory.CreateDirectory(request.TargetFolder);
                onLog?.Invoke($"Prepared dedicated directory: {request.TargetFolder}");
            }

            // Install via winget
            if (!string.IsNullOrWhiteSpace(app.WingetId) && _wingetService.IsAvailable)
            {
                var customLoc = app.IsPortable ? request.TargetFolder : null;
                var res = await _wingetService.InstallPackageAsync(app.WingetId, customLoc, onLog, ct);
                if (res.ExitCode == 0)
                {
                    if (request.AddToUserPath && !string.IsNullOrWhiteSpace(request.TargetFolder) && Directory.Exists(request.TargetFolder))
                    {
                        var pathToAdd = Directory.Exists(Path.Combine(request.TargetFolder, "bin"))
                            ? Path.Combine(request.TargetFolder, "bin")
                            : request.TargetFolder;
                        AddDirectoryToUserPath(pathToAdd, onLog);
                    }
                    return (true, $"{app.Name} installed successfully.");
                }

                // Fallback to direct download if winget failed and direct URL exists
                if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
                {
                    onLog?.Invoke("winget install returned non-zero; trying direct GitHub release download...");
                    return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, onLog, ct);
                }

                return (false, $"winget install failed for {app.Name} ({app.WingetId}).\n\n{DiagnosticLogger.FormatProcessFailure("winget", $"install --id \"{app.WingetId}\" -e", res)}");
            }

            if (!string.IsNullOrWhiteSpace(app.DirectDownloadUrl))
            {
                return await DownloadAndDeployGitHubAssetAsync(app, request.TargetFolder, request.AddToUserPath, onLog, ct);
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
        Action<string>? onLog,
        CancellationToken ct)
    {
        var downloadUrl = app.DirectDownloadUrl!;
        onLog?.Invoke($"Downloading {app.Name} from {downloadUrl}...");

        var fileName = Path.GetFileName(new Uri(downloadUrl).LocalPath);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = app.ExecutableName ?? $"{app.Id}.bin";

        var tempFile = Path.Combine(Path.GetTempPath(), $"Win11UC_{Guid.NewGuid():N}_{fileName}");

        try
        {
            using (var resp = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var input = await resp.Content.ReadAsStreamAsync(ct);
                await using var output = File.Create(tempFile);
                await input.CopyToAsync(output, ct);
            }

            // Case A: Windows MSI Installer (.msi)
            if (fileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            {
                onLog?.Invoke($"Download complete. Launching Windows Installer (.msi) for {app.Name}...");
                var msiArgs = $"/i \"{tempFile}\" /passive /norestart";
                var res = await ProcessRunner.RunAsync("msiexec.exe", msiArgs, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
                if (res.ExitCode is 0 or 3010)
                {
                    var note = res.ExitCode == 3010 ? " (a reboot may be required to finalize)" : string.Empty;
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
                    onLog?.Invoke($"{app.Name} setup installer completed cleanly.");
                    return (true, $"{app.Name} installed successfully via GitHub .exe installer.");
                }
                return (false, $"Setup installer exited with code {res.ExitCode} for {app.Name}.\n\n{DiagnosticLogger.FormatProcessFailure(fileName, string.Empty, res)}");
            }

            // Case C: Portable ZIP Archive (.zip) -> deploy directly into C:\Tools\<AppName>
            Directory.CreateDirectory(targetFolder);
            onLog?.Invoke($"Download complete. Deploying into {targetFolder}...");

            if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var extractDir = Path.Combine(Path.GetTempPath(), $"Win11UC_Extract_{Guid.NewGuid():N}");
                Directory.CreateDirectory(extractDir);
                try
                {
                    ZipFile.ExtractToDirectory(tempFile, extractDir, overwriteFiles: true);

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
}
