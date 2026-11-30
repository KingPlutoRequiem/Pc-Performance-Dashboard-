using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;

namespace PcPerfDashboard.App.ViewModels;

public sealed record ProcessRowViewModel(
    int Pid,
    string Name,
    string Status,
    double CpuPercent,
    string CpuText,
    long MemoryBytes,
    string MemoryText,
    double DiskBytesPerSec,
    string DiskText,
    int ThreadCount,
    string? ExecutablePath,
    string StartTimeText,
    bool IsSystemCritical,
    ImageSource? AppIcon);

public sealed partial class ProcessesViewModel : ObservableObject
{
    private readonly IProcessMonitorService _service;
    private readonly IDiagnosticLogger _logger;
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ProcessInfoModel> _latestRaw = [];

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _sortBy = "CPU";
    [ObservableProperty] private bool _sortDescending = true;
    [ObservableProperty] private bool _autoRefresh = true;
    [ObservableProperty] private int _totalProcessCount;
    [ObservableProperty] private ProcessRowViewModel? _selectedProcess;

    public event Action? BeforeProcessesUpdated;
    public event Action? AfterProcessesUpdated;

    public ObservableCollection<ProcessRowViewModel> Processes { get; } = [];
    public string[] SortOptions { get; } = ["CPU", "Memory", "Disk", "Name", "PID"];

    public ProcessesViewModel(IProcessMonitorService service, IDiagnosticLogger logger)
    {
        _service = service;
        _logger = logger;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilterAndSort();
    partial void OnSortByChanged(string value) => ApplyFilterAndSort();
    partial void OnSortDescendingChanged(bool value) => ApplyFilterAndSort();

    [RelayCommand]
    private void RefreshNow()
    {
        var list = _service.CollectProcesses();
        UpdateProcesses(list);
    }

    [RelayCommand]
    private void ToggleSortDirection() => SortDescending = !SortDescending;

    public void UpdateProcesses(IReadOnlyList<ProcessInfoModel> raw)
    {
        if (!AutoRefresh) return;
        _latestRaw = raw;
        TotalProcessCount = raw.Count;
        ApplyFilterAndSort();
    }

    private void ApplyFilterAndSort()
    {
        BeforeProcessesUpdated?.Invoke();
        try
        {
        IEnumerable<ProcessInfoModel> query = _latestRaw;

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            string term = SearchText.Trim();
            query = query.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Pid.ToString().Contains(term, StringComparison.Ordinal));
        }

        query = (SortBy, SortDescending) switch
        {
            ("CPU", true) => query.OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.MemoryBytes),
            ("CPU", false) => query.OrderBy(p => p.CpuPercent),
            ("Memory", true) => query.OrderByDescending(p => p.MemoryBytes),
            ("Memory", false) => query.OrderBy(p => p.MemoryBytes),
            ("Disk", true) => query.OrderByDescending(p => p.DiskBytesPerSec),
            ("Disk", false) => query.OrderBy(p => p.DiskBytesPerSec),
            ("Name", true) => query.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase),
            ("Name", false) => query.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            ("PID", true) => query.OrderByDescending(p => p.Pid),
            ("PID", false) => query.OrderBy(p => p.Pid),
            _ => query.OrderByDescending(p => p.CpuPercent)
        };

        int? selectedPid = SelectedProcess?.Pid;
        Processes.Clear();
        foreach (var p in query.Take(250))
        {
            var row = new ProcessRowViewModel(
                p.Pid,
                p.Name,
                p.Status,
                p.CpuPercent,
                $"{p.CpuPercent:F1}%",
                p.MemoryBytes,
                FormatHelpers.FormatBytes(p.MemoryBytes),
                p.DiskBytesPerSec,
                p.DiskBytesPerSec > 0 ? FormatHelpers.FormatBytesPerSec(p.DiskBytesPerSec) : "0 B/s",
                p.ThreadCount,
                p.ExecutablePath,
                p.StartTime?.ToString("yyyy-MM-dd HH:mm:ss") ?? "Protected / System",
                p.IsSystemCritical,
                GetCachedIcon(p.ExecutablePath));

            Processes.Add(row);
            if (selectedPid == row.Pid) SelectedProcess = row;
        }
        }
        finally
        {
            AfterProcessesUpdated?.Invoke();
        }
    }

    private ImageSource? GetCachedIcon(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;
        if (_iconCache.TryGetValue(exePath, out var cached)) return cached;

        ImageSource? img = null;
        try
        {
            if (File.Exists(exePath))
            {
                using Icon? icon = Icon.ExtractAssociatedIcon(exePath);
                if (icon is not null)
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(16, 16));
                    bmp.Freeze();
                    img = bmp;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Processes", $"Icon extraction failed for {Path.GetFileName(exePath)}: {ex.Message}");
        }

        if (_iconCache.Count > 300) _iconCache.Clear();
        _iconCache[exePath] = img;
        return img;
    }
}
