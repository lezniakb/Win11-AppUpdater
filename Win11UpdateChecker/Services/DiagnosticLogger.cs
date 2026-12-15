using System.IO;
using System.Text;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

/// <summary>
/// Centralized thread-safe diagnostic logger that writes to both the in-app Activity Log UI
/// and a persistent daily log file in %LocalAppData%\Win11UpdateChecker\logs\.
/// </summary>
public static class DiagnosticLogger
{
    private static readonly object FileLock = new();
    public static bool VerboseEnabled { get; set; } = true;
    public static string LogsDirectory { get; }
    public static string CurrentLogFilePath => Path.Combine(LogsDirectory, $"app-{DateTime.Now:yyyy-MM-dd}.log");

    public static event Action<LogEntry>? EntryLogged;

    static DiagnosticLogger()
    {
        LogsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11UpdateChecker",
            "logs");
        try { Directory.CreateDirectory(LogsDirectory); } catch { }
    }

    public static void Info(string source, string message) => Write("INFO", source, message);
    public static void Warn(string source, string message) => Write("WARN", source, message);
    public static void Error(string source, string message, Exception? ex = null)
    {
        var full = ex is null ? message : $"{message} | {FormatException(ex)}";
        Write("ERROR", source, full);
    }

    public static void Debug(string source, string message)
    {
        if (!VerboseEnabled) return;
        Write("DEBUG", source, message);
    }

    public static void Write(string level, string source, string message)
    {
        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Level = level,
            Source = source,
            Message = message
        };

        try
        {
            lock (FileLock)
            {
                Directory.CreateDirectory(LogsDirectory);
                File.AppendAllText(CurrentLogFilePath, entry.FormattedLine + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch { }

        EntryLogged?.Invoke(entry);
    }

    public static string FormatException(Exception ex)
    {
        var sb = new StringBuilder();
        sb.Append($"{ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}");
        if (ex.InnerException is not null)
            sb.Append($" --> {ex.InnerException.GetType().Name} (0x{ex.InnerException.HResult:X8}): {ex.InnerException.Message}");
        return sb.ToString();
    }

    public static string FormatExceptionFull(Exception ex)
    {
        var sb = new StringBuilder();
        var cur = ex;
        int depth = 0;
        while (cur is not null && depth < 6)
        {
            if (depth > 0) sb.AppendLine("--- Inner Exception ---");
            sb.AppendLine($"Type: {cur.GetType().FullName}");
            sb.AppendLine($"HResult: 0x{cur.HResult:X8}");
            sb.AppendLine($"Message: {cur.Message}");
            if (!string.IsNullOrWhiteSpace(cur.StackTrace))
            {
                sb.AppendLine("StackTrace:");
                sb.AppendLine(cur.StackTrace);
            }
            cur = cur.InnerException;
            depth++;
        }
        return sb.ToString().TrimEnd();
    }

    public static string FormatProcessFailure(string fileName, string arguments, ProcessResult res)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Command: {fileName} {arguments}");
        sb.AppendLine(res.TimedOut
            ? "Result: TIMED OUT"
            : $"Exit Code: {res.ExitCode} (0x{res.ExitCode:X8})");
        if (!string.IsNullOrWhiteSpace(res.StandardError))
        {
            sb.AppendLine("--- STDERR ---");
            sb.AppendLine(res.StandardError.Trim());
        }
        if (!string.IsNullOrWhiteSpace(res.StandardOutput))
        {
            sb.AppendLine("--- STDOUT ---");
            var outText = res.StandardOutput.Trim();
            if (outText.Length > 2500)
                outText = "...(truncated)...\n" + outText[^2500..];
            sb.AppendLine(outText);
        }
        return sb.ToString().TrimEnd();
    }
}
