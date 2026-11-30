using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PcPerfDashboard.App.Views;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;

namespace PcPerfDashboard.App.ViewModels;

public sealed partial class FpsFrametimeViewModel : ObservableObject
{
    private readonly IFpsMonitorService _fpsService;

    [ObservableProperty] private string _providerStatus = "Inactive";
    [ObservableProperty] private string _targetApp = "No 3D application detected";
    [ObservableProperty] private string _currentFpsText = "--";
    [ObservableProperty] private string _avgFpsText = "--";
    [ObservableProperty] private string _onePercentLowText = "--";
    [ObservableProperty] private string _pointOnePercentLowText = "--";
    [ObservableProperty] private string _minMaxFpsText = "-- / --";
    [ObservableProperty] private string _frameTimeText = "-- ms";
    [ObservableProperty] private string _spikeCountText = "0 spikes";
    [ObservableProperty] private string _samplesCountText = "0 frames";
    [ObservableProperty] private bool _isRecording;
    [ObservableProperty] private IReadOnlyList<double> _frameTimeHistory = [];

    // Correlated hardware telemetry
    [ObservableProperty] private string _gpuUtilText = "N/A";
    [ObservableProperty] private string _cpuUtilText = "0%";
    [ObservableProperty] private string _gpuTempText = "N/A";
    [ObservableProperty] private string _gpuPowerText = "N/A";
    [ObservableProperty] private string _ramUsageText = "0%";

    public FpsFrametimeViewModel(IFpsMonitorService fpsService)
    {
        _fpsService = fpsService;
    }

    [RelayCommand]
    private void ToggleRecording()
    {
        if (IsRecording) _fpsService.StopRecording();
        else _fpsService.StartRecording();
        IsRecording = !IsRecording;
    }

    [RelayCommand]
    private void ResetStats()
    {
        _fpsService.ResetSessionStats();
        AvgFpsText = "--";
        OnePercentLowText = "--";
        PointOnePercentLowText = "--";
        MinMaxFpsText = "-- / --";
        SpikeCountText = "0 spikes";
        SamplesCountText = "0 frames";
    }

    public void Update(SystemSnapshot s, AppSettings cfg)
    {
        if (s.Fps is not null)
        {
            var f = s.Fps;
            IsRecording = f.IsRecording;
            ProviderStatus = $"{f.ProviderName}: {f.StatusMessage}";
            TargetApp = f.TargetProcessName is not null ? $"Active Target: {f.TargetProcessName}" : "Waiting for 3D game via RTSS";
            CurrentFpsText = f.IsActive && f.CurrentFps.HasValue ? $"{f.CurrentFps.Value:F0}" : "--";
            AvgFpsText = f.AverageFps.HasValue ? $"{f.AverageFps.Value:F0}" : "--";
            OnePercentLowText = f.OnePercentLowFps.HasValue ? $"{f.OnePercentLowFps.Value:F0}" : "--";
            PointOnePercentLowText = f.PointOnePercentLowFps.HasValue ? $"{f.PointOnePercentLowFps.Value:F0}" : "--";
            MinMaxFpsText = f.MinFps.HasValue && f.MaxFps.HasValue ? $"{f.MinFps:F0} / {f.MaxFps:F0}" : "-- / --";
            FrameTimeText = f.FrameTimeMs.HasValue ? $"{f.FrameTimeMs.Value:F2} ms" : "-- ms";
            SpikeCountText = $"{f.FrameTimeSpikeCount} spikes (>33.3ms)";
            SamplesCountText = $"{f.TotalFramesSampled} frames sampled";
            FrameTimeHistory = f.RecentFrameTimesMs;
        }

        CpuUtilText = s.Cpu is not null ? $"{s.Cpu.TotalLoadPercent:F1}%" : "N/A";
        var gpu = s.Gpus.FirstOrDefault();
        GpuUtilText = gpu?.UtilizationPercent.IsAvailable == true ? $"{gpu.UtilizationPercent.Value:F0}%" : "N/A";
        GpuTempText = gpu?.Temperature.IsAvailable == true ? FormatHelpers.FormatTemperature(gpu.Temperature.Value, cfg.TempUnit) : "N/A";
        GpuPowerText = gpu?.PowerWatts.IsAvailable == true ? $"{gpu.PowerWatts.Value:F1} W" : "N/A";
        RamUsageText = s.Memory is not null ? $"{s.Memory.UsagePercent:F1}% ({FormatHelpers.FormatBytes(s.Memory.UsedBytes)})" : "N/A";
    }
}

