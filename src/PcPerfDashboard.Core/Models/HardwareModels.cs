namespace PcPerfDashboard.Core.Models;

/// <summary>
/// Represents a single hardware sensor reading with explicit availability and source metadata.
/// </summary>
public readonly record struct SensorValue(
    double? Value,
    string Unit,
    string Source,
    bool IsAvailable,
    string? UnavailableReason = null)
{
    public static SensorValue Available(double value, string unit, string source) =>
        new(value, unit, source, true, null);

    public static SensorValue Unavailable(string unit, string source, string reason) =>
        new(null, unit, source, false, reason);

    public string Format(string format = "F1") =>
        IsAvailable && Value.HasValue
            ? $"{Value.Value.ToString(format)} {Unit}"
            : "N/A";
}

public sealed record CpuCoreMetrics(
    int CoreIndex,
    string Name,
    double LoadPercent,
    double? ClockMhz,
    double? TemperatureCelsius);

public sealed record CpuMetrics(
    string ModelName,
    int PhysicalCores,
    int LogicalProcessors,
    double TotalLoadPercent,
    double? BaseClockMhz,
    double? CurrentClockMhz,
    double? MaxClockMhz,
    SensorValue Temperature,
    SensorValue PackagePowerWatts,
    IReadOnlyList<CpuCoreMetrics> PhysicalCoreLoads,
    IReadOnlyList<CpuCoreMetrics> Cores,
    string LoadSource);

public sealed record GpuMetrics(
    int Index,
    string Name,
    string Vendor,
    bool IsDedicated,
    SensorValue UtilizationPercent,
    SensorValue Temperature,
    SensorValue HotspotTemperature,
    SensorValue VramUsedMb,
    SensorValue VramTotalMb,
    SensorValue CoreClockMhz,
    SensorValue MemoryClockMhz,
    SensorValue PowerWatts,
    SensorValue FanRpm,
    SensorValue FanPercent);

public sealed record MemoryModuleInfo(
    string BankLabel,
    long CapacityBytes,
    int? SpeedMhz,
    string Manufacturer);

public sealed record MemoryMetrics(
    long TotalBytes,
    long UsedBytes,
    long AvailableBytes,
    long CachedBytes,
    long CommittedBytes,
    long CommitLimitBytes,
    double UsagePercent,
    long PageFileTotalBytes,
    long PageFileUsedBytes,
    int? ConfiguredSpeedMhz,
    string MemoryType,
    IReadOnlyList<MemoryModuleInfo> Modules,
    string Source);

public sealed record DriveMetrics(
    string Name,
    string DriveLetter,
    string ModelName,
    string RootPath,
    string DriveType,
    string MediaType,
    long TotalBytes,
    long UsedBytes,
    long FreeBytes,
    double UsagePercent,
    double ReadBytesPerSec,
    double WriteBytesPerSec,
    SensorValue ActivityPercent,
    SensorValue ResponseTimeMs,
    SensorValue Temperature);

public sealed record NetworkAdapterMetrics(
    string Id,
    string Name,
    string Description,
    string InterfaceType,
    bool IsUp,
    long LinkSpeedBps,
    double DownloadBytesPerSec,
    double UploadBytesPerSec,
    long TotalBytesReceived,
    long TotalBytesSent);

public sealed record FanMetrics(
    string Name,
    string Source,
    SensorValue Rpm,
    SensorValue ControlPercent);

public sealed record TemperatureEntry(
    string Label,
    string Category,
    string Source,
    SensorValue Reading,
    TemperatureLevel Level);

public enum TemperatureLevel
{
    Unavailable,
    Normal,
    Warm,
    High,
    Critical
}

public sealed record FpsMetrics(
    string ProviderName,
    bool IsActive,
    bool IsRecording,
    string StatusMessage,
    string? TargetProcessName,
    double? CurrentFps,
    double? AverageFps,
    double? MinFps,
    double? MaxFps,
    double? OnePercentLowFps,
    double? PointOnePercentLowFps,
    double? FrameTimeMs,
    int FrameTimeSpikeCount,
    int TotalFramesSampled,
    IReadOnlyList<double> RecentFrameTimesMs);

public sealed record SystemSnapshot(
    DateTime TimestampUtc,
    TimeSpan Uptime,
    string HostName,
    string OsVersion,
    bool IsElevated,
    CpuMetrics? Cpu,
    IReadOnlyList<GpuMetrics> Gpus,
    MemoryMetrics? Memory,
    IReadOnlyList<DriveMetrics> Drives,
    IReadOnlyList<NetworkAdapterMetrics> Networks,
    IReadOnlyList<FanMetrics> Fans,
    IReadOnlyList<TemperatureEntry> Temperatures,
    FpsMetrics? Fps);
