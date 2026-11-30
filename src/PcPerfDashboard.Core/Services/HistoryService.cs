using System.Globalization;
using System.Text;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class HistoryService : IHistoryService
{
    // 24 hours at 1-second resolution = 86400 samples (~6.5 MB max in RAM)
    private readonly RingBuffer<HistorySample> _samples = new(86400);
    private readonly IDiagnosticLogger _logger;
    private readonly ISettingsService _settings;
    private readonly string _localHistoryPath;
    private DateTime _lastFlushUtc = DateTime.UtcNow;
    private DateTime _lastFlushedSampleUtc = DateTime.MinValue;
    private const long MaxSessionCsvBytes = 10 * 1024 * 1024; // 10 MB cap

    public bool IsPaused { get; set; }

    public HistoryService(IDiagnosticLogger logger, ISettingsService settings, string? baseDirectory = null)
    {
        _logger = logger;
        _settings = settings;
        string appDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcPerfDashboard");
        Directory.CreateDirectory(appDir);
        _localHistoryPath = Path.Combine(appDir, "history_session.csv");
    }

    public void RecordSample(HistorySample sample)
    {
        if (IsPaused) return;
        _samples.Add(sample);

        var cfg = _settings.Current;
        if (cfg.PersistHistoryToDisk &&
            (DateTime.UtcNow - _lastFlushUtc).TotalSeconds >= cfg.HistoryFlushIntervalSeconds)
        {
            FlushToDisk();
        }
    }

    public IReadOnlyList<HistorySample> GetSamples(TimeSpan duration)
    {
        DateTime cutoff = DateTime.UtcNow - duration;
        return _samples.ToArray().Where(s => s.TimestampUtc >= cutoff).ToList();
    }

    public void Clear()
    {
        _samples.Clear();
        _logger.Info("History", "Historical performance buffer cleared.");
    }

    public async Task ExportCsvAsync(string filePath, TimeSpan duration, CancellationToken ct = default)
    {
        var data = GetSamples(duration);
        var sb = new StringBuilder(data.Count * 96);
        sb.AppendLine("TimestampUtc,CpuPercent,CpuTempC,GpuPercent,GpuTempC,MemoryPercent,DiskReadBytesPerSec,DiskWriteBytesPerSec,NetDownloadBytesPerSec,NetUploadBytesPerSec");

        foreach (var s in data)
        {
            sb.AppendLine(string.Join(",",
                s.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
                s.CpuPercent.ToString("F2", CultureInfo.InvariantCulture),
                s.CpuTempCelsius?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                s.GpuPercent?.ToString("F2", CultureInfo.InvariantCulture) ?? "",
                s.GpuTempCelsius?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                s.MemoryPercent.ToString("F2", CultureInfo.InvariantCulture),
                s.DiskReadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                s.DiskWriteBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                s.NetDownloadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                s.NetUploadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture)));
        }

        await File.WriteAllTextAsync(filePath, sb.ToString(), ct).ConfigureAwait(false);
        _logger.Info("History", $"Exported {data.Count} history samples to CSV.");
    }

    public async Task ExportJsonAsync(string filePath, TimeSpan duration, CancellationToken ct = default)
    {
        var data = GetSamples(duration);
        string json = System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(filePath, json, ct).ConfigureAwait(false);
        _logger.Info("History", $"Exported {data.Count} history samples to JSON.");
    }

    public void FlushToDisk()
    {
        _lastFlushUtc = DateTime.UtcNow;
        try
        {
            var data = _samples.ToArray();
            var newSamples = data.Where(s => s.TimestampUtc > _lastFlushedSampleUtc).ToList();
            if (newSamples.Count == 0) return;

            bool writeHeader = !File.Exists(_localHistoryPath) || new FileInfo(_localHistoryPath).Length == 0;
            if (!writeHeader && new FileInfo(_localHistoryPath).Length > MaxSessionCsvBytes)
            {
                string backup = _localHistoryPath + ".old";
                if (File.Exists(backup)) File.Delete(backup);
                File.Move(_localHistoryPath, backup);
                writeHeader = true;
            }

            var sb = new StringBuilder(newSamples.Count * 96);
            if (writeHeader)
            {
                sb.AppendLine("TimestampUtc,CpuPercent,CpuTempC,GpuPercent,GpuTempC,MemoryPercent,DiskReadBps,DiskWriteBps,NetDownBps,NetUpBps");
            }

            foreach (var s in newSamples)
            {
                sb.AppendLine(string.Join(",",
                    s.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
                    s.CpuPercent.ToString("F1", CultureInfo.InvariantCulture),
                    s.CpuTempCelsius?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                    s.GpuPercent?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                    s.GpuTempCelsius?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                    s.MemoryPercent.ToString("F1", CultureInfo.InvariantCulture),
                    s.DiskReadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                    s.DiskWriteBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                    s.NetDownloadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture),
                    s.NetUploadBytesPerSec.ToString("F0", CultureInfo.InvariantCulture)));
            }

            File.AppendAllText(_localHistoryPath, sb.ToString());
            _lastFlushedSampleUtc = newSamples[^1].TimestampUtc;
        }
        catch (Exception ex)
        {
            _logger.Warn("History", $"Failed to flush history to disk: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_settings.Current.PersistHistoryToDisk)
        {
            FlushToDisk();
        }
    }
}