public sealed partial class GamingHubViewModel : ObservableObject
{
    private readonly GamingHubService _gamingHub;
    private readonly ISettingsService _settings;

    [ObservableProperty] private string _activeSessionBanner = "No registered game currently running";
    [ObservableProperty] private bool _isGameRunning;
    [ObservableProperty] private bool _autoMonitorOnLaunch;
    [ObservableProperty] private InstalledGameInfo? _selectedGame;

    public ObservableCollection<InstalledGameInfo> Games { get; } = [];
    public ObservableCollection<GamingSessionRecord> Sessions { get; } = [];

    public GamingHubViewModel(GamingHubService gamingHub, ISettingsService settings)
    {
        _gamingHub = gamingHub;
        _settings = settings;
        _autoMonitorOnLaunch = settings.Current.AutoMonitorOnGameLaunch;
    }

    partial void OnAutoMonitorOnLaunchChanged(bool value)
    {
        var cfg = _settings.Current.Clone();
        cfg.AutoMonitorOnGameLaunch = value;
        _settings.Save(cfg);
    }

    [RelayCommand]
    public void ScanGames()
    {
        var found = _gamingHub.ScanInstalledGames();
        Games.Clear();
        foreach (var g in found) Games.Add(g);
        RefreshSessions();
    }

    [RelayCommand]
    private void AddManualGame()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Game Executables (*.exe)|*.exe",
            Title = "Register Game Executable"
        };
        if (dlg.ShowDialog() == true)
        {
            _gamingHub.AddManualGame(dlg.FileName);
            ScanGames();
        }
    }

    [RelayCommand]
    private void RemoveSelectedGame()
    {
        if (SelectedGame is { IsManual: true, ExecutablePath: not null })
        {
            _gamingHub.RemoveManualGame(SelectedGame.ExecutablePath);
            ScanGames();
        }
    }

    public void RefreshStatus()
    {
        if (_gamingHub.ActiveGame is not null)
        {
            IsGameRunning = true;
            ActiveSessionBanner = $"Active: {_gamingHub.ActiveGame.Name} ({_gamingHub.ActiveGame.Platform}) • {FormatHelpers.FormatUptime(_gamingHub.ActiveDuration)}";
        }
        else
        {
            IsGameRunning = false;
            ActiveSessionBanner = $"Monitoring {_gamesCountText()} registered game(s) — launch a game to track session telemetry";
        }
        RefreshSessions();
    }

    private string _gamesCountText() => Games.Count.ToString();

    private void RefreshSessions()
    {
        var list = _gamingHub.GetSessions();
        if (Sessions.Count != list.Count)
        {
            Sessions.Clear();
            foreach (var s in list) Sessions.Add(s);
        }
    }
}

public sealed partial class BenchmarksViewModel : ObservableObject
{
    private readonly BenchmarkService _benchmarks;
    private readonly Func<SystemSnapshot?> _getSnapshot;
    private CancellationTokenSource? _benchCts;

    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _statusText = "Ready — Select a hardware workload to run a real repeatable benchmark.";
    [ObservableProperty] private BenchmarkResult? _latestResult;

    public ObservableCollection<BenchmarkResult> History { get; } = [];

    public BenchmarksViewModel(BenchmarkService benchmarks, Func<SystemSnapshot?> getSnapshot)
    {
        _benchmarks = benchmarks;
        _getSnapshot = getSnapshot;
        RefreshHistory();
    }

    [RelayCommand]
    private void CancelBenchmark()
    {
        _benchCts?.Cancel();
        StatusText = "Cancelling benchmark...";
    }

    [RelayCommand]
    private async Task RunCpuAsync()
    {
        if (IsRunning) return;
        IsRunning = true;
        _benchCts = new CancellationTokenSource();
        StatusText = "Running Multi-Core CPU SHA-256 & Integer benchmark (2.5s)...";
        try
        {
            LatestResult = await _benchmarks.RunCpuBenchmarkAsync(_getSnapshot, _benchCts.Token);
            StatusText = $"CPU Benchmark complete: {LatestResult.Score:N0} {LatestResult.ScoreUnit}";
            RefreshHistory();
        }
        catch (OperationCanceledException) { StatusText = "CPU Benchmark cancelled."; }
        finally { _benchCts.Dispose(); _benchCts = null; IsRunning = false; }
    }

