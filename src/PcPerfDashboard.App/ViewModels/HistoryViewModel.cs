using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;

namespace PcPerfDashboard.App.ViewModels;

public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly IHistoryService _history;
    private readonly ISettingsService _settings;

    [ObservableProperty] private int _selectedDurationMinutes = 15;
    [ObservableProperty] private string _sampleCountText = "0 samples";
    [ObservableProperty] private IReadOnlyList<double> _cpuSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _gpuSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _ramSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _diskReadSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _diskWriteSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _netDownSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _netUpSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _cpuTempSeries = [];
    [ObservableProperty] private IReadOnlyList<double> _gpuTempSeries = [];

    public int[] DurationOptions { get; } = [5, 15, 30, 60, 360, 1440];

    public HistoryViewModel(IHistoryService history, ISettingsService settings)
    {
        _history = history;
        _settings = settings;
        _selectedDurationMinutes = settings.Current.HistoryDurationMinutes;
    }

    partial void OnSelectedDurationMinutesChanged(int value) => RefreshCharts();

    public void RefreshCharts()
    {
        var samples = _history.GetSamples(TimeSpan.FromMinutes(SelectedDurationMinutes));
        string label = SelectedDurationMinutes >= 60 ? $"{SelectedDurationMinutes / 60} hr" : $"{SelectedDurationMinutes} min";
        SampleCountText = $"{samples.Count} samples ({label} window • scroll chart to zoom, hover for values)";

        var tempUnit = _settings.Current.TempUnit;
        CpuSeries = Downsample(samples, s => s.CpuPercent);
        GpuSeries = Downsample(samples, s => s.GpuPercent ?? 0);
        RamSeries = Downsample(samples, s => s.MemoryPercent);
        DiskReadSeries = Downsample(samples, s => s.DiskReadBytesPerSec / (1024.0 * 1024.0));
        DiskWriteSeries = Downsample(samples, s => s.DiskWriteBytesPerSec / (1024.0 * 1024.0));
        NetDownSeries = Downsample(samples, s => s.NetDownloadBytesPerSec / 1024.0);
        NetUpSeries = Downsample(samples, s => s.NetUploadBytesPerSec / 1024.0);
        CpuTempSeries = Downsample(samples, s => s.CpuTempCelsius.HasValue ? FormatHelpers.ConvertTemperature(s.CpuTempCelsius.Value, tempUnit) : 0);
        GpuTempSeries = Downsample(samples, s => s.GpuTempCelsius.HasValue ? FormatHelpers.ConvertTemperature(s.GpuTempCelsius.Value, tempUnit) : 0);
    }

    private static double[] Downsample(IReadOnlyList<HistorySample> samples, Func<HistorySample, double> selector, int maxPoints = 240)
    {
        if (samples.Count <= maxPoints)
            return samples.Select(selector).ToArray();

        var result = new double[maxPoints];
        double step = (double)samples.Count / maxPoints;
        for (int i = 0; i < maxPoints; i++)
        {
            int idx = Math.Clamp((int)(i * step), 0, samples.Count - 1);
            result[i] = selector(samples[idx]);
        }
        return result;
    }

    [RelayCommand]
    private void ClearHistory()
    {
        var confirm = MessageBox.Show(
            "Clear all recorded performance history from memory? Exported files will not be deleted.",
            "Clear Performance History",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _history.Clear();
        RefreshCharts();
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"pc_performance_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dlg.ShowDialog() == true)
        {
            await _history.ExportCsvAsync(dlg.FileName, TimeSpan.FromMinutes(SelectedDurationMinutes));
            MessageBox.Show($"Exported performance history to:\n{dlg.FileName}", "Export Complete",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    [RelayCommand]
    private async Task ExportJsonAsync()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "JSON Files (*.json)|*.json",
            FileName = $"pc_performance_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };

        if (dlg.ShowDialog() == true)
        {
            await _history.ExportJsonAsync(dlg.FileName, TimeSpan.FromMinutes(SelectedDurationMinutes));
            MessageBox.Show($"Exported performance history to:\n{dlg.FileName}", "Export Complete",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
