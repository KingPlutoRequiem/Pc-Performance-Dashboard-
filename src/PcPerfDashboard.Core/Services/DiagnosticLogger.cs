using System.Text;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class DiagnosticLogger : IDiagnosticLogger
{
    private readonly RingBuffer<DiagnosticLogEntry> _recent = new(500);
    private readonly string _logFilePath;
    private readonly object _fileLock = new();
    private const long MaxLogFileBytes = 2 * 1024 * 1024; // 2 MB

    public DiagnosticLogger(string? baseDirectory = null)
    {
        string appDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcPerfDashboard");
        string logDir = Path.Combine(appDir, "logs");
        Directory.CreateDirectory(logDir);
        _logFilePath = Path.Combine(logDir, "diagnostics.log");
    }

    public void Info(string category, string message) => Write("INFO", category, message);
    public void Warn(string category, string message) => Write("WARN", category, message);

    public void Error(string category, string message, Exception? ex = null)
    {
        string full = ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}";
        Write("ERROR", category, full);
    }

    public IReadOnlyList<DiagnosticLogEntry> GetRecentEntries() => _recent.ToArray();

    public async Task ExportAsync(string filePath, CancellationToken ct = default)
    {
        var entries = _recent.ToArray();
        var sb = new StringBuilder();
        sb.AppendLine($"PcPerfDashboard Diagnostics Export - {DateTime.UtcNow:O}");
        sb.AppendLine($"OS: {Environment.OSVersion}");
        sb.AppendLine($"64-bit Process: {Environment.Is64BitProcess}");
        sb.AppendLine(new string('-', 72));
        foreach (var e in entries)
        {
            sb.AppendLine($"[{e.TimestampUtc:yyyy-MM-dd HH:mm:ss}] [{e.Level}] [{e.Category}] {e.Message}");
        }
        await File.WriteAllTextAsync(filePath, sb.ToString(), ct).ConfigureAwait(false);
    }

    private void Write(string level, string category, string message)
    {
        var entry = new DiagnosticLogEntry(DateTime.UtcNow, level, category, message);
        _recent.Add(entry);

        lock (_fileLock)
        {
            try
            {
                if (File.Exists(_logFilePath) && new FileInfo(_logFilePath).Length > MaxLogFileBytes)
                {
                    string backup = _logFilePath + ".old";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(_logFilePath, backup);
                }

                File.AppendAllText(
                    _logFilePath,
                    $"[{entry.TimestampUtc:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{category}] {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never crash the application.
            }
        }
    }
}