    [RelayCommand]
    private async Task RunMemoryAsync()
    {
        if (IsRunning) return;
        IsRunning = true;
        _benchCts = new CancellationTokenSource();
        StatusText = "Running Sequential Memory Bandwidth benchmark (1.8s)...";
        try
        {
            LatestResult = await _benchmarks.RunMemoryBenchmarkAsync(_getSnapshot, _benchCts.Token);
            StatusText = $"Memory Benchmark complete: {LatestResult.Score:N0} {LatestResult.ScoreUnit}";
            RefreshHistory();
        }
        catch (OperationCanceledException) { StatusText = "Memory Benchmark cancelled."; }
        finally { _benchCts.Dispose(); _benchCts = null; IsRunning = false; }
    }

    [RelayCommand]
    private async Task RunStorageAsync()
    {
        if (IsRunning) return;
        IsRunning = true;
        _benchCts = new CancellationTokenSource();
        StatusText = "Running 64 MB Sequential Disk Write-Through & Read benchmark...";
        try
        {
            LatestResult = await _benchmarks.RunStorageBenchmarkAsync(_getSnapshot, _benchCts.Token);
            StatusText = $"Storage Benchmark complete: {LatestResult.Score:N0} {LatestResult.ScoreUnit}";
            RefreshHistory();
        }
        catch (OperationCanceledException) { StatusText = "Storage Benchmark cancelled."; }
        finally { _benchCts.Dispose(); _benchCts = null; IsRunning = false; }
    }

    [RelayCommand]
    private async Task RunGpuAsync()
    {
        if (IsRunning) return;
        IsRunning = true;
        _benchCts = new CancellationTokenSource();
        var ct = _benchCts.Token;
        StatusText = "Running Direct2D / WPF Hardware Rasterization Pass (120 frames @ 1280x720)...";
        try
        {
            var rtb = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            var sw = Stopwatch.StartNew();
            const int frames = 120;

            for (int f = 0; f < frames; f++)
            {
                ct.ThrowIfCancellationRequested();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 1280, 720));
                    for (int i = 0; i < 180; i++)
                    {
                        var brush = new SolidColorBrush(Color.FromArgb(140, (byte)((i * 7 + f) % 255), (byte)((i * 13) % 255), 240));
                        brush.Freeze();
                        dc.DrawEllipse(brush, null, new Point((i * 29 + f * 5) % 1280, (i * 19 + f * 3) % 720), 42, 42);
                    }
                }
                rtb.Render(visual);
                await Task.Yield();
            }
            sw.Stop();
            double fps = frames / Math.Max(0.01, sw.Elapsed.TotalSeconds);
            LatestResult = _benchmarks.RecordGpuResult(fps, sw.Elapsed.TotalSeconds, $"{frames} frames rendered @ 1280x720", _getSnapshot());
            StatusText = $"GPU Render Pass complete: {LatestResult.Score:F1} FPS";
            RefreshHistory();
        }
        catch (OperationCanceledException) { StatusText = "GPU Benchmark cancelled."; }
        finally { _benchCts.Dispose(); _benchCts = null; IsRunning = false; }
    }

    private void RefreshHistory()
    {
        History.Clear();
        foreach (var r in _benchmarks.GetHistory()) History.Add(r);
    }
}

