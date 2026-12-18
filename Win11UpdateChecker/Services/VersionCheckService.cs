using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed class VersionCheckService
{
    private readonly HttpClient _httpClient;
    private readonly HttpClient _noRedirectClient;
    private readonly WingetService _wingetService;
    private readonly ConcurrentDictionary<string, (DateTime FetchedUtc, GitHubReleaseResult Result)> _ghCache = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _gitHubRateLimitUntilUtc = DateTime.MinValue;

    public VersionCheckService(WingetService wingetService)
    {
        _wingetService = wingetService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        _noRedirectClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _noRedirectClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));
    }

    public void ClearGitHubAuthCache()
    {
        _ghCache.Clear();
        _gitHubRateLimitUntilUtc = DateTime.MinValue;
    }

    public async Task CheckLatestVersionAsync(
        AppEntry app,
        AppSettings settings,
        Dictionary<string, WingetPackageInfo> wingetUpgrades,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (app.IsExcluded)
            return;

        KnownAppsResolver.EnrichApp(app);

        var wasInstalled = app.Status != AppUpdateStatus.NotInstalled && !string.IsNullOrWhiteSpace(app.InstalledVersion);

        // External-disk / self-updating manual editions (e.g., FreeFileSync Supporter Edition)
        // are kept visible with a clear badge and never overwritten via winget/free web installers.
        if (app.HasManualInstallBadge)
        {
            if (wasInstalled)
            {
                app.Status = AppUpdateStatus.UpToDate;
                app.LatestVersion = app.InstalledVersion;
                app.StatusDetail = app.ManualInstallNote ?? "Self-updating edition — install manually from external disk if reinstalling.";
            }
            else
            {
                app.Status = AppUpdateStatus.NotInstalled;
                app.LatestVersion = null;
                app.StatusDetail = app.ManualInstallNote ?? "Install manually from external disk.";
            }
            return;
        }

        app.Status = AppUpdateStatus.Checking;
        app.StatusDetail = "Checking remote feeds...";

        string? latest = null;
        string? sourceUsed = null;
        string? releaseUrl = null;
        string? assetUrl = null;
        string? assetApiUrl = null;

        try
        {
            // 0. Auto-resolve WingetId only if app has NO WingetId, NO GitHub repo, and NO official feed
            if (settings.UseWingetSource &&
                KnownAppsResolver.IsSyntheticWingetId(app.WingetId) &&
                string.IsNullOrWhiteSpace(app.GithubRepo) &&
                string.IsNullOrWhiteSpace(app.OfficialVersionUrl))
            {
                var resolved = await _wingetService.TryAutoResolvePackageAsync(app.Name, ct);
                if (resolved is not null)
                {
                    app.WingetId = resolved.Id;
                    if (app.UpdateMethod == AppUpdateMethod.ManualDownload)
                        app.UpdateMethod = AppUpdateMethod.Winget;
                    if (!string.IsNullOrWhiteSpace(resolved.Version))
                    {
                        latest = AppDiscoveryService.CleanVersionString(resolved.Version);
                        sourceUsed = "winget (auto-matched)";
                    }
                    onLog?.Invoke($"Auto-matched '{app.Name}' to winget package '{resolved.Id}' (latest {resolved.Version}).");
                }
            }

            // 1. Check winget upgrade table first (zero extra network calls!)
            if (settings.UseWingetSource && !KnownAppsResolver.IsSyntheticWingetId(app.WingetId) &&
                wingetUpgrades.TryGetValue(app.WingetId!, out var upgrade) &&
                !string.IsNullOrWhiteSpace(upgrade.AvailableVersion))
            {
                latest = AppDiscoveryService.CleanVersionString(upgrade.AvailableVersion);
                sourceUsed = "winget";
            }

            // 2. Check official lightweight feed (VirtualBox LATEST.TXT, FFmpeg gyan.dev, Node.js dist/index.json)
            if (settings.UseGitHubAndOfficialFeeds && !string.IsNullOrWhiteSpace(app.OfficialVersionUrl) && string.IsNullOrWhiteSpace(latest))
            {
                if (app.OfficialVersionUrl.Contains("nodejs.org/dist/index.json", StringComparison.OrdinalIgnoreCase))
                {
                    var nodeVer = await FetchLatestNodeJsVersionAsync(app.InstalledVersion, ct);
                    if (!string.IsNullOrWhiteSpace(nodeVer))
                    {
                        latest = nodeVer;
                        sourceUsed = "nodejs.org";
                        releaseUrl = "https://nodejs.org/en/download";
                    }
                }
                else
                {
                    var official = await FetchPlainTextVersionAsync(app.OfficialVersionUrl, ct);
                    if (!string.IsNullOrWhiteSpace(official))
                    {
                        latest = AppDiscoveryService.CleanVersionString(official);
                        sourceUsed = "Official Feed";
                        releaseUrl = app.HomepageUrl;
                    }
                }
            }

            // 3. Query `winget show --id` BEFORE GitHub API for standard non-portable winget apps (saves GitHub API quota!)
            if (settings.UseWingetSource && string.IsNullOrWhiteSpace(latest) && !app.IsPortable && !KnownAppsResolver.IsSyntheticWingetId(app.WingetId))
            {
                var showInfo = await _wingetService.GetLatestPackageInfoAsync(app.WingetId!, ct);
                if (showInfo is not null)
                {
                    latest = AppDiscoveryService.CleanVersionString(showInfo.Version);
                    sourceUsed = "winget repo";
                    if (string.IsNullOrWhiteSpace(app.HomepageUrl) && !string.IsNullOrWhiteSpace(showInfo.HomepageUrl))
                        app.HomepageUrl = showInfo.HomepageUrl;
                    if (string.IsNullOrWhiteSpace(releaseUrl) && !string.IsNullOrWhiteSpace(showInfo.ReleaseNotesUrl))
                        releaseUrl = showInfo.ReleaseNotesUrl;
                }
            }

            // 4. Check GitHub Releases (for portable/GitHub apps needing download URLs, apps without winget, or when winget returned nothing)
            bool needGitHub = settings.UseGitHubAndOfficialFeeds &&
                              !string.IsNullOrWhiteSpace(app.GithubRepo) &&
                              (app.IsPortable || app.UpdateMethod == AppUpdateMethod.GitHubInstaller || string.IsNullOrWhiteSpace(latest));

            if (needGitHub)
            {
                bool needsAsset = app.IsPortable || app.UpdateMethod == AppUpdateMethod.GitHubInstaller || string.IsNullOrWhiteSpace(app.WingetId);
                var gh = await FetchGitHubLatestSmartAsync(app.GithubRepo!, app.GithubAssetPattern, needsAsset, app.IsPortable, settings, ct);
                if (gh is not null)
                {
                    if (!string.IsNullOrWhiteSpace(gh.AssetDownloadUrl))
                        assetUrl = gh.AssetDownloadUrl;
                    if (!string.IsNullOrWhiteSpace(gh.AssetApiUrl))
                        assetApiUrl = gh.AssetApiUrl;
                    if (!string.IsNullOrWhiteSpace(gh.HtmlUrl))
                        releaseUrl = gh.HtmlUrl;

                    if (string.IsNullOrWhiteSpace(latest) ||
                        (!string.IsNullOrWhiteSpace(gh.Version) && app.Id != "ffmpeg" && CompareVersions(gh.Version, latest) > 0))
                    {
                        if (!string.IsNullOrWhiteSpace(gh.Version) && !gh.Version.Equals("latest", StringComparison.OrdinalIgnoreCase))
                        {
                            latest = gh.Version;
                            sourceUsed = "GitHub Releases";
                        }
                    }
                }
            }

            // 5. Final winget show fallback if portable app had no GitHub result
            if (settings.UseWingetSource && string.IsNullOrWhiteSpace(latest) && !KnownAppsResolver.IsSyntheticWingetId(app.WingetId))
            {
                var showInfo = await _wingetService.GetLatestPackageInfoAsync(app.WingetId!, ct);
                if (showInfo is not null)
                {
                    latest = AppDiscoveryService.CleanVersionString(showInfo.Version);
                    sourceUsed = "winget repo";
                }
            }

            app.LatestVersion = latest;
            if (!string.IsNullOrWhiteSpace(releaseUrl))
                app.ReleaseNotesUrl = releaseUrl;
            if (!string.IsNullOrWhiteSpace(assetUrl))
                app.DirectDownloadUrl = assetUrl;
            if (!string.IsNullOrWhiteSpace(assetApiUrl))
                app.DirectDownloadApiUrl = assetApiUrl;

            if (!wasInstalled)
            {
                app.Status = AppUpdateStatus.NotInstalled;
                app.StatusDetail = !string.IsNullOrWhiteSpace(latest)
                    ? $"Not installed (Latest: {latest} via {sourceUsed}). Ready to install & prepare folder."
                    : "Not installed. Click 'Install & Setup' to configure.";
                return;
            }

            if (string.IsNullOrWhiteSpace(latest))
            {
                app.Status = AppUpdateStatus.NoFeedFound;
                app.StatusDetail = "No automated winget or GitHub feed found for this app. Click 'Open Site' to check manually.";
                return;
            }

            var cmp = CompareVersionsForApp(app, latest, app.InstalledVersion!);
            if (cmp > 0)
            {
                if (app.IsPinned)
                {
                    app.Status = AppUpdateStatus.Pinned;
                    app.StatusDetail = $"Pinned at {app.InstalledVersion} (latest {latest} via {sourceUsed} ignored).";
                }
                else if (!string.IsNullOrWhiteSpace(app.SkippedVersion) &&
                         CompareVersions(latest, app.SkippedVersion) <= 0)
                {
                    app.Status = AppUpdateStatus.Pinned;
                    app.StatusDetail = $"Skipped v{app.SkippedVersion} — will notify when a newer release ships.";
                }
                else
                {
                    app.Status = AppUpdateStatus.UpdateAvailable;
                    app.StatusDetail = $"Update available via {sourceUsed}: {app.InstalledVersion} → {latest}";
                }
            }
            else if (app.IsPinned)
            {
                app.Status = AppUpdateStatus.Pinned;
                app.StatusDetail = $"Pinned at {app.InstalledVersion} (currently up to date).";
            }
            else
            {
                app.Status = AppUpdateStatus.UpToDate;
                app.StatusDetail = $"Up to date ({sourceUsed ?? "verified"}).";
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var errDetail = DiagnosticLogger.FormatException(ex);
            app.Status = wasInstalled ? AppUpdateStatus.Error : AppUpdateStatus.NotInstalled;
            app.StatusDetail = $"Check failed: {errDetail}";
            DiagnosticLogger.Error("VersionCheck", $"Failed checking '{app.Name}' (winget: {app.WingetId ?? "none"}, github: {app.GithubRepo ?? "none"})", ex);
            onLog?.Invoke($"Version check error for {app.Name}: {errDetail}");
        }
    }

    private async Task<string?> FetchLatestNodeJsVersionAsync(string? installedVersion, CancellationToken ct)
    {
        try
        {
            using var resp = await _httpClient.GetAsync("https://nodejs.org/dist/index.json", ct);
            if (!resp.IsSuccessStatusCode) return null;

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                return null;

            string? majorPrefix = null;
            if (!string.IsNullOrWhiteSpace(installedVersion))
            {
                var dot = installedVersion.IndexOf('.');
                if (dot > 0) majorPrefix = "v" + installedVersion[..dot] + ".";
            }

            string? overallLatest = null;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("version", out var vProp)) continue;
                var vStr = vProp.GetString();
                if (string.IsNullOrWhiteSpace(vStr)) continue;

                overallLatest ??= AppDiscoveryService.CleanVersionString(vStr);

                if (majorPrefix is not null && vStr.StartsWith(majorPrefix, StringComparison.OrdinalIgnoreCase))
                    return AppDiscoveryService.CleanVersionString(vStr);
            }

            return overallLatest;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("NodeJSFeed", $"Failed to fetch nodejs.org/dist/index.json: {DiagnosticLogger.FormatException(ex)}");
            return null;
        }
    }

    private async Task<string?> FetchPlainTextVersionAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await _httpClient.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var text = (await resp.Content.ReadAsStringAsync(ct)).Trim();
            var m = Regex.Match(text, @"([0-9]+(?:\.[0-9]+){1,3})");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("OfficialFeed", $"Failed to fetch '{url}': {DiagnosticLogger.FormatException(ex)}");
            return null;
        }
    }

    private sealed record GitHubReleaseResult(string Version, string HtmlUrl, string? AssetDownloadUrl, string? AssetApiUrl = null);

    /// <summary>
    /// Smart GitHub latest-release resolver:
    /// 1. Uses 10-minute in-memory cache.
    /// 2. When authenticated with a GitHub token (5,000 req/hr), uses the GitHub API directly for full asset + private repo support.
    /// 3. When anonymous and only version check is needed (or API is rate-limited), uses zero-rate-limit `github.com/{repo}/releases/latest` 302 redirect.
    /// </summary>
    private async Task<GitHubReleaseResult?> FetchGitHubLatestSmartAsync(
        string repo,
        string? assetPattern,
        bool needsAssetDownloadUrl,
        bool preferPortableZip,
        AppSettings settings,
        CancellationToken ct)
    {
        bool hasToken = GitHubAuthHelper.HasToken(settings);
        var cacheKey = $"{repo}|{assetPattern}|{preferPortableZip}|{settings.IncludePreReleases}|{hasToken}";
        if (_ghCache.TryGetValue(cacheKey, out var cached) && (DateTime.UtcNow - cached.FetchedUtc) < TimeSpan.FromMinutes(10))
        {
            if (!needsAssetDownloadUrl || !string.IsNullOrWhiteSpace(cached.Result.AssetDownloadUrl))
                return cached.Result;
        }

        // If anonymous and we don't need API asset enumeration (or API is currently rate-limited), use zero-rate-limit HTML redirect first!
        bool isRateLimited = !hasToken && DateTime.UtcNow < _gitHubRateLimitUntilUtc;

        if ((!hasToken && !needsAssetDownloadUrl && !settings.IncludePreReleases) || isRateLimited)
        {
            var viaRedirect = await FetchGitHubViaRedirectAsync(repo, assetPattern, settings, ct);
            if (viaRedirect is not null)
            {
                _ghCache[cacheKey] = (DateTime.UtcNow, viaRedirect);
                return viaRedirect;
            }
            if (isRateLimited)
                return null;
        }

        var viaApi = await FetchGitHubLatestApiAsync(repo, assetPattern, preferPortableZip, settings, ct);
        if (viaApi is not null)
        {
            _ghCache[cacheKey] = (DateTime.UtcNow, viaApi);
            return viaApi;
        }

        // Final fallback to zero-rate-limit redirect if API failed/rate-limited
        var fallback = await FetchGitHubViaRedirectAsync(repo, assetPattern, settings, ct);
        if (fallback is not null)
            _ghCache[cacheKey] = (DateTime.UtcNow, fallback);
        return fallback;
    }

    private async Task<GitHubReleaseResult?> FetchGitHubViaRedirectAsync(string repo, string? assetPattern, AppSettings settings, CancellationToken ct)
    {
        try
        {
            var latestUrl = $"https://github.com/{repo}/releases/latest";
            using var req = new HttpRequestMessage(HttpMethod.Head, latestUrl);
            GitHubAuthHelper.ApplyGitHubHeaders(req, req.RequestUri!, settings);
            using var resp = await _noRedirectClient.SendAsync(req, ct);

            if (resp.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.TemporaryRedirect)
            {
                var location = resp.Headers.Location?.ToString();
                if (!string.IsNullOrWhiteSpace(location))
                {
                    // Example Location: https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12
                    var tagIdx = location.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                    if (tagIdx >= 0)
                    {
                        var tag = Uri.UnescapeDataString(location[(tagIdx + "/releases/tag/".Length)..].TrimEnd('/'));
                        var version = ExtractNumericVersion(tag) ?? AppDiscoveryService.CleanVersionString(tag);

                        // Construct direct download URL for known exact-filename assets (like yt-dlp.exe)
                        string? assetUrl = null;
                        if (!string.IsNullOrWhiteSpace(assetPattern) && !assetPattern.StartsWith('.'))
                        {
                            assetUrl = $"https://github.com/{repo}/releases/download/{tag}/{assetPattern}";
                        }

                        DiagnosticLogger.Debug("GitHubRedirect", $"Resolved '{repo}' latest tag '{tag}' (v{version}) without consuming API quota.");
                        return new GitHubReleaseResult(version, location, assetUrl);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Debug("GitHubRedirect", $"Redirect lookup failed for '{repo}': {ex.Message}");
        }
        return null;
    }

    public async Task<string?> ResolveGitHubAssetDownloadUrlAsync(AppEntry app, AppSettings settings, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(app.GithubRepo)) return null;
        var gh = await FetchGitHubLatestSmartAsync(
            app.GithubRepo,
            app.GithubAssetPattern,
            needsAssetDownloadUrl: true,
            preferPortableZip: app.IsPortable,
            settings,
            ct);
        if (gh is not null)
        {
            if (!string.IsNullOrWhiteSpace(gh.HtmlUrl))
                app.ReleaseNotesUrl = gh.HtmlUrl;
            if (!string.IsNullOrWhiteSpace(gh.AssetDownloadUrl))
                app.DirectDownloadUrl = gh.AssetDownloadUrl;
            if (!string.IsNullOrWhiteSpace(gh.AssetApiUrl))
                app.DirectDownloadApiUrl = gh.AssetApiUrl;
            return gh.AssetDownloadUrl;
        }
        return null;
    }

    private async Task<GitHubReleaseResult?> FetchGitHubLatestApiAsync(
        string repo,
        string? assetPattern,
        bool preferPortableZip,
        AppSettings settings,
        CancellationToken ct)
    {
        var url = settings.IncludePreReleases
            ? $"https://api.github.com/repos/{repo}/releases?per_page=1"
            : $"https://api.github.com/repos/{repo}/releases/latest";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        GitHubAuthHelper.ApplyGitHubHeaders(request, request.RequestUri!, settings);

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var statusCode = (int)response.StatusCode;
            var remaining = response.Headers.TryGetValues("X-RateLimit-Remaining", out var vals) ? vals.FirstOrDefault() : null;
            if (statusCode == 403 && remaining == "0")
            {
                if (DateTime.UtcNow >= _gitHubRateLimitUntilUtc)
                {
                    var resetUtc = DateTime.UtcNow.AddMinutes(30);
                    if (response.Headers.TryGetValues("X-RateLimit-Reset", out var resetVals) &&
                        long.TryParse(resetVals.FirstOrDefault(), out var epoch))
                    {
                        resetUtc = DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
                    }
                    _gitHubRateLimitUntilUtc = resetUtc;
                    var modeHint = GitHubAuthHelper.HasToken(settings)
                        ? "Configured GitHub token API quota reached"
                        : "GitHub anonymous API quota reached (60/hr). Add a GitHub Token or Cookies in Options for 5,000 req/hr & uninterrupted downloads";
                    DiagnosticLogger.Warn("GitHubAPI", $"{modeHint}. Switching automatically to zero-rate-limit GitHub redirect lookup until {resetUtc.ToLocalTime():HH:mm}.");
                }
                return null;
            }
            if (statusCode == 404 && !settings.IncludePreReleases)
            {
                using var fallbackReq = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases?per_page=1");
                GitHubAuthHelper.ApplyGitHubHeaders(fallbackReq, fallbackReq.RequestUri!, settings);
                using var fallbackResp = await _httpClient.SendAsync(fallbackReq, ct);
                if (!fallbackResp.IsSuccessStatusCode)
                    return null;
                var fbJson = await fallbackResp.Content.ReadAsStringAsync(ct);
                using var fbDoc = JsonDocument.Parse(fbJson);
                if (fbDoc.RootElement.ValueKind == JsonValueKind.Array && fbDoc.RootElement.GetArrayLength() > 0)
                    return ParseReleaseElement(fbDoc.RootElement[0], assetPattern, preferPortableZip);
            }
            else
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                var snippet = body.Length > 200 ? body[..200] : body;
                DiagnosticLogger.Warn("GitHubAPI", $"GitHub API HTTP {statusCode} ({response.ReasonPhrase}) for '{repo}': {snippet}");
            }
            return null;
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0
            ? doc.RootElement[0]
            : doc.RootElement;

        return ParseReleaseElement(root, assetPattern, preferPortableZip);
    }

    private static GitHubReleaseResult? ParseReleaseElement(JsonElement release, string? assetPattern, bool preferPortableZip)
    {
        if (release.ValueKind != JsonValueKind.Object) return null;

        var tag = release.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? string.Empty : string.Empty;
        var name = release.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? string.Empty : string.Empty;
        var htmlUrl = release.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty;

        var version = ExtractNumericVersion(tag) ?? ExtractNumericVersion(name) ?? AppDiscoveryService.CleanVersionString(tag);

        var assets = new List<(string Name, string BrowserUrl, string? ApiUrl)>();
        if (release.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsProp.EnumerateArray())
            {
                var assetName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? string.Empty : string.Empty;
                var dl = asset.TryGetProperty("browser_download_url", out var du) ? du.GetString() : null;
                var apiUrl = asset.TryGetProperty("url", out var au) ? au.GetString() : null;
                if (!string.IsNullOrWhiteSpace(assetName) && !string.IsNullOrWhiteSpace(dl))
                    assets.Add((assetName, dl, apiUrl));
            }
        }

        var chosen = SelectBestWindowsAsset(assets, assetPattern, preferPortableZip);
        return new GitHubReleaseResult(version, htmlUrl, chosen?.BrowserUrl, chosen?.ApiUrl);
    }

    /// <summary>
    /// Intelligently selects the best Windows x64 GitHub release asset (.zip portable, .msi, or .exe installer),
    /// ignoring Linux/macOS/checksum artifacts.
    /// </summary>
    private static (string Name, string BrowserUrl, string? ApiUrl)? SelectBestWindowsAsset(
        List<(string Name, string BrowserUrl, string? ApiUrl)> assets,
        string? assetPattern,
        bool preferPortableZip)
    {
        if (assets.Count == 0) return null;

        // 1. Exact or explicit pattern match first
        if (!string.IsNullOrWhiteSpace(assetPattern))
        {
            var exact = assets.FirstOrDefault(a => a.Name.Equals(assetPattern, StringComparison.OrdinalIgnoreCase));
            if (exact.BrowserUrl is not null) return exact;

            var patternMatches = assets.Where(a => a.Name.Contains(assetPattern, StringComparison.OrdinalIgnoreCase) && IsWindowsCompatibleAsset(a.Name)).ToList();
            if (patternMatches.Count > 0)
            {
                var x64 = patternMatches.FirstOrDefault(a => IsX64Asset(a.Name));
                return x64.BrowserUrl is not null ? x64 : patternMatches[0];
            }
        }

        // 2. Score all Windows-compatible downloadable binaries/archives
        var winAssets = assets.Where(a => IsWindowsCompatibleAsset(a.Name)).ToList();
        if (winAssets.Count == 0) return null;

        int Score((string Name, string BrowserUrl, string? ApiUrl) a)
        {
            var n = a.Name.ToLowerInvariant();
            int score = 0;

            if (n.Contains("win") || n.Contains("windows") || n.EndsWith(".msi") || n.EndsWith(".exe")) score += 40;
            if (IsX64Asset(n)) score += 25;
            if (n.Contains("arm64") || n.Contains("aarch64") || n.Contains("x86") && !n.Contains("x86_64")) score -= 25;
            if (n.Contains("portable")) score += preferPortableZip ? 20 : 5;

            if (preferPortableZip)
            {
                if (n.EndsWith(".zip")) score += 35;
                else if (n.EndsWith(".7z")) score += 32;
                else if (n.EndsWith(".msi")) score += 25;
                else if (n.EndsWith(".exe")) score += 20;
            }
            else
            {
                if (n.EndsWith(".msi")) score += 35;
                else if (n.EndsWith(".exe")) score += 30;
                else if (n.EndsWith(".zip")) score += 18;
                else if (n.EndsWith(".7z")) score += 16;
            }

            return score;
        }

        return winAssets.OrderByDescending(Score).First();
    }

    private static bool IsWindowsCompatibleAsset(string name)
    {
        var n = name.ToLowerInvariant();
        if (!(n.EndsWith(".zip") || n.EndsWith(".7z") || n.EndsWith(".msi") || n.EndsWith(".exe")))
            return false;
        if (n.Contains("linux") || n.Contains("macos") || n.Contains("darwin") || n.Contains("osx") ||
            n.Contains("ubuntu") || n.Contains("debian") || n.Contains("fedora") || n.Contains("freebsd") ||
            n.Contains("android") || n.Contains("ios") || n.Contains("wasm") || n.Contains("source"))
            return false;
        return true;
    }

    private static bool IsX64Asset(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("x64") || n.Contains("x86_64") || n.Contains("amd64") || n.Contains("win64");
    }

    private static string? ExtractNumericVersion(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var m = Regex.Match(input, @"([0-9]+(?:\.[0-9]+){1,3})");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static int CompareVersionsForApp(AppEntry app, string remote, string local)
    {
        // OpenVPN MSI version convention: 2.7.1001 == OpenVPN 2.7.10 installer build I001
        if (app.Id.Equals("openvpn", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(app.WingetId, "OpenVPNTechnologies.OpenVPN", StringComparison.OrdinalIgnoreCase))
        {
            var rNorm = NormalizeOpenVpnVersion(remote);
            var lNorm = NormalizeOpenVpnVersion(local);
            return CompareVersions(rNorm, lNorm);
        }

        return CompareVersions(remote, local);
    }

    private static string NormalizeOpenVpnVersion(string v)
    {
        // Convert 2.7.1001 -> 2.7.10 (OpenVPN MSI encodes patch 10 + revision 01 as 1001)
        var m = Regex.Match(v, @"^(\d+)\.(\d+)\.(\d{3,4})$");
        if (m.Success && int.TryParse(m.Groups[3].Value, out int combined) && combined >= 100)
        {
            int patch = combined / 100;
            return $"{m.Groups[1].Value}.{m.Groups[2].Value}.{patch}";
        }
        return v;
    }

    public static int CompareVersions(string remote, string local)
    {
        if (string.IsNullOrWhiteSpace(remote) || string.IsNullOrWhiteSpace(local))
            return 0;

        if (remote.Equals(local, StringComparison.OrdinalIgnoreCase))
            return 0;

        bool rIsPre = IsPreReleaseTag(remote);
        bool lIsPre = IsPreReleaseTag(local);

        var rBase = StripPreReleaseSuffix(remote);
        var lBase = StripPreReleaseSuffix(local);

        var rParts = ExtractNumericTokens(rBase);
        var lParts = ExtractNumericTokens(lBase);

        if (rParts.Count == 0 || lParts.Count == 0)
            return string.Compare(remote, local, StringComparison.OrdinalIgnoreCase);

        bool rIsDate = rParts[0] >= 2020 && rParts[0] <= 2100 && rParts.Count >= 3;
        bool lIsDate = lParts[0] >= 2020 && lParts[0] <= 2100 && lParts.Count >= 3;
        if (rIsDate != lIsDate)
            return 0;

        int max = Math.Max(rParts.Count, lParts.Count);
        for (int i = 0; i < max; i++)
        {
            long rv = i < rParts.Count ? rParts[i] : 0;
            long lv = i < lParts.Count ? lParts[i] : 0;
            if (rv != lv)
                return rv.CompareTo(lv);
        }

        if (!rIsPre && lIsPre) return 1;
        if (rIsPre && !lIsPre) return -1;

        return 0;
    }

    private static bool IsPreReleaseTag(string s) =>
        Regex.IsMatch(s, @"(?:rc|beta|alpha|pre|dev)\d*", RegexOptions.IgnoreCase);

    private static string StripPreReleaseSuffix(string s) =>
        Regex.Replace(s, @"[-_.]?(?:rc|beta|alpha|pre|dev)\d*.*$", string.Empty, RegexOptions.IgnoreCase);

    private static List<long> ExtractNumericTokens(string s)
    {
        var matches = Regex.Matches(s, @"\d+");
        var list = new List<long>(matches.Count);
        foreach (Match m in matches)
        {
            if (long.TryParse(m.Value, out var val))
                list.Add(val);
        }
        return list;
    }
}
