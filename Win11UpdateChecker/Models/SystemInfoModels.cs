namespace Win11UpdateChecker.Models;

public sealed class SystemSpecItem
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class SystemInfoSection
{
    public string Title { get; set; } = string.Empty;
    public string Icon { get; set; } = "💻";
    public List<SystemSpecItem> Items { get; set; } = new();
}

public sealed class SystemInfoReport
{
    public DateTime CapturedAt { get; set; } = DateTime.Now;
    public List<SystemInfoSection> Sections { get; set; } = new();
    public string PlainTextReport { get; set; } = string.Empty;
    public string ShortSummary { get; set; } = string.Empty;
}
