using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IDiagnosticLogger _logger;
    private readonly Action<AppThemeMode> _applyTheme;
    private readonly TutorialViewModel? _tutorial;
    private readonly Action? _restartAsAdmin;

    [ObservableProperty] private TutorialStepInfo? _selectedReplaySection;
    [ObservableProperty] private string _privilegeLevelText = "Standard User";
    [ObservableProperty] private string _elevationAvailableText = "Available via UAC";
    [ObservableProperty] private string _privilegeDetailsText = "";
    [ObservableProperty] private bool _canRestartAsAdmin;

    [ObservableProperty] private AppThemeMode _theme;
    [ObservableProperty] private MonitoringProfile _profile;
    [ObservableProperty] private int _refreshIntervalMs;
    [ObservableProperty] private int _historyDurationMinutes;
    [ObservableProperty] private TemperatureUnit _tempUnit;
    [ObservableProperty] private NetworkSpeedUnit _netSpeedUnit;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _minimizeToTray;
    [ObservableProperty] private bool _closeToTray;
    [ObservableProperty] private bool _rememberLastPage;
    [ObservableProperty] private bool _enableNotifications;
    [ObservableProperty] private bool _quietMode;
    [ObservableProperty] private double _cpuTempAlertCelsius;
    [ObservableProperty] private double _gpuTempAlertCelsius;

    [ObservableProperty] private bool _enableCpuMonitoring;
    [ObservableProperty] private bool _enableGpuMonitoring;
    [ObservableProperty] private bool _enableMemoryMonitoring;
    [ObservableProperty] private bool _enableStorageMonitoring;
    [ObservableProperty] private bool _enableNetworkMonitoring;
    [ObservableProperty] private bool _enableFanMonitoring;
    [ObservableProperty] private bool _enableFpsMonitoring;
    [ObservableProperty] private bool _enableProcessMonitoring;
    [ObservableProperty] private bool _persistHistoryToDisk;
    [ObservableProperty] private string _statusBanner = "";

    public ObservableCollection<DiagnosticLogEntry> RecentLogs { get; } = [];

    public AppThemeMode[] ThemeOptions { get; } = [AppThemeMode.Dark, AppThemeMode.Light];
    public MonitoringProfile[] ProfileOptions { get; } = [MonitoringProfile.Desktop, MonitoringProfile.Gaming, MonitoringProfile.LowResource];
    public int[] RefreshOptions { get; } = [500, 1000, 2000, 5000];
    public int[] HistoryDurationOptions { get; } = [5, 15, 30, 60, 360, 1440];
    public TemperatureUnit[] TempUnitOptions { get; } = [TemperatureUnit.Celsius, TemperatureUnit.Fahrenheit];
    public NetworkSpeedUnit[] NetUnitOptions { get; } = [NetworkSpeedUnit.BytesPerSec, NetworkSpeedUnit.BitsPerSec];

    public SettingsViewModel(
        ISettingsService settingsService,
        IDiagnosticLogger logger,
        Action<AppThemeMode> applyTheme,
        TutorialViewModel? tutorial = null,
        Action? restartAsAdmin = null)
    {
        _settingsService = settingsService;
        _logger = logger;
        _applyTheme = applyTheme;
        _tutorial = tutorial;
        _restartAsAdmin = restartAsAdmin;
        _selectedReplaySection = tutorial?.TourSteps.FirstOrDefault();
        LoadFrom(_settingsService.Current);
        UpdatePrivilegeStatus(false);
    }

    public void UpdatePrivilegeStatus(bool hasPermissionLimitedSensors)
    {
        var diag = Core.Services.PrivilegeService.GetDiagnostics(hasPermissionLimitedSensors);
        PrivilegeLevelText = diag.CurrentLevelText;
        ElevationAvailableText = diag.IsElevated
            ? "Already running elevated"
            : (diag.IsElevationAvailable ? "Yes (Windows UAC)" : "Unavailable");
        PrivilegeDetailsText = diag.DetailsText;
        CanRestartAsAdmin = !diag.IsElevated && diag.IsElevationAvailable && _restartAsAdmin is not null;
    }

    [RelayCommand]
    private void RestartAsAdmin() => _restartAsAdmin?.Invoke();

    public IReadOnlyList<TutorialStepInfo> TutorialSections => _tutorial?.TourSteps ?? [];

    [RelayCommand]
    private void RestartTutorial() => _tutorial?.StartFullTutorial();

    [RelayCommand]
    private void ReplaySelectedSection()
    {
        if (SelectedReplaySection is not null)
            _tutorial?.ReplaySection(SelectedReplaySection.TargetPage);
    }

    private void LoadFrom(AppSettings s)
    {
        Theme = s.Theme;
        Profile = s.Profile;
        RefreshIntervalMs = s.RefreshIntervalMs;
        HistoryDurationMinutes = s.HistoryDurationMinutes;
        TempUnit = s.TempUnit;
        NetSpeedUnit = s.NetSpeedUnit;
        StartWithWindows = s.StartWithWindows;
        MinimizeToTray = s.MinimizeToTray;
        CloseToTray = s.CloseToTray;
        RememberLastPage = s.RememberLastPage;
        EnableNotifications = s.EnableNotifications;
        QuietMode = s.QuietMode;
        CpuTempAlertCelsius = s.CpuTempAlertCelsius;
        GpuTempAlertCelsius = s.GpuTempAlertCelsius;
        EnableCpuMonitoring = s.EnableCpuMonitoring;
        EnableGpuMonitoring = s.EnableGpuMonitoring;
        EnableMemoryMonitoring = s.EnableMemoryMonitoring;
        EnableStorageMonitoring = s.EnableStorageMonitoring;
        EnableNetworkMonitoring = s.EnableNetworkMonitoring;
        EnableFanMonitoring = s.EnableFanMonitoring;
        EnableFpsMonitoring = s.EnableFpsMonitoring;
        EnableProcessMonitoring = s.EnableProcessMonitoring;
        PersistHistoryToDisk = s.PersistHistoryToDisk;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        var s = _settingsService.Current.Clone();
        s.Theme = Theme;
        s.Profile = Profile;
        s.RefreshIntervalMs = RefreshIntervalMs;
        s.HistoryDurationMinutes = HistoryDurationMinutes;
        s.TempUnit = TempUnit;
        s.NetSpeedUnit = NetSpeedUnit;
        s.StartWithWindows = StartWithWindows;
        s.MinimizeToTray = MinimizeToTray;
        s.CloseToTray = CloseToTray;
        s.RememberLastPage = RememberLastPage;
        s.EnableNotifications = EnableNotifications;
        s.QuietMode = QuietMode;
        s.CpuTempAlertCelsius = CpuTempAlertCelsius;
        s.GpuTempAlertCelsius = GpuTempAlertCelsius;
        s.EnableCpuMonitoring = EnableCpuMonitoring;
        s.EnableGpuMonitoring = EnableGpuMonitoring;
        s.EnableMemoryMonitoring = EnableMemoryMonitoring;
        s.EnableStorageMonitoring = EnableStorageMonitoring;
        s.EnableNetworkMonitoring = EnableNetworkMonitoring;
        s.EnableFanMonitoring = EnableFanMonitoring;
        s.EnableFpsMonitoring = EnableFpsMonitoring;
        s.EnableProcessMonitoring = EnableProcessMonitoring;
        s.PersistHistoryToDisk = PersistHistoryToDisk;
        _settingsService.Save(s);
        _applyTheme(s.Theme);
        StatusBanner = $"Settings saved at {DateTime.Now:HH:mm:ss}.";
    }

    [RelayCommand]
    private void ExportBackup()
    {
        if (_settingsService is Core.Services.SettingsService concrete)
        {
            var dlg = new SaveFileDialog { Filter = "JSON Files (*.json)|*.json", FileName = "pcperfdashboard_backup.json" };
            if (dlg.ShowDialog() == true)
            {
                concrete.ExportBackup(dlg.FileName);
                StatusBanner = "Configuration backup exported.";
            }
        }
    }

    [RelayCommand]
    private void ImportBackup()
    {
        if (_settingsService is Core.Services.SettingsService concrete)
        {
            var dlg = new OpenFileDialog { Filter = "JSON Files (*.json)|*.json" };
            if (dlg.ShowDialog() == true && concrete.ImportBackup(dlg.FileName))
            {
                LoadFrom(_settingsService.Current);
                _applyTheme(_settingsService.Current.Theme);
                StatusBanner = "Configuration backup restored.";
            }
        }
    }

    [RelayCommand]
    private void ResetSettings()
    {
        var confirm = MessageBox.Show(
            "Reset all preferences, alert thresholds, and polling intervals back to default values?",
            "Reset Settings",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _settingsService.ResetToDefaults();
        LoadFrom(_settingsService.Current);
        _applyTheme(_settingsService.Current.Theme);
        StatusBanner = "Settings reset to defaults.";
    }

    [RelayCommand]
    public void RefreshLogs()
    {
        RecentLogs.Clear();
        foreach (var entry in _logger.GetRecentEntries().Reverse().Take(100))
        {
            RecentLogs.Add(entry);
        }
    }

    [RelayCommand]
    private async Task ExportLogsAsync()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Log Files (*.log;*.txt)|*.log;*.txt",
            FileName = $"pcperfdashboard_diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.log"
        };
        if (dlg.ShowDialog() == true)
        {
            await _logger.ExportAsync(dlg.FileName);
            MessageBox.Show($"Diagnostic logs exported to:\n{dlg.FileName}", "Export Complete",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
