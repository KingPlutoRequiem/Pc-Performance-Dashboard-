namespace PcPerfDashboard.Core.Models;

public enum HealthStatus
{
    Healthy,
    Normal,
    Warning,
    Critical,
    PartialData,
    Unavailable
}

public sealed record SystemHealthCheck(
    string Component,
    HealthStatus Status,
    string Summary,
    string Details);

public sealed record AlertEvent(
    DateTime TimestampUtc,
    string RuleName,
    HealthStatus Severity,
    string Message,
    bool IsActive);

public sealed record InstalledGameInfo(
    string Id,
    string Name,
    string Platform,
    string InstallPath,
    string? ExecutablePath,
    string? ExecutableName,
    bool IsManual);

public sealed record GamingSessionRecord(
    Guid SessionId,
    string GameName,
    string Platform,
    DateTime StartedUtc,
    DateTime? EndedUtc,
    double DurationSeconds,
    double AvgCpuPercent,
    double AvgGpuPercent,
    double PeakCpuTempC,
    double PeakGpuTempC,
    double AvgFps,
    double OnePercentLowFps,
    double AvgRamPercent);

public enum BenchmarkKind
{
    Cpu,
    Gpu,
    Memory,
    Storage
}

public sealed record BenchmarkResult(
    Guid Id,
    BenchmarkKind Kind,
    string WorkloadName,
    string SourceDescription,
    DateTime TimestampUtc,
    double Score,
    string ScoreUnit,
    double DurationSeconds,
    double? PeakTempCelsius,
    double? ClockMhz,
    double? PowerWatts,
    string Details);
