using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.App.ViewModels;

public enum TutorialStage
{
    Hidden,
    Welcome,
    GuidedTour,
    Wizard,
    Completed
}

public sealed record TutorialStepInfo(
    int StepNumber,
    NavPage TargetPage,
    string Title,
    string Description,
    string ProTip);

public sealed partial class TutorialViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly Action<NavPage> _navigate;
    private bool _singleSectionReplay;

    public IReadOnlyList<TutorialStepInfo> TourSteps { get; } =
    [
        new(1, NavPage.Overview, "System Overview",
            "Your command center at a glance. Check CPU, GPU, Memory, Storage, Network, FPS, and System Health within seconds. Click any hardware card to open its detailed view.",
            "System Health warns you immediately if temperatures, memory pressure, or disk space need attention."),
        new(2, NavPage.Cpu, "CPU Monitoring",
            "Track overall processor utilization, clock speed, package power, and individual core/thread activity in real time.",
            "CPU package temperature and power require Administrator privileges on most Windows systems."),
        new(3, NavPage.Gpu, "GPU Monitoring",
            "Your GPU renders games and 3D graphics. Monitor utilization, core & hotspot temperatures, VRAM usage, clock speeds, fan RPM, and power consumption.",
            "If you have both integrated and dedicated graphics, use the GPU dropdown to inspect each one independently."),
        new(4, NavPage.Memory, "Memory (RAM)",
            "See how much physical RAM is in use, available, cached, and committed, along with your installed memory modules and top memory-using apps.",
            "High memory pressure (>85%) can cause stuttering in games and apps."),
        new(5, NavPage.Storage, "Storage Drives",
            "Monitor capacity, free space, live read/write speeds, disk activity, and response latency for every connected SSD and HDD.",
            "Keep at least 10-15% free space on your OS and game drives for optimal performance."),
        new(6, NavPage.Network, "Network Activity",
            "Watch real-time download and upload speeds, link speed, and total session data across all network adapters.",
            "Use the adapter dropdown to isolate a specific Wi-Fi or Ethernet connection."),
        new(7, NavPage.GamingHub, "Gaming Hub",
            "Automatically detects Steam and Epic Games libraries or manually registered .exe titles and tracks per-game session telemetry.",
            "PC Performance never assumes every executable is a game—you stay in full control."),
        new(8, NavPage.FpsFrametime, "FPS & Frametime",
            "View live FPS, average FPS, 1% and 0.1% lows computed from real frame-time samples, and frame-time spikes via RTSS.",
            "Start RivaTuner Statistics Server (RTSS) alongside your game to stream live frame times."),
        new(9, NavPage.SystemHealth, "System Health",
            "Checks thermals, memory pressure, storage capacity, sensor coverage, and service errors in one place.",
            "Statuses distinguish between Healthy, Warning, Critical, Partial Data, and Unavailable."),
        new(10, NavPage.Processes, "Running Processes",
            "Find which apps are using the most CPU, RAM, or Disk I/O. Search by name or PID and inspect executable details safely in read-only mode.",
            "Click any row to view its executable path, start time, and system-critical status."),
        new(11, NavPage.History, "Performance History",
            "Review historical graphs from 5 minutes up to 24 hours. Hover over any chart for exact values, scroll to zoom, or export to CSV/JSON.",
            "History is stored in a fixed-size memory buffer so it never leaks RAM during long sessions."),
        new(12, NavPage.Settings, "Settings & Customization",
            "Customize themes, monitoring profiles, units, refresh rates, tray behavior, alert thresholds, and diagnostic logs—or restart this tutorial anytime.",
            "Enable 'Minimize to System Tray' to keep monitoring silently with minimal overhead.")
    ];

    [ObservableProperty] private TutorialStage _stage = TutorialStage.Hidden;
    [ObservableProperty] private int _currentStepIndex;
    [ObservableProperty] private string _stepTitle = "";
    [ObservableProperty] private string _stepDescription = "";
    [ObservableProperty] private string _stepProTip = "";
    [ObservableProperty] private string _progressLabel = "";
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] private bool _canGoBack;

    // Wizard quick-config bindings
    [ObservableProperty] private AppThemeMode _wizardTheme;
    [ObservableProperty] private TemperatureUnit _wizardTempUnit;
    [ObservableProperty] private NetworkSpeedUnit _wizardNetUnit;
    [ObservableProperty] private int _wizardRefreshMs;
    [ObservableProperty] private bool _wizardAutoMonitorGames;

    public AppThemeMode[] ThemeOptions { get; } = [AppThemeMode.Dark, AppThemeMode.Light];
    public TemperatureUnit[] TempUnitOptions { get; } = [TemperatureUnit.Celsius, TemperatureUnit.Fahrenheit];
    public NetworkSpeedUnit[] NetUnitOptions { get; } = [NetworkSpeedUnit.BytesPerSec, NetworkSpeedUnit.BitsPerSec];
    public int[] RefreshOptions { get; } = [500, 1000, 2000, 5000];

    public bool IsVisible => Stage != TutorialStage.Hidden;
    public bool IsWelcome => Stage == TutorialStage.Welcome;
    public bool IsTour => Stage == TutorialStage.GuidedTour;
    public bool IsWizard => Stage == TutorialStage.Wizard;
    public bool IsCompleted => Stage == TutorialStage.Completed;

    public TutorialViewModel(ISettingsService settings, Action<NavPage> navigate)
    {
        _settings = settings;
        _navigate = navigate;
        SyncWizardFromSettings();
    }

    partial void OnStageChanged(TutorialStage value)
    {
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(IsWelcome));
        OnPropertyChanged(nameof(IsTour));
        OnPropertyChanged(nameof(IsWizard));
        OnPropertyChanged(nameof(IsCompleted));
    }

    public void CheckFirstRun()
    {
        if (!_settings.Current.HasCompletedTutorial && !_settings.Current.TutorialDismissed)
        {
            Stage = TutorialStage.Welcome;
        }
    }

    [RelayCommand]
    public void StartFullTutorial()
    {
        _singleSectionReplay = false;
        CurrentStepIndex = 0;
        ApplyStep();
        Stage = TutorialStage.GuidedTour;
    }

    public void ReplaySection(NavPage page)
    {
        int idx = -1;
        for (int i = 0; i < TourSteps.Count; i++)
        {
            if (TourSteps[i].TargetPage == page) { idx = i; break; }
        }
        if (idx < 0) idx = 0;

        _singleSectionReplay = true;
        CurrentStepIndex = idx;
        ApplyStep();
        Stage = TutorialStage.GuidedTour;
    }

    [RelayCommand]
    private void StartLater()
    {
        Stage = TutorialStage.Hidden;
    }

    [RelayCommand]
    private void SkipTutorial()
    {
        var cfg = _settings.Current.Clone();
        cfg.TutorialDismissed = true;
        _settings.Save(cfg);
        Stage = TutorialStage.Hidden;
    }

    [RelayCommand]
    private void NextStep()
    {
        if (_singleSectionReplay)
        {
            Stage = TutorialStage.Hidden;
            return;
        }

        if (CurrentStepIndex < TourSteps.Count - 1)
        {
            CurrentStepIndex++;
            ApplyStep();
        }
        else
        {
            SyncWizardFromSettings();
            Stage = TutorialStage.Wizard;
        }
    }

    [RelayCommand]
    private void BackStep()
    {
        if (Stage == TutorialStage.Wizard)
        {
            CurrentStepIndex = TourSteps.Count - 1;
            ApplyStep();
            Stage = TutorialStage.GuidedTour;
            return;
        }

        if (CurrentStepIndex > 0)
        {
            CurrentStepIndex--;
            ApplyStep();
        }
    }

    [RelayCommand]
    private void FinishWizard()
    {
        var cfg = _settings.Current.Clone();
        cfg.Theme = WizardTheme;
        cfg.TempUnit = WizardTempUnit;
        cfg.NetSpeedUnit = WizardNetUnit;
        cfg.RefreshIntervalMs = WizardRefreshMs;
        cfg.AutoMonitorOnGameLaunch = WizardAutoMonitorGames;
        cfg.HasCompletedTutorial = true;
        cfg.TutorialDismissed = false;
        _settings.Save(cfg);

        _navigate(NavPage.Overview);
        Stage = TutorialStage.Completed;
    }

    [RelayCommand]
    private void CloseCompleted()
    {
        Stage = TutorialStage.Hidden;
    }

    private void ApplyStep()
    {
        var step = TourSteps[Math.Clamp(CurrentStepIndex, 0, TourSteps.Count - 1)];
        StepTitle = step.Title;
        StepDescription = step.Description;
        StepProTip = step.ProTip;
        ProgressLabel = _singleSectionReplay ? "Section Replay" : $"Step {step.StepNumber} of {TourSteps.Count}";
        ProgressPercent = _singleSectionReplay ? 100 : (step.StepNumber * 100.0) / TourSteps.Count;
        CanGoBack = !_singleSectionReplay && CurrentStepIndex > 0;
        _navigate(step.TargetPage);
    }

    private void SyncWizardFromSettings()
    {
        var s = _settings.Current;
        WizardTheme = s.Theme;
        WizardTempUnit = s.TempUnit;
        WizardNetUnit = s.NetSpeedUnit;
        WizardRefreshMs = s.RefreshIntervalMs;
        WizardAutoMonitorGames = s.AutoMonitorOnGameLaunch;
    }
}
