using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Interfaces;

public interface IDiagnosticLogger
{
    void Info(string category, string message);
    void Warn(string category, string message);
    void Error(string category, string message, Exception? ex = null);
    IReadOnlyList<DiagnosticLogEntry> GetRecentEntries();
    Task ExportAsync(string filePath, CancellationToken ct = default);
}

public interface ISettingsService
{
    AppSettings Current { get; }
    event EventHandler<AppSettings>? SettingsChanged;
    void Load();
    void Save(AppSettings settings);
    void ResetToDefaults();
    bool IsStartWithWindowsEnabled();
}

public interface IHardwareMonitorService : IDisposable
{
    void Initialize();
    SystemSnapshot CollectSnapshot(AppSettings settings);
}

public interface IProcessMonitorService : IDisposable
{
    IReadOnlyList<ProcessInfoModel> CollectProcesses();
}

public interface IFpsProvider : IDisposable
{
    string Name { get; }
    bool TryRead(out string? targetProcess, out double fps, out double frameTimeMs, out string statusMessage);
}

public interface IFpsMonitorService : IDisposable
{
    FpsMetrics Poll();
    void StartRecording();
    void StopRecording();
    void ResetSessionStats();
}

public interface IHistoryService : IDisposable
{
    bool IsPaused { get; set; }
    void RecordSample(HistorySample sample);
    IReadOnlyList<HistorySample> GetSamples(TimeSpan duration);
    void Clear();
    Task ExportCsvAsync(string filePath, TimeSpan duration, CancellationToken ct = default);
    Task ExportJsonAsync(string filePath, TimeSpan duration, CancellationToken ct = default);
    void FlushToDisk();
}
