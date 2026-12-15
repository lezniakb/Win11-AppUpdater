using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record WindowsUpdateScanResult(
    List<WindowsUpdateEntry> PendingUpdates,
    List<WindowsUpdateEntry> RecentHistory,
    string StatusSummary);

/// <summary>
/// Strictly READ-ONLY Windows 11 OS update detector via Windows Update Agent (WUA) COM API.
/// By design, this service NEVER downloads, NEVER installs, and NEVER triggers Windows Updates.
/// </summary>
public sealed class WindowsUpdateService
{
    public async Task<WindowsUpdateScanResult> ScanWindowsUpdatesReadOnlyAsync(
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var pending = new List<WindowsUpdateEntry>();
            var history = new List<WindowsUpdateEntry>();
            object? sessionObj = null;

            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType is null)
                {
                    const string err = "Windows Update Agent COM service is not available.";
                    onLog?.Invoke(err);
                    return new WindowsUpdateScanResult(pending, history, err);
                }

                sessionObj = Activator.CreateInstance(sessionType);
                if (sessionObj is null)
                    return new WindowsUpdateScanResult(pending, history, "Failed to initialize Windows Update Session.");

                var searcher = ComHelper.Invoke(sessionObj, "CreateUpdateSearcher");
                if (searcher is null)
                    return new WindowsUpdateScanResult(pending, history, "Failed to create Update Searcher.");

                onLog?.Invoke("Querying Windows Update Agent online (READ-ONLY — installation excluded)...");
                ComHelper.SetProp(searcher, "Online", true);
                ComHelper.SetProp(searcher, "IncludePotentiallySupersededUpdates", false);

                object? searchResult;
                bool usedOfflineFallback = false;
                try
                {
                    // Check ALL pending Software updates (including optional/cumulative/Defender/hidden-flagged)
                    searchResult = ComHelper.Invoke(searcher, "Search", "IsInstalled=0 and Type='Software'");
                }
                catch (Exception onlineEx)
                {
                    DiagnosticLogger.Warn("Win11-RO", $"Online WUA search failed ({DiagnosticLogger.FormatException(onlineEx)}); retrying local WUA cache...");
                    onLog?.Invoke($"Online WUA search error ({DiagnosticLogger.FormatException(onlineEx)}); retrying local WUA cache...");
                    ComHelper.SetProp(searcher, "Online", false);
                    usedOfflineFallback = true;
                    searchResult = ComHelper.Invoke(searcher, "Search", "IsInstalled=0 and Type='Software'");
                }

                var updatesColl = ComHelper.GetProp(searchResult, "Updates");
                foreach (var u in ComHelper.EnumerateCollection(updatesColl))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        string title = ComHelper.GetString(u, "Title");
                        if (string.IsNullOrWhiteSpace(title)) title = "Windows 11 Update";

                        string description = ComHelper.GetString(u, "Description");
                        string severity = ComHelper.GetString(u, "MsrcSeverity");
                        if (string.IsNullOrWhiteSpace(severity)) severity = "Standard";

                        bool rebootRequired = ComHelper.GetProp(u, "RebootRequired") is bool rb && rb;
                        bool isMandatory = ComHelper.GetProp(u, "IsMandatory") is bool m && m;
                        bool isHidden = ComHelper.GetProp(u, "IsHidden") is bool h && h;
                        long maxBytes = 0;
                        var maxObj = ComHelper.GetProp(u, "MaxDownloadSize");
                        if (maxObj is not null)
                        {
                            try { maxBytes = Convert.ToInt64(maxObj); } catch { }
                        }

