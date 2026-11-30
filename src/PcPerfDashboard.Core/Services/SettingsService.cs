using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class SettingsService : ISettingsService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunKeyName = "PcPerfDashboard";

    private readonly string _settingsPath;
    private readonly IDiagnosticLogger _logger;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public AppSettings Current { get; private set; } = new();
    public event EventHandler<AppSettings>? SettingsChanged;

    public SettingsService(IDiagnosticLogger logger, string? baseDirectory = null)
    {
        _logger = logger;
        string appDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcPerfDashboard");
        Directory.CreateDirectory(appDir);
        _settingsPath = Path.Combine(appDir, "settings.json");
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    Sanitize(loaded);
                    Current = loaded;
                }
            }
            Current.StartWithWindows = IsStartWithWindowsEnabled();
        }
        catch (Exception ex)
        {
            _logger.Error("Settings", "Failed to load settings, using defaults.", ex);
            Current = new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Sanitize(settings);
        Current = settings.Clone();

        try
        {
            string json = JsonSerializer.Serialize(Current, _jsonOptions);
            File.WriteAllText(_settingsPath, json);
            ApplyStartWithWindows(Current.StartWithWindows);
            SettingsChanged?.Invoke(this, Current);
        }
        catch (Exception ex)
        {
            _logger.Error("Settings", "Failed to save settings.", ex);
        }
    }

    public void ResetToDefaults()
    {
        var defaults = new AppSettings();
        Save(defaults);
        _logger.Info("Settings", "Settings reset to defaults.");
    }

    public void ExportBackup(string filePath)
    {
        string json = JsonSerializer.Serialize(Current, _jsonOptions);
        File.WriteAllText(filePath, json);
        _logger.Info("Settings", "Configuration backup exported.");
    }

    public bool ImportBackup(string filePath)
    {
        try
        {
            string json = File.ReadAllText(filePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json);
            if (loaded is null) return false;
            Save(loaded);
            _logger.Info("Settings", "Configuration backup imported.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error("Settings", "Failed to import configuration backup.", ex);
            return false;
        }
    }

    public bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return key?.GetValue(AppRunKeyName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    private void ApplyStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return;

            if (enable)
            {
                string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath))
                {
                    key.SetValue(AppRunKeyName, $"\"{exePath}\" --minimized");
                }
            }
            else
            {
                key.DeleteValue(AppRunKeyName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Settings", $"Could not update startup registry entry: {ex.Message}");
        }
    }

    private static void Sanitize(AppSettings s)
    {
        s.RefreshIntervalMs = Math.Clamp(s.RefreshIntervalMs, 500, 10000);
        s.HistoryDurationMinutes = s.HistoryDurationMinutes is 5 or 15 or 30 or 60 or 360 or 1440 ? s.HistoryDurationMinutes : 15;
        s.GraphPointCount = Math.Clamp(s.GraphPointCount, 30, 300);
        s.CpuTempAlertCelsius = Math.Clamp(s.CpuTempAlertCelsius, 50, 110);
        s.GpuTempAlertCelsius = Math.Clamp(s.GpuTempAlertCelsius, 50, 110);
        s.MemoryUsageAlertPercent = Math.Clamp(s.MemoryUsageAlertPercent, 50, 99);
        s.LowDiskFreeAlertPercent = Math.Clamp(s.LowDiskFreeAlertPercent, 2, 50);
        s.OverlayOpacity = Math.Clamp(s.OverlayOpacity, 0.35, 1.0);
        s.HistoryFlushIntervalSeconds = Math.Clamp(s.HistoryFlushIntervalSeconds, 10, 300);
        s.CustomGamePaths ??= [];
    }
}
