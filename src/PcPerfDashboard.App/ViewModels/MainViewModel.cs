using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcPerfDashboard.App.Services;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;

namespace PcPerfDashboard.App.ViewModels;

public enum NavPage
{
    Overview,
    Cpu,
    Gpu,
    Memory,
    Storage,
    Network,
    GamingHub,
    FpsFrametime,
    Benchmarks,
    Overlay,
    SystemHealth,
    Processes,
    History,
    Alerts,
    Settings
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IHardwareMonitorService _hardware;
    private readonly IProcessMonitorService _processes;
    private readonly IFpsMonitorService _fps;
    private readonly IHistoryService _history;
    private readonly ISettingsService _settings;
    private readonly IDiagnosticLogger _logger;
    private readonly TrayIconService _tray;
    private readonly SystemHealthService _healthService;
    private readonly AlertService _alertService;
    private readonly GamingHubService _gamingHubService;
    private readonly BenchmarkService _benchmarkService;
    private readonly Action<string?>? _requestElevation;

    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private SystemSnapshot? _latestSnapshot;
    private DateTime _lastBalloonUtc = DateTime.MinValue;

    [ObservableProperty] private NavPage _currentPage = NavPage.Overview;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _isGamingMode;
    [ObservableProperty] private bool _isElevated;
    [ObservableProperty] private bool _canElevate;
    [ObservableProperty] private string _uptimeText = "00h 00m 00s";
    [ObservableProperty] private string _elevationBadgeText = "Standard User";
    [ObservableProperty] private string _hostSummaryText = Environment.MachineName;

    public bool IsWindowVisible { get; set; } = true;

    public OverviewViewModel Overview { get; }
    public GamingModeViewModel GamingMode { get; }
    public CpuViewModel Cpu { get; }
    public GpuViewModel Gpu { get; }
    public MemoryViewModel Memory { get; }
    public StorageViewModel Storage { get; }
    public NetworkViewModel Network { get; }
    public GamingHubViewModel GamingHub { get; }
    public FpsFrametimeViewModel FpsFrametime { get; }
    public BenchmarksViewModel Benchmarks { get; }
    public OverlayControlViewModel Overlay { get; }
    public SystemHealthViewModel SystemHealth { get; }
    public ProcessesViewModel Processes { get; }
    public HistoryViewModel History { get; }
    public AlertsViewModel Alerts { get; }
    public SettingsViewModel Settings { get; }
    public TutorialViewModel Tutorial { get; }

    public MainViewModel(
        IHardwareMonitorService hardware,
        IProcessMonitorService processes,
        IFpsMonitorService fps,
        IHistoryService history,
        ISettingsService settings,
        IDiagnosticLogger logger,
        TrayIconService tray,
        Action<string?>? requestElevation = null)
    {
        _hardware = hardware;
        _processes = processes;
        _fps = fps;
        _history = history;
        _settings = settings;
        _logger = logger;
        _tray = tray;
        _requestElevation = requestElevation;

        var priv = PrivilegeService.GetDiagnostics(hasPermissionLimitedSensors: false);
        _isElevated = priv.IsElevated;
        _canElevate = priv.IsElevationAvailable;
        _elevationBadgeText = priv.IsElevated ? "Administrator" : "Standard User";

        _healthService = new SystemHealthService(logger);
        _alertService = new AlertService(logger);
        _gamingHubService = new GamingHubService(logger, settings);
        _benchmarkService = new BenchmarkService(logger);

        Overview = new OverviewViewModel(NavigateTo, _fps);
        GamingMode = new GamingModeViewModel(Overview, FpsFrametime = new FpsFrametimeViewModel(_fps), ToggleGamingMode);
        Cpu = new CpuViewModel();
        Gpu = new GpuViewModel();
        Memory = new MemoryViewModel();
        Storage = new StorageViewModel();
        Network = new NetworkViewModel();
        GamingHub = new GamingHubViewModel(_gamingHubService, settings);
        Benchmarks = new BenchmarksViewModel(_benchmarkService, () => _latestSnapshot);
        Overlay = new OverlayControlViewModel(settings);
        SystemHealth = new SystemHealthViewModel(RestartAsAdministrator);
        Processes = new ProcessesViewModel(_processes, _logger);
        History = new HistoryViewModel(_history, _settings);
        Alerts = new AlertsViewModel(_alertService);
        Tutorial = new TutorialViewModel(_settings, NavigateTo);
        Settings = new SettingsViewModel(_settings, _logger, ApplyTheme, Tutorial, RestartAsAdministrator);

        _settings.SettingsChanged += (_, s) => ApplyTheme(s.Theme);
    }

    [RelayCommand]
    public void RestartAsAdministrator()
    {
        _requestElevation?.Invoke(CurrentPage.ToString());
    }