public sealed partial class OverlayControlViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private OverlayWindow? _window;

    [ObservableProperty] private bool _isOverlayVisible;
    [ObservableProperty] private OverlayLayoutMode _layout;
    [ObservableProperty] private double _opacity;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _autoShowOnGame;
    [ObservableProperty] private bool _showCpu;
    [ObservableProperty] private bool _showGpu;
    [ObservableProperty] private bool _showRam;
    [ObservableProperty] private bool _showFps;
    [ObservableProperty] private bool _showTemps;
    [ObservableProperty] private bool _showNetwork;

    // Live overlay display strings
    [ObservableProperty] private string _cpuLine = "CPU  0%  |  N/A";
    [ObservableProperty] private string _gpuLine = "GPU  N/A";
    [ObservableProperty] private string _ramLine = "RAM  0%";
    [ObservableProperty] private string _fpsLine = "FPS  --";
    [ObservableProperty] private string _netLine = "NET  ↓ 0 B/s  ↑ 0 B/s";

    public OverlayLayoutMode[] LayoutOptions { get; } = [OverlayLayoutMode.Compact, OverlayLayoutMode.Gaming, OverlayLayoutMode.Advanced];

    public OverlayControlViewModel(ISettingsService settings)
    {
        _settings = settings;
        var s = settings.Current;
        _layout = s.OverlayLayout;
        _opacity = s.OverlayOpacity;
        _alwaysOnTop = s.OverlayAlwaysOnTop;
        _autoShowOnGame = s.OverlayAutoShowOnGame;
        _showCpu = s.OverlayShowCpu;
        _showGpu = s.OverlayShowGpu;
        _showRam = s.OverlayShowRam;
        _showFps = s.OverlayShowFps;
        _showTemps = s.OverlayShowTemps;
        _showNetwork = s.OverlayShowNetwork;
    }

    partial void OnLayoutChanged(OverlayLayoutMode value) => SaveOverlayPrefs();
    partial void OnOpacityChanged(double value) { if (_window is not null) _window.Opacity = value; SaveOverlayPrefs(); }
    partial void OnAlwaysOnTopChanged(bool value) { if (_window is not null) _window.Topmost = value; SaveOverlayPrefs(); }
    partial void OnAutoShowOnGameChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowCpuChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowGpuChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowRamChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowFpsChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowTempsChanged(bool value) => SaveOverlayPrefs();
    partial void OnShowNetworkChanged(bool value) => SaveOverlayPrefs();

    private void SaveOverlayPrefs()
    {
        var cfg = _settings.Current.Clone();
        cfg.OverlayLayout = Layout;
        cfg.OverlayOpacity = Opacity;
        cfg.OverlayAlwaysOnTop = AlwaysOnTop;
        cfg.OverlayAutoShowOnGame = AutoShowOnGame;
        cfg.OverlayShowCpu = ShowCpu;
        cfg.OverlayShowGpu = ShowGpu;
        cfg.OverlayShowRam = ShowRam;
        cfg.OverlayShowFps = ShowFps;
        cfg.OverlayShowTemps = ShowTemps;
        cfg.OverlayShowNetwork = ShowNetwork;
        _settings.Save(cfg);
    }

    [RelayCommand]
    public void ToggleOverlay()
    {
        if (IsOverlayVisible) HideOverlay();
        else ShowOverlay();
    }

    public void ShowOverlay()
    {
        if (_window is null)
        {
            _window = new OverlayWindow(this);
            _window.Closed += (_, _) => { _window = null; IsOverlayVisible = false; };
        }
        _window.Topmost = AlwaysOnTop;
        _window.Opacity = Opacity;
        _window.Show();
        IsOverlayVisible = true;
    }

    public void HideOverlay()
    {
        _window?.Hide();
        IsOverlayVisible = false;
    }

    public void Update(SystemSnapshot s, AppSettings cfg)
    {
        if (s.Cpu is not null)
        {
            string t = s.Cpu.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(s.Cpu.Temperature.Value, cfg.TempUnit) : "N/A";
            string clk = s.Cpu.CurrentClockMhz.HasValue ? $"{s.Cpu.CurrentClockMhz.Value / 1000.0:F2}GHz" : "";
            CpuLine = ShowTemps ? $"CPU  {s.Cpu.TotalLoadPercent:F0}%  •  {t}  {clk}" : $"CPU  {s.Cpu.TotalLoadPercent:F0}%  {clk}";
        }

        var gpu = s.Gpus.FirstOrDefault();
        if (gpu is not null)
        {
            string util = gpu.UtilizationPercent.IsAvailable ? $"{gpu.UtilizationPercent.Value:F0}%" : "N/A";
            string gt = gpu.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(gpu.Temperature.Value, cfg.TempUnit) : "N/A";
            string pwr = gpu.PowerWatts.IsAvailable ? $"{gpu.PowerWatts.Value:F0}W" : "";
            GpuLine = ShowTemps ? $"GPU  {util}  •  {gt}  {pwr}" : $"GPU  {util}  {pwr}";
        }

        if (s.Memory is not null)
        {
            RamLine = $"RAM  {s.Memory.UsagePercent:F0}%  ({FormatHelpers.FormatBytes(s.Memory.UsedBytes)})";
        }

        if (s.Fps is not null)
        {
            FpsLine = s.Fps.IsActive && s.Fps.CurrentFps.HasValue
                ? $"FPS  {s.Fps.CurrentFps:F0}  (1%: {s.Fps.OnePercentLowFps?.ToString("F0") ?? "--"}  •  {s.Fps.FrameTimeMs:F1}ms)"
                : "FPS  -- (RTSS inactive)";
        }

        double down = s.Networks.Where(n => n.IsUp).Sum(n => n.DownloadBytesPerSec);
        double up = s.Networks.Where(n => n.IsUp).Sum(n => n.UploadBytesPerSec);
        NetLine = $"NET  ↓ {FormatHelpers.FormatBytesPerSec(down, cfg.NetSpeedUnit)}  ↑ {FormatHelpers.FormatBytesPerSec(up, cfg.NetSpeedUnit)}";
    }

    public void Close() => _window?.Close();
}

