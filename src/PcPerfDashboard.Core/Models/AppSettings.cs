namespace PcPerfDashboard.Core.Models;

public enum AppThemeMode
{
    Dark,
    Light
}

public enum TemperatureUnit
{
    Celsius,
    Fahrenheit
}

public enum NetworkSpeedUnit
{
    BytesPerSec,
    BitsPerSec
}

public enum OverlayLayoutMode
{
    Compact,
    Gaming,
    Advanced
}

public enum MonitoringProfile
{
    Desktop,
    Gaming,
    LowResource
}

public sealed class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public MonitoringProfile Profile { get; set; } = MonitoringProfile.Desktop;
    public int RefreshIntervalMs { get; set; } = 1000;
    public int HistoryDurationMinutes { get; set; } = 15;
    public int GraphPointCount { get; set; } = 90;
    public TemperatureUnit TempUnit { get; set; } = TemperatureUnit.Celsius;
    public NetworkSpeedUnit NetSpeedUnit { get; set; } = NetworkSpeedUnit.BytesPerSec;

    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool RememberLastPage { get; set; } = true;
    public string LastVisitedPage { get; set; } = "Overview";
    public bool CompactSidebar { get; set; } = false;

    // Alerts
    public bool EnableNotifications { get; set; } = true;
    public bool QuietMode { get; set; } = false;
    public double CpuTempAlertCelsius { get; set; } = 90.0;
    public double GpuTempAlertCelsius { get; set; } = 88.0;
    public double MemoryUsageAlertPercent { get; set; } = 90.0;
    public double LowDiskFreeAlertPercent { get; set; } = 10.0;
    public bool AlertOnMonitoringErrors { get; set; } = true;

    // Monitoring toggles
    public bool EnableCpuMonitoring { get; set; } = true;
    public bool EnableGpuMonitoring { get; set; } = true;
    public bool EnableMemoryMonitoring { get; set; } = true;
    public bool EnableStorageMonitoring { get; set; } = true;
    public bool EnableNetworkMonitoring { get; set; } = true;
    public bool EnableFanMonitoring { get; set; } = true;
    public bool EnableFpsMonitoring { get; set; } = true;
    public bool EnableProcessMonitoring { get; set; } = true;

    // History
    public bool PersistHistoryToDisk { get; set; } = true;
    public int HistoryFlushIntervalSeconds { get; set; } = 30;

    // Gaming Hub
    public bool AutoMonitorOnGameLaunch { get; set; } = true;
    public List<string> CustomGamePaths { get; set; } = [];

    // Performance Overlay
    public OverlayLayoutMode OverlayLayout { get; set; } = OverlayLayoutMode.Gaming;
    public double OverlayOpacity { get; set; } = 0.88;
    public bool OverlayAlwaysOnTop { get; set; } = true;
    public bool OverlayAutoShowOnGame { get; set; } = false;
    public bool OverlayShowCpu { get; set; } = true;
    public bool OverlayShowGpu { get; set; } = true;
    public bool OverlayShowRam { get; set; } = true;
    public bool OverlayShowFps { get; set; } = true;
    public bool OverlayShowTemps { get; set; } = true;
    public bool OverlayShowNetwork { get; set; } = false;

    // Onboarding Tutorial
    public bool HasCompletedTutorial { get; set; } = false;
    public bool TutorialDismissed { get; set; } = false;

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.CustomGamePaths = [.. CustomGamePaths];
        return copy;
    }
}