    public void Start(string? initialPage = null)
    {
        _hardware.Initialize();
        GamingHub.ScanGames();
        ApplyTheme(_settings.Current.Theme);

        if (!string.IsNullOrWhiteSpace(initialPage) && Enum.TryParse<NavPage>(initialPage, true, out var argPage))
        {
            CurrentPage = argPage;
        }
        else if (_settings.Current.RememberLastPage &&
            Enum.TryParse<NavPage>(_settings.Current.LastVisitedPage, true, out var savedPage))
        {
            CurrentPage = savedPage;
        }

        Tutorial.CheckFirstRun();

        _cts = new CancellationTokenSource();
        _pollTask = Task.Run(() => PollLoopAsync(_cts.Token));
    }

    [RelayCommand]
    public void NavigateTo(NavPage page)
    {
        CurrentPage = page;
        if (_settings.Current.RememberLastPage && _settings.Current.LastVisitedPage != page.ToString())
        {
            var cfg = _settings.Current.Clone();
            cfg.LastVisitedPage = page.ToString();
            _settings.Save(cfg);
        }
        if (page == NavPage.History) History.RefreshCharts();
        else if (page == NavPage.Settings) Settings.RefreshLogs();
        else if (page == NavPage.GamingHub) GamingHub.RefreshStatus();
    }

    [RelayCommand]
    public void TogglePause()
    {
        IsPaused = !IsPaused;
        _history.IsPaused = IsPaused;
        _logger.Info("Monitor", IsPaused ? "Monitoring paused by user." : "Monitoring resumed.");
    }