                        var kbList = new List<string>();
                        var kbsObj = ComHelper.GetProp(u, "KBArticleIDs");
                        foreach (var kb in ComHelper.EnumerateCollection(kbsObj))
                        {
                            var kbStr = kb?.ToString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(kbStr))
                                kbList.Add(kbStr.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ? kbStr : "KB" + kbStr);
                        }
                        if (kbList.Count == 0)
                        {
                            var mKb = Regex.Match(title, @"KB\d{6,8}", RegexOptions.IgnoreCase);
                            if (mKb.Success) kbList.Add(mKb.Value.ToUpperInvariant());
                        }

                        string category = "Windows 11 Update";
                        var catsObj = ComHelper.GetProp(u, "Categories");
                        var cats = ComHelper.EnumerateCollection(catsObj);
                        if (cats.Count > 0)
                        {
                            var catName = ComHelper.GetString(cats[0], "Name");
                            if (!string.IsNullOrWhiteSpace(catName)) category = catName;
                        }
                        if (isHidden) category += " (Hidden)";

                        string supportUrl = ComHelper.GetString(u, "SupportUrl");

                        pending.Add(new WindowsUpdateEntry
                        {
                            Title = title,
                            KbArticleIds = kbList.Count > 0 ? string.Join(", ", kbList) : "—",
                            Category = category,
                            Severity = severity,
                            MaxDownloadSizeBytes = maxBytes,
                            SizeFormatted = FormatBytes(maxBytes),
                            RebootRequired = rebootRequired,
                            IsMandatory = isMandatory,
                            Description = description,
                            SupportUrl = string.IsNullOrWhiteSpace(supportUrl) ? null : supportUrl
                        });
                    }
                    catch { }
                }

                // Also read recent Windows Update History (Read-Only) so user sees live WUA confirmation even when 0 are pending
                try
                {
                    int totalHistory = Convert.ToInt32(ComHelper.Invoke(searcher, "GetTotalHistoryCount") ?? 0);
                    int fetchCount = Math.Min(totalHistory, 20);
                    if (fetchCount > 0)
                    {
                        var histColl = ComHelper.Invoke(searcher, "QueryHistory", 0, fetchCount);
                        foreach (var h in ComHelper.EnumerateCollection(histColl))
                        {
                            try
                            {
                                string title = ComHelper.GetString(h, "Title");
                                if (string.IsNullOrWhiteSpace(title)) continue;

                                var dateObj = ComHelper.GetProp(h, "Date");
                                string dateStr = dateObj is DateTime dt ? dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "—";
                                int resultCode = Convert.ToInt32(ComHelper.GetProp(h, "ResultCode") ?? 0);
                                string resultLabel = resultCode switch
                                {
                                    2 => "Installed",
                                    3 => "Installed (With Errors)",
                                    4 => "Failed",
                                    5 => "Aborted",
                                    _ => "Recorded"
                                };

                                var mKb = Regex.Match(title, @"KB\d{6,8}", RegexOptions.IgnoreCase);
                                string kb = mKb.Success ? mKb.Value.ToUpperInvariant() : "—";
                                string supportUrl = ComHelper.GetString(h, "SupportUrl");

                                history.Add(new WindowsUpdateEntry
                                {
                                    Title = title,
                                    KbArticleIds = kb,
                                    Category = dateStr,
                                    Severity = resultLabel,
                                    SizeFormatted = "Installed",
                                    RebootRequired = false,
                                    SupportUrl = string.IsNullOrWhiteSpace(supportUrl) ? null : supportUrl
                                });
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                var modeNote = usedOfflineFallback ? "local cache" : "Windows Update online";
                var summary = pending.Count > 0
                    ? $"Detected {pending.Count} pending Windows 11 OS update(s) via {modeNote} (Read-Only · Excluded from installation)."
                    : $"Checked via {modeNote} at {DateTime.Now:HH:mm:ss}: 0 pending Windows 11 OS updates ({history.Count} recent history entries verified).";

                onLog?.Invoke(summary);
                return new WindowsUpdateScanResult(pending, history, summary);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var err = $"Windows Update read-only check failed: {DiagnosticLogger.FormatException(ex)}";
                DiagnosticLogger.Error("Win11-RO", err, ex);
                onLog?.Invoke(err);
                return new WindowsUpdateScanResult(pending, history, err);
            }
            finally
            {
                if (sessionObj is not null && Marshal.IsComObject(sessionObj))
                    Marshal.ReleaseComObject(sessionObj);
            }
        }, ct);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "—";
        string[] units = { "B", "KB", "MB", "GB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return $"{val:0.#} {units[idx]}";
    }
}
