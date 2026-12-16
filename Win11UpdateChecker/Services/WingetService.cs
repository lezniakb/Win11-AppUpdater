using System.Text.RegularExpressions;

namespace Win11UpdateChecker.Services;

public sealed record WingetPackageInfo(string Name, string Id, string Version, string? AvailableVersion, string Source);
public sealed record WingetShowInfo(string Version, string? HomepageUrl, string? ReleaseNotesUrl);

public sealed class WingetService
{
    public const int ExitCodeNoAppFound = -1978335212;        // 0x8A150014
    public const int ExitCodeNoApplicableUpdate = -1978335189; // 0x8A15002B
    public const int ExitCodeInstallFailed = -1978335226;      // 0x8A150006
    public const int ExitCodeAdminNotPermittedUserScope = -1978335107; // 0x8A15007D

    public bool IsAvailable => ProcessRunner.FindExecutableInPath("winget") is not null;

    public async Task<WingetShowInfo?> GetLatestPackageInfoAsync(string wingetId, CancellationToken ct = default)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(wingetId) || KnownAppsResolver.IsSyntheticWingetId(wingetId))
            return null;

        var result = await ProcessRunner.RunAsync(
            "winget",
            $"show --id \"{wingetId}\" -e --accept-source-agreements --disable-interactivity",
            timeoutMs: 30_000,
            cancellationToken: ct);

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            DiagnosticLogger.Warn("winget", $"winget show failed for '{wingetId}' (exit {result.ExitCode} / 0x{result.ExitCode:X8}): {result.StandardError.Trim()}");
            return null;
        }

        string? version = null;
        string? homepage = null;
        string? releaseNotes = null;

        foreach (var rawLine in result.StandardOutput.Split('\n'))
        {
            var line = rawLine.Trim();
            // Support both English and localized labels (e.g., Polish: Wersja:, Strona główna:, Adres URL informacji o wersji:)
            if (version is null && TryExtractLabelValue(line, out var v, "Version:", "Wersja:", "Version :"))
                version = v;
            else if (homepage is null && TryExtractLabelValue(line, out var h, "Homepage:", "Strona główna:", "Strona domowa:"))
                homepage = h;
            else if (releaseNotes is null && TryExtractLabelValue(line, out var r, "Release Notes Url:", "Adres URL informacji o wersji:"))
                releaseNotes = r;
        }

        return string.IsNullOrWhiteSpace(version) ? null : new WingetShowInfo(version, homepage, releaseNotes);
    }

    private static bool TryExtractLabelValue(string line, out string value, params string[] prefixes)
    {
        foreach (var p in prefixes)
        {
            if (line.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            {
                value = line[p.Length..].Trim();
                if (!string.IsNullOrWhiteSpace(value))
                    return true;
            }
        }
        value = string.Empty;
        return false;
    }

    public async Task<WingetPackageInfo?> TryAutoResolvePackageAsync(string appName, CancellationToken ct = default)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(appName)) return null;

        var cleanName = KnownAppsResolver.NormalizeAppName(appName);
        if (cleanName.Length < 3) return null;

        var matches = await SearchAsync(cleanName, limit: 8, ct);
        if (matches.Count == 0) return null;

        var exact = matches.FirstOrDefault(m =>
            !KnownAppsResolver.IsSyntheticWingetId(m.Id) &&
            KnownAppsResolver.NormalizeAppName(m.Name).Equals(cleanName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        var strong = matches.FirstOrDefault(m =>
            !KnownAppsResolver.IsSyntheticWingetId(m.Id) &&
            (m.Name.StartsWith(cleanName, StringComparison.OrdinalIgnoreCase) ||
             cleanName.StartsWith(KnownAppsResolver.NormalizeAppName(m.Name), StringComparison.OrdinalIgnoreCase)));
        return strong;
    }

    public async Task<Dictionary<string, WingetPackageInfo>> GetUpgradesAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<string, WingetPackageInfo>(StringComparer.OrdinalIgnoreCase);
        if (!IsAvailable) return map;

        var result = await ProcessRunner.RunAsync(
            "winget",
            "upgrade --accept-source-agreements --include-unknown --disable-interactivity",
            timeoutMs: 90_000,
            cancellationToken: ct);

        if (result.ExitCode != 0 && string.IsNullOrWhiteSpace(result.StandardOutput))
            DiagnosticLogger.Warn("winget", $"winget upgrade returned exit {result.ExitCode} (0x{result.ExitCode:X8}): {result.StandardError.Trim()}");

        foreach (var pkg in ParseWingetTable(result.StandardOutput, expectAvailableColumn: true))
        {
            if (!string.IsNullOrWhiteSpace(pkg.Id))
                map[pkg.Id] = pkg;
        }
        DiagnosticLogger.Debug("winget", $"winget upgrade parsed {map.Count} available upgrade(s).");
        return map;
    }

    public async Task<List<WingetPackageInfo>> GetInstalledPackagesAsync(CancellationToken ct = default)
    {
        if (!IsAvailable) return new List<WingetPackageInfo>();

        var result = await ProcessRunner.RunAsync(
            "winget",
            "list --accept-source-agreements --disable-interactivity",
            timeoutMs: 90_000,
            cancellationToken: ct);

        if (result.ExitCode != 0 && string.IsNullOrWhiteSpace(result.StandardOutput))
            DiagnosticLogger.Warn("winget", $"winget list returned exit {result.ExitCode} (0x{result.ExitCode:X8}): {result.StandardError.Trim()}");

        var parsed = ParseWingetTable(result.StandardOutput, expectAvailableColumn: true);
        DiagnosticLogger.Debug("winget", $"winget list parsed {parsed.Count} installed package(s).");
        return parsed;
    }

    public async Task<WingetPackageInfo?> GetSingleInstalledPackageAsync(string wingetId, CancellationToken ct = default)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(wingetId)) return null;
        var result = await ProcessRunner.RunAsync(
            "winget",
            $"list --id \"{wingetId}\" -e --accept-source-agreements --disable-interactivity",
            timeoutMs: 30_000,
            cancellationToken: ct);

        return ParseWingetTable(result.StandardOutput, expectAvailableColumn: true)
            .FirstOrDefault(p => p.Id.Equals(wingetId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<WingetPackageInfo?> GetSingleUpgradeAsync(string wingetId, CancellationToken ct = default)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(wingetId)) return null;
        var result = await ProcessRunner.RunAsync(
            "winget",
            $"upgrade --id \"{wingetId}\" -e --accept-source-agreements --include-unknown --disable-interactivity",
            timeoutMs: 30_000,
            cancellationToken: ct);

        return ParseWingetTable(result.StandardOutput, expectAvailableColumn: true)
            .FirstOrDefault(p => p.Id.Equals(wingetId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<List<WingetPackageInfo>> SearchAsync(string query, int limit = 25, CancellationToken ct = default)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(query))
            return new List<WingetPackageInfo>();

        var safeQuery = query.Replace("\"", "").Trim();
        var result = await ProcessRunner.RunAsync(
            "winget",
            $"search \"{safeQuery}\" -n {limit} --accept-source-agreements --disable-interactivity",
            timeoutMs: 45_000,
            cancellationToken: ct);

        return ParseWingetTable(result.StandardOutput, expectAvailableColumn: false);
    }

    public async Task<ProcessResult> UpgradePackageAsync(
        string wingetId,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        var args = $"upgrade --id \"{wingetId}\" -e --accept-package-agreements --accept-source-agreements --disable-interactivity";
        onLog?.Invoke($"Running: winget {args}");
        return await ProcessRunner.RunAsync("winget", args, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
    }

    public async Task<ProcessResult> InstallPackageAsync(
        string wingetId,
        string? customLocation = null,
        Action<string>? onLog = null,
        CancellationToken ct = default,
        string? scope = null)
    {
        var locationArg = !string.IsNullOrWhiteSpace(customLocation)
            ? $" --location \"{customLocation}\""
            : string.Empty;
        var scopeArg = !string.IsNullOrWhiteSpace(scope)
            ? $" --scope {scope}"
            : string.Empty;
        var args = $"install --id \"{wingetId}\" -e{locationArg}{scopeArg} --accept-package-agreements --accept-source-agreements --disable-interactivity";
        onLog?.Invoke($"Running: winget {args}");
        return await ProcessRunner.RunAsync("winget", args, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
    }

    public async Task<ProcessResult> UninstallPackageAsync(
        string wingetId,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        var args = $"uninstall --id \"{wingetId}\" -e --silent --accept-source-agreements --disable-interactivity";
        onLog?.Invoke($"Running: winget {args}");
        return await ProcessRunner.RunAsync("winget", args, timeoutMs: 600_000, onOutputLine: onLog, cancellationToken: ct);
    }

    /// <summary>
    /// Locale-independent winget table parser (works on English, Polish, German, French, etc. Windows locales!).
    /// Detects column offsets directly from the header line above the '----' divider.
    /// </summary>
    private static List<WingetPackageInfo> ParseWingetTable(string rawOutput, bool expectAvailableColumn)
    {
        var results = new List<WingetPackageInfo>();
        if (string.IsNullOrWhiteSpace(rawOutput))
            return results;

        var cleaned = Regex.Replace(rawOutput, @"\x1B\[[0-9;]*[A-Za-z]", string.Empty);
        var lines = cleaned.Split('\n')
            .Select(l =>
            {
                // Strip trailing Windows CRLF '\r' FIRST, then take content after any embedded spinner '\r'!
                var noTrailingCr = l.TrimEnd('\r');
                var idx = noTrailingCr.LastIndexOf('\r');
                return (idx >= 0 ? noTrailingCr[(idx + 1)..] : noTrailingCr).TrimEnd();
            })
            .ToList();

        int separatorIndex = -1;
        for (int i = 1; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.Length >= 20 && trimmed.All(c => c == '-'))
            {
                separatorIndex = i;
                break;
            }
        }

        if (separatorIndex <= 0)
            return results;

        var header = lines[separatorIndex - 1];

        // Extract column start positions dynamically regardless of Windows display language!
        var colMatches = Regex.Matches(header, @"(?:^|(?<=\s{2}))\S+");
        var colStarts = colMatches.Cast<Match>().Select(m => m.Index).ToList();

        // Expected columns:
        // 3 cols: Name, Id, Version
        // 4 cols (search): Name, Id, Version, Match/Source
        // 4 cols (list): Name, Id, Version, Source (or Available)
        // 5 cols (list/upgrade): Name, Id, Version, Available, Source
        if (colStarts.Count < 3)
            return results;

        int idIdx = colStarts[1];
        int verIdx = colStarts[2];
        bool has5Cols = colStarts.Count >= 5;
        int availIdx = has5Cols ? colStarts[3] : (expectAvailableColumn && colStarts.Count == 4 && !IsSourceHeader(header[colStarts[3]..]) ? colStarts[3] : -1);
        int srcIdx = has5Cols ? colStarts[4] : (availIdx < 0 && colStarts.Count >= 4 ? colStarts[3] : -1);

        for (int i = separatorIndex + 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            // Stop at localized summary footers (e.g. "12 upgrades available", "Dostępne uaktualnienia: 12", "The following...")
            if (Regex.IsMatch(line.Trim(), @"^\d+\s+\p{L}+", RegexOptions.IgnoreCase) && !line.Contains('.'))
                break;

            if (line.Length <= idIdx + 2)
                continue;

            try
            {
                string Slice(int start, int end)
                {
                    if (start < 0 || start >= line.Length) return string.Empty;
                    var len = end < 0 || end > line.Length ? line.Length - start : Math.Max(0, end - start);
                    return line.Substring(start, len).Trim();
                }

                var name = Slice(0, idIdx);
                var id = Slice(idIdx, verIdx);
                string version;
                string? available = null;
                string source = "winget";

                if (availIdx > verIdx)
                {
                    version = Slice(verIdx, availIdx);
                    available = Slice(availIdx, srcIdx > availIdx ? srcIdx : -1);
                    if (srcIdx > availIdx)
                        source = Slice(srcIdx, -1);
                }
                else
                {
                    version = Slice(verIdx, srcIdx > verIdx ? srcIdx : -1);
                    if (srcIdx > verIdx)
                        source = Slice(srcIdx, -1);
                }

                // Fallback whitespace-token split when wide Unicode symbols shift column offsets
                if (string.IsNullOrWhiteSpace(id) || id.Contains(' '))
                {
                    var tokens = Regex.Split(line.Trim(), @"\s{2,}");
                    if (tokens.Length >= 3)
                    {
                        name = tokens[0];
                        id = tokens[1];
                        version = tokens[2];
                        if (has5Cols && tokens.Length >= 5)
                        {
                            available = tokens[3];
                            source = tokens[4];
                        }
                        else if (tokens.Length == 4)
                        {
                            if (tokens[3].Equals("winget", StringComparison.OrdinalIgnoreCase) ||
                                tokens[3].Equals("msstore", StringComparison.OrdinalIgnoreCase))
                                source = tokens[3];
                            else if (expectAvailableColumn)
                                available = tokens[3];
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(id) || id.Contains(' '))
                    continue;

                if (string.IsNullOrWhiteSpace(available) || available.Equals("winget", StringComparison.OrdinalIgnoreCase))
                    available = null;

                results.Add(new WingetPackageInfo(name, id, version, available, string.IsNullOrWhiteSpace(source) ? "winget" : source));
            }
            catch { }
        }

        return results;
    }

    private static bool IsSourceHeader(string headerTail)
    {
        var t = headerTail.Trim().ToLowerInvariant();
        return t.StartsWith("source") || t.StartsWith("źródło") || t.StartsWith("zrodlo") || t.StartsWith("quelle") || t.StartsWith("match");
    }
}
