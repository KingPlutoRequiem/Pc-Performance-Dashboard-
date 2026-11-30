using System.Threading;
using System.Windows;
using PcPerfDashboard.App.Services;
using PcPerfDashboard.App.ViewModels;
using PcPerfDashboard.Core.Services;
using PcPerfDashboard.Core.Services.Fps;

namespace PcPerfDashboard.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\PcPerfDashboard_SingleInstance_v1";

    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private DiagnosticLogger? _logger;
    private SettingsService? _settings;
    private HybridHardwareMonitorService? _hardware;
    private ProcessMonitorService? _processes;
    private FpsMonitorService? _fps;
    private HistoryService? _history;
    private TrayIconService? _tray;
    private MainViewModel? _mainVm;
    private MainWindow? _mainWindow;
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool isElevatedHandover = e.Args.Contains("--elevated-handover", StringComparer.OrdinalIgnoreCase);
        _instanceMutex = new Mutex(false, SingleInstanceMutexName);

        try
        {
            _ownsMutex = _instanceMutex.WaitOne(isElevatedHandover ? 4000 : 150, false);
        }
        catch (AbandonedMutexException)
        {
            _ownsMutex = true;
        }

        if (!_ownsMutex)
        {
            MessageBox.Show("PC Performance Dashboard is already running (check your System Tray).",
                "PC Performance Dashboard", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _logger = new DiagnosticLogger();
        _logger.Info("App", $"Starting PC Performance Dashboard {Core.AppInfo.DisplayVersion} (Elevated: {PrivilegeService.IsCurrentProcessElevated()})...");

        DispatcherUnhandledException += (_, args) =>
        {
            _logger.Error("UnhandledUI", "Unhandled UI exception.", args.Exception);
            MessageBox.Show($"An unexpected error occurred:\n{args.Exception.Message}",
                "PC Performance Dashboard", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                _logger.Error("UnhandledDomain", "Fatal unhandled exception.", ex);
        };

        _settings = new SettingsService(_logger);
        _settings.Load();

        _hardware = new HybridHardwareMonitorService(_logger);
        _processes = new ProcessMonitorService(_logger);
        _fps = new FpsMonitorService();
        _history = new HistoryService(_logger, _settings);
        _tray = new TrayIconService();

        _mainVm = new MainViewModel(_hardware, _processes, _fps, _history, _settings, _logger, _tray, RequestElevation);

        _mainWindow = new MainWindow(_mainVm, _settings);
        _tray.RestoreRequested += RestoreMainWindow;
        _tray.PauseToggleRequested += () => Dispatcher.Invoke(() => _mainVm.TogglePauseCommand.Execute(null));
        _tray.ExitRequested += ExitApplication;

        _mainWindow.Closing += (_, args) =>
        {
            if (!_isExiting && _settings.Current.CloseToTray)
            {
                args.Cancel = true;
                _mainVm.IsWindowVisible = false;
                _mainWindow.Hide();
            }
        };

        _mainWindow.StateChanged += (_, _) =>
        {
            if (_mainWindow.WindowState == WindowState.Minimized && _settings.Current.MinimizeToTray)
            {
                _mainVm.IsWindowVisible = false;
                _mainWindow.Hide();
            }
        };

        string? initialPage = ParseArgValue(e.Args, "--page");
        _mainVm.Start(initialPage);

        bool startMinimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        if (!startMinimized)
        {
            _mainVm.IsWindowVisible = true;
            _mainWindow.Show();
        }
        else
        {
            _mainVm.IsWindowVisible = false;
        }
    }

    private static string? ParseArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private void RequestElevation(string? currentPage)
    {
        if (_logger is null) return;

        bool isMinimized = _mainWindow is { IsVisible: false };
        var result = PrivilegeService.TryRestartAsAdministrator(currentPage, isMinimized, _logger);

        switch (result)
        {
            case ElevationAttemptResult.LaunchedElevatedProcess:
                ExitApplication();
                break;
            case ElevationAttemptResult.AlreadyElevated:
                MessageBox.Show("The application is already running with Administrator privileges.",
                    "Administrator Privileges", MessageBoxButton.OK, MessageBoxImage.Information);
                break;
            case ElevationAttemptResult.CancelledByUser:
                // User cancelled UAC; continue running normally as standard user.
                break;
            case ElevationAttemptResult.Failed:
                MessageBox.Show("Unable to restart with Administrator privileges. Please try right-clicking the executable and choosing 'Run as administrator'.",
                    "Elevation Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                break;
        }
    }

    private void RestoreMainWindow()
    {
        Dispatcher.Invoke(() =>
        {
            if (_mainWindow is null) return;
            if (_mainVm is not null) _mainVm.IsWindowVisible = true;
            _mainWindow.Show();
            if (_mainWindow.WindowState == WindowState.Minimized)
                _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        });
    }

    public void ExitApplication()
    {
        _isExiting = true;
        _mainVm?.Dispose();
        _history?.Dispose();
        _fps?.Dispose();
        _processes?.Dispose();
        _hardware?.Dispose();
        _tray?.Dispose();
        _logger?.Info("App", "Application exited cleanly.");

        if (_ownsMutex && _instanceMutex is not null)
        {
            try { _instanceMutex.ReleaseMutex(); } catch { /* ignore */ }
            _ownsMutex = false;
        }
        _instanceMutex?.Dispose();
        _instanceMutex = null;

        Shutdown();
    }
}