    [RelayCommand]
    public void ToggleGamingMode()
    {
        IsGamingMode = !IsGamingMode;
        if (IsGamingMode && _settings.Current.OverlayAutoShowOnGame && !Overlay.IsOverlayVisible)
        {
            Overlay.ShowOverlay();
        }
        _logger.Info("Monitor", IsGamingMode ? "Gaming Mode enabled (low-overhead telemetry)." : "Gaming Mode disabled.");
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        await PollOnceAsync();

        while (!ct.IsCancellationRequested)
        {
            int delayMs = Math.Clamp(_settings.Current.RefreshIntervalMs, 500, 10000);
            if (_settings.Current.Profile == MonitoringProfile.LowResource)
            {
                delayMs = Math.Max(delayMs * 3, 3000);
            }
            if (!IsWindowVisible && !Overlay.IsOverlayVisible)
            {
                delayMs = Math.Max(delayMs * 2, 2000);
            }
            try
            {
                await Task.Delay(delayMs, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (IsPaused) continue;
            await PollOnceAsync();
        }
    }

    private async Task PollOnceAsync()
    {
        try
        {
            var cfg = _settings.Current;
            var snapshot = _hardware.CollectSnapshot(cfg);
            FpsMetrics? fps = cfg.EnableFpsMonitoring ? _fps.Poll() : null;
            snapshot = snapshot with { Fps = fps };
            _latestSnapshot = snapshot;

            IReadOnlyList<ProcessInfoModel>? procList = null;
            if (cfg.EnableProcessMonitoring && (CurrentPage == NavPage.Processes || CurrentPage == NavPage.Memory))
            {
                procList = _processes.CollectProcesses();
            }

            double totalDiskRead = snapshot.Drives.Sum(d => d.ReadBytesPerSec);
            double totalDiskWrite = snapshot.Drives.Sum(d => d.WriteBytesPerSec);
            double totalNetDown = snapshot.Networks.Where(n => n.IsUp).Sum(n => n.DownloadBytesPerSec);
            double totalNetUp = snapshot.Networks.Where(n => n.IsUp).Sum(n => n.UploadBytesPerSec);
            var primaryGpu = snapshot.Gpus.FirstOrDefault();

            _history.RecordSample(new HistorySample(
                snapshot.TimestampUtc,
                snapshot.Cpu?.TotalLoadPercent ?? 0,
                snapshot.Cpu?.Temperature.Value,
                primaryGpu?.UtilizationPercent.Value,
                primaryGpu?.Temperature.Value,
                snapshot.Memory?.UsagePercent ?? 0,
                totalDiskRead,
                totalDiskWrite,
                totalNetDown,
                totalNetUp));

            var healthChecks = _healthService.Evaluate(snapshot, cfg);
            var activeAlerts = _alertService.Evaluate(snapshot, cfg);
            bool gameRunning = _gamingHubService.UpdateSessionFromTelemetry(snapshot, out bool gameJustStarted);

            if (gameJustStarted && cfg.AutoMonitorOnGameLaunch)
            {
                _fps.StartRecording();
            }

            if (cfg.EnableNotifications && !cfg.QuietMode && activeAlerts.Count > 0 && (DateTime.UtcNow - _lastBalloonUtc).TotalMinutes >= 2)
            {
                _lastBalloonUtc = DateTime.UtcNow;
                _tray.ShowBalloon(activeAlerts[0].RuleName, activeAlerts[0].Message);
            }

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted) return;

            await dispatcher.InvokeAsync(() =>
            {
                string traySummary = $"CPU {snapshot.Cpu?.TotalLoadPercent:F0}% | RAM {snapshot.Memory?.UsagePercent:F0}%" +
                                     (primaryGpu?.UtilizationPercent.IsAvailable == true
                                         ? $" | GPU {primaryGpu.UtilizationPercent.Value:F0}%"
                                         : "");
                _tray.UpdateSummary(traySummary, IsPaused);

                if (Overlay.IsOverlayVisible)
                {
                    Overlay.Update(snapshot, cfg);
                }

                if (gameJustStarted && cfg.OverlayAutoShowOnGame && !Overlay.IsOverlayVisible)
                {
                    Overlay.ShowOverlay();
                }
                else if (!gameRunning && cfg.OverlayAutoShowOnGame && Overlay.IsOverlayVisible && CurrentPage != NavPage.Overlay)
                {
                    Overlay.HideOverlay();
                }

                // When minimized to tray, skip heavy UI page updates
                if (!IsWindowVisible) return;

                UptimeText = FormatHelpers.FormatUptime(snapshot.Uptime);
                ElevationBadgeText = snapshot.IsElevated ? "Administrator" : "Standard User";
                HostSummaryText = $"{snapshot.HostName} • {snapshot.OsVersion}";

                // Always record compact chart rings, only sync heavy ObservableCollections for the active page
                if (CurrentPage == NavPage.Overview || IsGamingMode) Overview.Update(snapshot, cfg);
                Cpu.Update(snapshot.Cpu, cfg, syncCollections: CurrentPage == NavPage.Cpu);
                Gpu.Update(snapshot.Gpus, cfg);
                Memory.Update(snapshot.Memory, cfg);
                Storage.Update(snapshot.Drives, cfg, syncCollections: CurrentPage == NavPage.Storage);
                Network.Update(snapshot.Networks, cfg, syncCollections: CurrentPage == NavPage.Network);

                if (CurrentPage == NavPage.FpsFrametime || IsGamingMode) FpsFrametime.Update(snapshot, cfg);
                if (CurrentPage == NavPage.SystemHealth)
                {
                    bool limited = (snapshot.Cpu?.Temperature.IsAvailable == false) || snapshot.Fans.Count == 0;
                    SystemHealth.Update(healthChecks, limited);
                }
                if (CurrentPage == NavPage.Settings)
                {
                    bool limited = (snapshot.Cpu?.Temperature.IsAvailable == false) || snapshot.Fans.Count == 0;
                    Settings.UpdatePrivilegeStatus(limited);
                }
                if (CurrentPage == NavPage.Alerts) Alerts.Update(activeAlerts);
                if (CurrentPage == NavPage.GamingHub) GamingHub.RefreshStatus();

                if (procList is not null && !IsGamingMode)
                {
                    if (CurrentPage == NavPage.Processes) Processes.UpdateProcesses(procList);
                    if (CurrentPage == NavPage.Memory && snapshot.Memory is not null)
                        Memory.UpdateTopProcesses(procList, snapshot.Memory.TotalBytes);
                }

                if (CurrentPage == NavPage.History && !IsGamingMode)
                {
                    History.RefreshCharts();
                }
            });
        }
        catch (Exception ex)
        {
            _logger.Error("Monitor", "Error during monitoring poll cycle.", ex);
        }
    }

    private static void ApplyTheme(AppThemeMode mode)
    {
        var app = Application.Current;
        if (app is null) return;

        string uri = mode == AppThemeMode.Dark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
        var dict = new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) };
        if (app.Resources.MergedDictionaries.Count > 0)
            app.Resources.MergedDictionaries[0] = dict;
        else
            app.Resources.MergedDictionaries.Add(dict);
    }

    public void Dispose()
    {
        _gamingHubService.EndActiveSession();
        Overlay.Close();
        _cts?.Cancel();
        try { _pollTask?.Wait(1000); } catch { /* ignore */ }
        _cts?.Dispose();
    }
}

public sealed partial class GamingModeViewModel : ObservableObject
{
    public OverviewViewModel Overview { get; }
    public FpsFrametimeViewModel FpsFrametime { get; }
    private readonly Action _exitGamingMode;

    public GamingModeViewModel(OverviewViewModel overview, FpsFrametimeViewModel fpsFrametime, Action exitGamingMode)
    {
        Overview = overview;
        FpsFrametime = fpsFrametime;
        _exitGamingMode = exitGamingMode;
    }

    [RelayCommand]
    private void ExitGamingMode() => _exitGamingMode();
}
