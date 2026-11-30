namespace PcPerfDashboard.Core.Models;

public sealed record ProcessInfoModel(
    int Pid,
    string Name,
    string Status,
    double CpuPercent,
    long MemoryBytes,
    double DiskBytesPerSec,
    int ThreadCount,
    string? ExecutablePath,
    DateTime? StartTime,
    bool IsSystemCritical);

public sealed record HistorySample(
    DateTime TimestampUtc,
    double CpuPercent,
    double? CpuTempCelsius,
    double? GpuPercent,
    double? GpuTempCelsius,
    double MemoryPercent,
    double DiskReadBytesPerSec,
    double DiskWriteBytesPerSec,
    double NetDownloadBytesPerSec,
    double NetUploadBytesPerSec);

public sealed record DiagnosticLogEntry(
    DateTime TimestampUtc,
    string Level,
    string Category,
    string Message);