public sealed partial class SystemHealthViewModel : ObservableObject
{
    private readonly Action? _restartAsAdmin;

    [ObservableProperty] private HealthStatus _overallStatus = HealthStatus.PartialData;
    [ObservableProperty] private string _overallHeadline = "Evaluating system health...";
    [ObservableProperty] private bool _showElevateButton;
    [ObservableProperty] private string _privilegeNote = "";
    public ObservableCollection<SystemHealthCheck> Checks { get; } = [];

    public SystemHealthViewModel(Action? restartAsAdmin = null)
    {
        _restartAsAdmin = restartAsAdmin;
        UpdatePrivilegeBanner(false);
    }

    [RelayCommand]
    private void RestartAsAdmin() => _restartAsAdmin?.Invoke();

    public void Update(IReadOnlyList<SystemHealthCheck> checks, bool hasPermissionLimitedSensors = false)
    {
        Checks.Clear();
        foreach (var c in checks) Checks.Add(c);
        UpdatePrivilegeBanner(hasPermissionLimitedSensors);

        if (checks.Any(c => c.Status == HealthStatus.Critical))
        {
            OverallStatus = HealthStatus.Critical;
            OverallHeadline = "Critical — Immediate attention recommended";
        }
        else if (checks.Any(c => c.Status == HealthStatus.Warning))
        {
            OverallStatus = HealthStatus.Warning;
            OverallHeadline = "Warning — One or more thresholds or sensor limits detected";
        }
        else if (checks.Any(c => c.Status is HealthStatus.PartialData or HealthStatus.Unavailable))
        {
            OverallStatus = HealthStatus.PartialData;
            OverallHeadline = "Partial Data — Some hardware sensors are unavailable";
        }
        else
        {
            OverallStatus = HealthStatus.Healthy;
            OverallHeadline = "Healthy — All monitored sensors and subsystems normal";
        }
    }

    private void UpdatePrivilegeBanner(bool hasPermissionLimitedSensors)
    {
        var diag = PrivilegeService.GetDiagnostics(hasPermissionLimitedSensors);
        ShowElevateButton = !diag.IsElevated && diag.IsElevationAvailable && _restartAsAdmin is not null;
        PrivilegeNote = diag.DetailsText;
    }
}

public sealed partial class AlertsViewModel : ObservableObject
{
    private readonly AlertService _alertService;

    [ObservableProperty] private int _activeCount;
    public ObservableCollection<AlertEvent> ActiveAlerts { get; } = [];
    public ObservableCollection<AlertEvent> AlertHistory { get; } = [];

    public AlertsViewModel(AlertService alertService)
    {
        _alertService = alertService;
    }

    [RelayCommand]
    private void ClearHistory()
    {
        var confirm = MessageBox.Show(
            "Clear the alert history log?",
            "Clear Alert History",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _alertService.ClearHistory();
        AlertHistory.Clear();
    }

    public void Update(IReadOnlyList<AlertEvent> active)
    {
        ActiveAlerts.Clear();
        foreach (var a in active) ActiveAlerts.Add(a);
        ActiveCount = active.Count;

        var hist = _alertService.GetHistory();
        if (AlertHistory.Count != hist.Count)
        {
            AlertHistory.Clear();
            foreach (var h in hist) AlertHistory.Add(h);
        }
    }
}
