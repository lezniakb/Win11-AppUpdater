using System.Diagnostics;
using System.IO;
using System.Text;

namespace Win11UpdateChecker.Services;

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut);

public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        string arguments,
        string? workingDirectory = null,
        int timeoutMs = 120_000,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Environment.CurrentDirectory : workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            },
            EnableRaisingEvents = true
        };

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            stdout.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            stderr.AppendLine(e.Data);
        };

        try
        {
            DiagnosticLogger.Debug("Process", $"Executing: {fileName} {arguments}");
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeoutCts = new CancellationTokenSource(timeoutMs);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            try
            {
                await process.WaitForExitAsync(linkedCts.Token);
                process.WaitForExit();
                var res = new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString(), false);
                if (res.ExitCode != 0)
                {
                    DiagnosticLogger.Debug("Process",
                        $"Non-zero exit {res.ExitCode} (0x{res.ExitCode:X8}) for '{fileName} {arguments}'. StdErr: {res.StandardError.Trim()}");
                }
                return res;
            }
            catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                DiagnosticLogger.Warn("Process", $"Command timed out after {timeoutMs}ms: {fileName} {arguments}");
                return new ProcessResult(-1, stdout.ToString(), $"Timed out after {timeoutMs / 1000}s.\n{stderr}", true);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            DiagnosticLogger.Error("Process", $"Failed to start '{fileName} {arguments}'", ex);
            return new ProcessResult(-1, stdout.ToString(), DiagnosticLogger.FormatException(ex), false);
        }
    }

    public static string? FindExecutableInPath(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName))
            return null;

        var candidates = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? new[] { exeName }
            : new[] { exeName + ".exe", exeName };

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathVar.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var name in candidates)
            {
                try
                {
                    var full = Path.Combine(dir.Trim('"'), name);
                    if (File.Exists(full))
                        return full;
                }
                catch
                {
                    // Ignore malformed PATH entries
                }
            }
        }
        return null;
    }

    public static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }

    public static void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
        }
        catch
        {
            // Ignore
        }
    }
}
