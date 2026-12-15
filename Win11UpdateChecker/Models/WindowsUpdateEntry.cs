namespace Win11UpdateChecker.Models;

/// <summary>
/// Read-only representation of a pending Windows 11 OS update.
/// Strictly excluded from in-app installation or automated updating per user policy.
/// </summary>
public sealed class WindowsUpdateEntry
{
    public string Title { get; set; } = string.Empty;
    public string KbArticleIds { get; set; } = "—";
    public string Category { get; set; } = "Windows Update";
    public string Severity { get; set; } = "Unspecified";
    public string SizeFormatted { get; set; } = "—";
    public long MaxDownloadSizeBytes { get; set; }
    public bool RebootRequired { get; set; }
    public bool IsMandatory { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? SupportUrl { get; set; }
    public string PolicyStatus => "Excluded (Manual Only)";
    public string RebootLabel => RebootRequired ? "Restart Required" : "No Restart";
}
