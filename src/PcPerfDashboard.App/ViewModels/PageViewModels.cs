using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;

namespace PcPerfDashboard.App.ViewModels;

public sealed record HealthCheckItem(string Name, string StatusText, string DetailText, TemperatureLevel Level);
public sealed record ProcessMemoryItem(int Pid, string Name, string MemoryText, double PercentOfTotal);

public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly Action<NavPage> _navigate;
    private readonly IFpsMonitorService _fpsService;
    private readonly RingBuffer<double> _cpuRing = new(60);
    private readonly RingBuffer<double> _gpuRing = new(60);
    private readonly RingBuffer<double> _ramRing = new(60);

    // CPU card
    [ObservableProperty] private double _cpuPercent;
    [ObservableProperty] private string _cpuPercentText = "0%";
    [ObservableProperty] private string _cpuSubtitle = "Detecting CPU...";
    [ObservableProperty] private string _cpuTempText = "N/A";
    [ObservableProperty] private string _cpuClockText = "N/A";
    [ObservableProperty] private string _cpuPowerText = "N/A";
    [ObservableProperty] private IReadOnlyList<double> _cpuHistory = [];

    // GPU card
    [ObservableProperty] private double _gpuPercent;
    [ObservableProperty] private string _gpuPercentText = "N/A";
    [ObservableProperty] private string _gpuSubtitle = "Detecting GPU...";
    [ObservableProperty] private string _gpuTempText = "N/A";
    [ObservableProperty] private string _gpuClockText = "N/A";
    [ObservableProperty] private string _gpuPowerText = "N/A";
    [ObservableProperty] private string _gpuVramText = "N/A";
    [ObservableProperty] private IReadOnlyList<double> _gpuHistory = [];

    // RAM card
    [ObservableProperty] private double _ramPercent;
    [ObservableProperty] private string _ramPercentText = "0%";
    [ObservableProperty] private string _ramUsedText = "0 GB / 0 GB";
    [ObservableProperty] private string _ramAvailableText = "0 GB available";
    [ObservableProperty] private string _ramSpeedText = "";
    [ObservableProperty] private IReadOnlyList<double> _ramHistory = [];

    // Storage card
    [ObservableProperty] private string _storageSummaryText = "No drives";
    [ObservableProperty] private string _storageSpeedText = "R: 0 B/s  W: 0 B/s";
    [ObservableProperty] private double _primaryDrivePercent;

    // Network card
    [ObservableProperty] private string _networkAdapterText = "No active adapter";
    [ObservableProperty] private string _networkDownText = "0 B/s";
    [ObservableProperty] private string _networkUpText = "0 B/s";

    // FPS card
    [ObservableProperty] private string _fpsCurrentText = "--";
    [ObservableProperty] private string _fpsStatusText = "Inactive";
    [ObservableProperty] private string _fpsStatsText = "Avg: --  Min: --  Max: --";
    [ObservableProperty] private bool _isFpsRecording;
    [ObservableProperty] private IReadOnlyList<double> _frameTimeHistory = [];

    public ObservableCollection<TemperatureEntryViewModel> Temperatures { get; } = [];
    public ObservableCollection<FanEntryViewModel> Fans { get; } = [];
    public ObservableCollection<HealthCheckItem> HealthItems { get; } = [];
    [ObservableProperty] private string _fansEmptyMessage = "No fan sensors detected (may require Administrator privileges).";

    public OverviewViewModel(Action<NavPage> navigate, IFpsMonitorService fpsService)
    {
        _navigate = navigate;
        _fpsService = fpsService;
    }

    [RelayCommand] private void OpenCpu() => _navigate(NavPage.Cpu);
    [RelayCommand] private void OpenGpu() => _navigate(NavPage.Gpu);
    [RelayCommand] private void OpenMemory() => _navigate(NavPage.Memory);
    [RelayCommand] private void OpenStorage() => _navigate(NavPage.Storage);
    [RelayCommand] private void OpenNetwork() => _navigate(NavPage.Network);

    [RelayCommand]
    private void ToggleFpsRecording()
    {
        if (IsFpsRecording) _fpsService.StopRecording();
        else _fpsService.StartRecording();
        IsFpsRecording = !IsFpsRecording;
    }

    public void Update(SystemSnapshot s, AppSettings cfg)
    {
        if (s.Cpu is not null)
        {
            CpuPercent = s.Cpu.TotalLoadPercent;
            CpuPercentText = $"{s.Cpu.TotalLoadPercent:F1}%";
            CpuSubtitle = s.Cpu.ModelName;
            CpuTempText = s.Cpu.Temperature.IsAvailable
                ? FormatHelpers.FormatTemperature(s.Cpu.Temperature.Value, cfg.TempUnit)
                : "Temp N/A";
            CpuClockText = s.Cpu.CurrentClockMhz.HasValue ? $"{s.Cpu.CurrentClockMhz.Value / 1000.0:F2} GHz" : "Clock N/A";
            CpuPowerText = s.Cpu.PackagePowerWatts.IsAvailable ? $"{s.Cpu.PackagePowerWatts.Value:F1} W" : "Power N/A";
            _cpuRing.Add(s.Cpu.TotalLoadPercent);
            CpuHistory = _cpuRing.ToArray();
        }

        // Gpus are sorted with dedicated GPUs first
        var gpu = s.Gpus.FirstOrDefault();
        if (gpu is not null)
        {
            GpuPercent = gpu.UtilizationPercent.Value ?? 0;
            GpuPercentText = gpu.UtilizationPercent.IsAvailable ? $"{gpu.UtilizationPercent.Value:F0}%" : "N/A";
            GpuSubtitle = gpu.Name;
            GpuTempText = gpu.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(gpu.Temperature.Value, cfg.TempUnit) : "Temp N/A";
            GpuClockText = gpu.CoreClockMhz.IsAvailable ? $"{gpu.CoreClockMhz.Value:F0} MHz" : "Clock N/A";
            GpuPowerText = gpu.PowerWatts.IsAvailable ? $"{gpu.PowerWatts.Value:F1} W" : "Power N/A";
            GpuVramText = gpu.VramUsedMb.IsAvailable && gpu.VramTotalMb.IsAvailable
                ? $"{gpu.VramUsedMb.Value / 1024.0:F1} / {gpu.VramTotalMb.Value / 1024.0:F1} GB"
                : (gpu.VramTotalMb.IsAvailable ? $"{gpu.VramTotalMb.Value / 1024.0:F1} GB VRAM" : "VRAM N/A");
            _gpuRing.Add(GpuPercent);
            GpuHistory = _gpuRing.ToArray();
        }

        if (s.Memory is not null)
        {
            RamPercent = s.Memory.UsagePercent;
            RamPercentText = $"{s.Memory.UsagePercent:F1}%";
            RamUsedText = $"{FormatHelpers.FormatBytes(s.Memory.UsedBytes)} / {FormatHelpers.FormatBytes(s.Memory.TotalBytes)}";
            RamAvailableText = $"{FormatHelpers.FormatBytes(s.Memory.AvailableBytes)} available";
            RamSpeedText = s.Memory.ConfiguredSpeedMhz.HasValue
                ? $"{s.Memory.MemoryType} • {s.Memory.ConfiguredSpeedMhz} MHz"
                : s.Memory.MemoryType;
            _ramRing.Add(s.Memory.UsagePercent);
            RamHistory = _ramRing.ToArray();
        }

        if (s.Drives.Count > 0)
        {
            var first = s.Drives[0];
            PrimaryDrivePercent = first.UsagePercent;
            StorageSummaryText = $"{s.Drives.Count} drive(s) • {first.DriveLetter} {first.UsagePercent:F0}% full";
            double r = s.Drives.Sum(d => d.ReadBytesPerSec);
            double w = s.Drives.Sum(d => d.WriteBytesPerSec);
            StorageSpeedText = $"R: {FormatHelpers.FormatBytesPerSec(r)}   W: {FormatHelpers.FormatBytesPerSec(w)}";
        }

        var activeNet = s.Networks.FirstOrDefault(n => n.IsUp);
        if (activeNet is not null)
        {
            NetworkAdapterText = $"{activeNet.Name} ({activeNet.InterfaceType})";
            double totalDown = s.Networks.Where(n => n.IsUp).Sum(n => n.DownloadBytesPerSec);
            double totalUp = s.Networks.Where(n => n.IsUp).Sum(n => n.UploadBytesPerSec);
            NetworkDownText = FormatHelpers.FormatBytesPerSec(totalDown, cfg.NetSpeedUnit);
            NetworkUpText = FormatHelpers.FormatBytesPerSec(totalUp, cfg.NetSpeedUnit);
        }
        else
        {
            NetworkAdapterText = "No active network adapter";
            NetworkDownText = "0 B/s";
            NetworkUpText = "0 B/s";
        }

        if (s.Fps is not null)
        {
            IsFpsRecording = s.Fps.IsRecording;
            FpsCurrentText = s.Fps.IsActive && s.Fps.CurrentFps.HasValue ? $"{s.Fps.CurrentFps.Value:F0} FPS" : "--";
            FpsStatusText = s.Fps.StatusMessage;
            FpsStatsText = s.Fps.AverageFps.HasValue
                ? $"Avg: {s.Fps.AverageFps:F0}  Min: {s.Fps.MinFps:F0}  Max: {s.Fps.MaxFps:F0}  ({s.Fps.FrameTimeMs:F1} ms)"
                : "Press Start Record when a 3D app is active via RTSS";
            FrameTimeHistory = s.Fps.RecentFrameTimesMs;
        }

        Temperatures.Clear();
        foreach (var t in s.Temperatures)
        {
            Temperatures.Add(new TemperatureEntryViewModel(
                t.Label,
                t.Category,
                t.Source,
                t.Reading.IsAvailable
                    ? FormatHelpers.FormatTemperature(t.Reading.Value, cfg.TempUnit)
                    : $"N/A ({t.Reading.UnavailableReason})",
                t.Level));
        }

        Fans.Clear();
        foreach (var f in s.Fans)
        {
            Fans.Add(new FanEntryViewModel(
                f.Name,
                f.Source,
                f.Rpm.IsAvailable ? $"{f.Rpm.Value:F0} RPM" : "N/A",
                f.ControlPercent.IsAvailable ? $"{f.ControlPercent.Value:F0}%" : ""));
        }

        UpdateSystemHealth(s, cfg);
    }

    private void UpdateSystemHealth(SystemSnapshot s, AppSettings cfg)
    {
        HealthItems.Clear();

        // 1. Thermal Health
        var validTemps = s.Temperatures.Where(t => t.Reading.IsAvailable && t.Reading.Value.HasValue).ToList();
        if (validTemps.Count == 0)
        {
            HealthItems.Add(new HealthCheckItem("Thermals", "Limited", "No hardware temperature sensors accessible", TemperatureLevel.Unavailable));
        }
        else
        {
            var hottest = validTemps.OrderByDescending(t => t.Reading.Value!.Value).First();
            string status = hottest.Level switch
            {
                TemperatureLevel.Normal => "Healthy",
                TemperatureLevel.Warm => "Warm",
                TemperatureLevel.High => "High",
                TemperatureLevel.Critical => "Critical",
                _ => "Unknown"
            };
            HealthItems.Add(new HealthCheckItem(
                "Thermals",
                status,
                $"Peak: {hottest.Label} ({FormatHelpers.FormatTemperature(hottest.Reading.Value, cfg.TempUnit)})",
                hottest.Level));
        }

        // 2. Memory Pressure
        if (s.Memory is not null)
        {
            var memLvl = s.Memory.UsagePercent >= 90 ? TemperatureLevel.Critical
                : s.Memory.UsagePercent >= 75 ? TemperatureLevel.Warm
                : TemperatureLevel.Normal;
            string memStatus = memLvl == TemperatureLevel.Normal ? "Healthy" : (memLvl == TemperatureLevel.Warm ? "Moderate" : "High Pressure");
            HealthItems.Add(new HealthCheckItem(
                "Memory",
                memStatus,
                $"{s.Memory.UsagePercent:F0}% used ({FormatHelpers.FormatBytes(s.Memory.AvailableBytes)} free)",
                memLvl));
        }

        // 3. Storage Capacity
        if (s.Drives.Count > 0)
        {
            var fullest = s.Drives.OrderByDescending(d => d.UsagePercent).First();
            var diskLvl = fullest.UsagePercent >= 95 ? TemperatureLevel.Critical
                : fullest.UsagePercent >= 85 ? TemperatureLevel.Warm
                : TemperatureLevel.Normal;
            string diskStatus = diskLvl == TemperatureLevel.Normal ? "Healthy" : "Low Space";
            HealthItems.Add(new HealthCheckItem(
                "Storage",
                diskStatus,
                $"Highest: {fullest.DriveLetter} at {fullest.UsagePercent:F0}% ({FormatHelpers.FormatBytes(fullest.FreeBytes)} free)",
                diskLvl));
        }

        // 4. Sensor Privilege Coverage
        HealthItems.Add(new HealthCheckItem(
            "Sensor Access",
            s.IsElevated ? "Full (Admin)" : "Standard User",
            s.IsElevated ? "Kernel MSR/Ring0 & SMART sensors enabled" : "Run as Administrator for CPU MSR temp/power & SuperIO fans",
            s.IsElevated ? TemperatureLevel.Normal : TemperatureLevel.Warm));
    }
}

public sealed record TemperatureEntryViewModel(string Label, string Category, string Source, string ValueText, TemperatureLevel Level);
public sealed record FanEntryViewModel(string Name, string Source, string RpmText, string PercentText);

public sealed partial class CpuViewModel : ObservableObject
{
    private readonly RingBuffer<double> _loadRing = new(90);
    private readonly RingBuffer<double> _tempRing = new(90);
    private readonly RingBuffer<double> _clockRing = new(90);

    [ObservableProperty] private string _modelName = "Detecting...";
    [ObservableProperty] private string _topologyText = "";
    [ObservableProperty] private string _totalLoadText = "0%";
    [ObservableProperty] private string _tempText = "Unavailable";
    [ObservableProperty] private string _tempSourceText = "";
    [ObservableProperty] private string _clockText = "Unavailable";
    [ObservableProperty] private string _baseMaxClockText = "N/A";
    [ObservableProperty] private string _powerText = "Unavailable";
    [ObservableProperty] private IReadOnlyList<double> _loadHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _tempHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _clockHistory = [];
    public ObservableCollection<CpuCoreMetrics> PhysicalCores { get; } = [];
    public ObservableCollection<CpuCoreMetrics> Cores { get; } = [];

    public void Update(CpuMetrics? cpu, AppSettings cfg, bool syncCollections = true)
    {
        if (cpu is null) return;
        _loadRing.Add(cpu.TotalLoadPercent);
        if (cpu.Temperature.IsAvailable && cpu.Temperature.Value.HasValue)
            _tempRing.Add(FormatHelpers.ConvertTemperature(cpu.Temperature.Value.Value, cfg.TempUnit));
        if (cpu.CurrentClockMhz is > 0)
            _clockRing.Add(cpu.CurrentClockMhz.Value);

        if (!syncCollections) return;

        ModelName = cpu.ModelName;
        TopologyText = $"{cpu.PhysicalCores} Physical Cores / {cpu.LogicalProcessors} Logical Processors • Source: {cpu.LoadSource}";
        TotalLoadText = $"{cpu.TotalLoadPercent:F1}%";
        TempText = cpu.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(cpu.Temperature.Value, cfg.TempUnit) : "Unavailable";
        TempSourceText = cpu.Temperature.IsAvailable ? cpu.Temperature.Source : (cpu.Temperature.UnavailableReason ?? "Unavailable");
        ClockText = cpu.CurrentClockMhz is > 0 ? $"{cpu.CurrentClockMhz.Value:F0} MHz" : "Unavailable";
        BaseMaxClockText = cpu.BaseClockMhz is > 0
            ? $"Base: {cpu.BaseClockMhz:F0} MHz  •  Max: {cpu.MaxClockMhz:F0} MHz"
            : "Base/Max N/A";
        PowerText = cpu.PackagePowerWatts.IsAvailable
            ? $"{cpu.PackagePowerWatts.Value:F1} W"
            : $"Unavailable ({cpu.PackagePowerWatts.UnavailableReason})";

        LoadHistory = _loadRing.ToArray();
        TempHistory = _tempRing.ToArray();
        ClockHistory = _clockRing.ToArray();

        PhysicalCores.Clear();
        foreach (var pc in cpu.PhysicalCoreLoads) PhysicalCores.Add(pc);

        Cores.Clear();
        foreach (var c in cpu.Cores) Cores.Add(c);
    }
}

public sealed partial class GpuViewModel : ObservableObject
{
    private readonly Dictionary<int, (RingBuffer<double> Util, RingBuffer<double> Temp, RingBuffer<double> Power)> _gpuRings = new();
    private IReadOnlyList<GpuMetrics> _latestGpus = [];
    private AppSettings? _latestCfg;

    [ObservableProperty] private int _selectedIndex;
    [ObservableProperty] private string _gpuName = "No GPU detected";
    [ObservableProperty] private string _vendorText = "";
    [ObservableProperty] private string _utilizationText = "N/A";
    [ObservableProperty] private string _temperatureText = "N/A";
    [ObservableProperty] private string _hotspotTempText = "N/A";
    [ObservableProperty] private string _vramText = "N/A";
    [ObservableProperty] private double _vramPercent;
    [ObservableProperty] private string _coreClockText = "N/A";
    [ObservableProperty] private string _memClockText = "N/A";
    [ObservableProperty] private string _powerText = "N/A";
    [ObservableProperty] private string _fanText = "N/A";
    [ObservableProperty] private IReadOnlyList<double> _utilHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _tempHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _powerHistory = [];
    public ObservableCollection<string> GpuNames { get; } = [];

    partial void OnSelectedIndexChanged(int value)
    {
        if (_latestGpus.Count > 0 && _latestCfg is not null)
        {
            ApplySelectedGpu(_latestGpus, _latestCfg);
        }
    }

    public void Update(IReadOnlyList<GpuMetrics> gpus, AppSettings cfg)
    {
        _latestGpus = gpus;
        _latestCfg = cfg;

        if (GpuNames.Count != gpus.Count)
        {
            GpuNames.Clear();
            foreach (var g in gpus)
            {
                string kind = g.IsDedicated ? "Dedicated" : "Integrated";
                GpuNames.Add($"GPU {g.Index} ({kind}): {g.Name}");
            }
            if (SelectedIndex >= gpus.Count) SelectedIndex = 0;
        }

        if (gpus.Count == 0) return;

        foreach (var g in gpus)
        {
            if (!_gpuRings.TryGetValue(g.Index, out var rings))
            {
                rings = (new RingBuffer<double>(90), new RingBuffer<double>(90), new RingBuffer<double>(90));
                _gpuRings[g.Index] = rings;
            }
            if (g.UtilizationPercent.IsAvailable) rings.Util.Add(g.UtilizationPercent.Value ?? 0);
            if (g.Temperature.IsAvailable && g.Temperature.Value.HasValue)
                rings.Temp.Add(FormatHelpers.ConvertTemperature(g.Temperature.Value.Value, cfg.TempUnit));
            if (g.PowerWatts.IsAvailable && g.PowerWatts.Value.HasValue)
                rings.Power.Add(g.PowerWatts.Value.Value);
        }

        ApplySelectedGpu(gpus, cfg);
    }

    private void ApplySelectedGpu(IReadOnlyList<GpuMetrics> gpus, AppSettings cfg)
    {
        int sel = Math.Clamp(SelectedIndex, 0, gpus.Count - 1);
        var gpu = gpus[sel];

        GpuName = gpu.Name;
        string gpuKind = gpu.IsDedicated ? "Dedicated GPU" : "Integrated GPU";
        VendorText = $"{gpu.Vendor} • {gpuKind} • {gpus.Count} GPU(s) detected";
        UtilizationText = gpu.UtilizationPercent.IsAvailable ? $"{gpu.UtilizationPercent.Value:F1}%" : $"Unavailable ({gpu.UtilizationPercent.UnavailableReason})";
        TemperatureText = gpu.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(gpu.Temperature.Value, cfg.TempUnit) : "Unavailable";
        HotspotTempText = gpu.HotspotTemperature.IsAvailable
            ? $"Hotspot: {FormatHelpers.FormatTemperature(gpu.HotspotTemperature.Value, cfg.TempUnit)}"
            : "Hotspot: Unavailable";

        if (gpu.VramUsedMb.IsAvailable && gpu.VramTotalMb.IsAvailable && gpu.VramTotalMb.Value > 0)
        {
            VramText = $"{gpu.VramUsedMb.Value:F0} MB / {gpu.VramTotalMb.Value:F0} MB";
            VramPercent = (gpu.VramUsedMb.Value!.Value / gpu.VramTotalMb.Value!.Value) * 100.0;
        }
        else if (gpu.VramTotalMb.IsAvailable)
        {
            VramText = $"Used N/A / {gpu.VramTotalMb.Value:F0} MB Total";
            VramPercent = 0;
        }
        else
        {
            VramText = "Unavailable";
            VramPercent = 0;
        }

        CoreClockText = gpu.CoreClockMhz.IsAvailable ? $"{gpu.CoreClockMhz.Value:F0} MHz" : "Unavailable";
        MemClockText = gpu.MemoryClockMhz.IsAvailable ? $"Mem: {gpu.MemoryClockMhz.Value:F0} MHz" : "Mem: Unavailable";
        PowerText = gpu.PowerWatts.IsAvailable ? $"{gpu.PowerWatts.Value:F1} W" : "Unavailable";
        FanText = gpu.FanRpm.IsAvailable
            ? $"{gpu.FanRpm.Value:F0} RPM" + (gpu.FanPercent.IsAvailable ? $" ({gpu.FanPercent.Value:F0}%)" : "")
            : (gpu.FanPercent.IsAvailable ? $"{gpu.FanPercent.Value:F0}%" : "Fan N/A");

        if (_gpuRings.TryGetValue(sel, out var selectedRings))
        {
            UtilHistory = selectedRings.Util.ToArray();
            TempHistory = selectedRings.Temp.ToArray();
            PowerHistory = selectedRings.Power.ToArray();
        }
    }
}

public sealed partial class MemoryViewModel : ObservableObject
{
    private readonly RingBuffer<double> _history = new(90);

    [ObservableProperty] private string _usagePercentText = "0%";
    [ObservableProperty] private double _usagePercent;
    [ObservableProperty] private string _usedText = "0 GB";
    [ObservableProperty] private string _availableText = "0 GB";
    [ObservableProperty] private string _cachedText = "0 GB";
    [ObservableProperty] private string _committedText = "0 GB / 0 GB";
    [ObservableProperty] private string _totalText = "0 GB";
    [ObservableProperty] private string _pageFileText = "0 GB / 0 GB";
    [ObservableProperty] private string _hardwareInfoText = "";
    [ObservableProperty] private IReadOnlyList<double> _usageHistory = [];
    public ObservableCollection<MemoryModuleInfo> Modules { get; } = [];
    public ObservableCollection<ProcessMemoryItem> TopMemoryProcesses { get; } = [];

    public void Update(MemoryMetrics? m, AppSettings cfg)
    {
        if (m is null) return;
        UsagePercent = m.UsagePercent;
        UsagePercentText = $"{m.UsagePercent:F1}%";
        UsedText = FormatHelpers.FormatBytes(m.UsedBytes);
        AvailableText = FormatHelpers.FormatBytes(m.AvailableBytes);
        CachedText = FormatHelpers.FormatBytes(m.CachedBytes);
        CommittedText = $"{FormatHelpers.FormatBytes(m.CommittedBytes)} / {FormatHelpers.FormatBytes(m.CommitLimitBytes)}";
        TotalText = FormatHelpers.FormatBytes(m.TotalBytes);
        PageFileText = $"{FormatHelpers.FormatBytes(m.PageFileUsedBytes)} / {FormatHelpers.FormatBytes(m.PageFileTotalBytes)}";
        HardwareInfoText = $"{m.MemoryType}" + (m.ConfiguredSpeedMhz.HasValue ? $" @ {m.ConfiguredSpeedMhz} MHz" : "") + $" • Source: {m.Source}";

        _history.Add(m.UsagePercent);
        UsageHistory = _history.ToArray();

        if (Modules.Count != m.Modules.Count)
        {
            Modules.Clear();
            foreach (var mod in m.Modules) Modules.Add(mod);
        }
    }

    public void UpdateTopProcesses(IReadOnlyList<ProcessInfoModel> procs, long totalRamBytes)
    {
        TopMemoryProcesses.Clear();
        foreach (var p in procs.OrderByDescending(x => x.MemoryBytes).Take(12))
        {
            double pct = totalRamBytes > 0 ? (p.MemoryBytes * 100.0) / totalRamBytes : 0;
            TopMemoryProcesses.Add(new ProcessMemoryItem(p.Pid, p.Name, FormatHelpers.FormatBytes(p.MemoryBytes), pct));
        }
    }
}

public sealed partial class StorageViewModel : ObservableObject
{
    private readonly RingBuffer<double> _readRing = new(90);
    private readonly RingBuffer<double> _writeRing = new(90);

    [ObservableProperty] private string _totalReadText = "0 B/s";
    [ObservableProperty] private string _totalWriteText = "0 B/s";
    [ObservableProperty] private IReadOnlyList<double> _readHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _writeHistory = [];
    public ObservableCollection<DriveDisplayItem> Drives { get; } = [];

    public void Update(IReadOnlyList<DriveMetrics> drives, AppSettings cfg, bool syncCollections = true)
    {
        double r = drives.Sum(d => d.ReadBytesPerSec);
        double w = drives.Sum(d => d.WriteBytesPerSec);
        _readRing.Add(r / (1024.0 * 1024.0));
        _writeRing.Add(w / (1024.0 * 1024.0));

        if (!syncCollections) return;

        TotalReadText = FormatHelpers.FormatBytesPerSec(r);
        TotalWriteText = FormatHelpers.FormatBytesPerSec(w);
        ReadHistory = _readRing.ToArray();
        WriteHistory = _writeRing.ToArray();

        Drives.Clear();
        foreach (var d in drives)
        {
            Drives.Add(new DriveDisplayItem(
                d.Name,
                d.DriveLetter,
                d.ModelName,
                $"{d.MediaType} • {d.DriveType}",
                $"{FormatHelpers.FormatBytes(d.UsedBytes)} / {FormatHelpers.FormatBytes(d.TotalBytes)} ({d.UsagePercent:F1}%)",
                $"{FormatHelpers.FormatBytes(d.FreeBytes)} free",
                d.UsagePercent,
                $"R: {FormatHelpers.FormatBytesPerSec(d.ReadBytesPerSec)}  •  W: {FormatHelpers.FormatBytesPerSec(d.WriteBytesPerSec)}",
                d.ActivityPercent.IsAvailable ? $"{d.ActivityPercent.Value:F0}%" : "N/A",
                d.ResponseTimeMs.IsAvailable ? $"{d.ResponseTimeMs.Value:F1} ms" : "N/A",
                d.Temperature.IsAvailable ? FormatHelpers.FormatTemperature(d.Temperature.Value, cfg.TempUnit) : "N/A"));
        }
    }
}

public sealed record DriveDisplayItem(
    string Name, string DriveLetter, string ModelName, string TypeInfo, string CapacityText, string FreeText,
    double UsagePercent, string SpeedText, string ActivityText, string ResponseTimeText, string TempText);

public sealed partial class NetworkViewModel : ObservableObject
{
    private readonly RingBuffer<double> _downRing = new(90);
    private readonly RingBuffer<double> _upRing = new(90);
    private IReadOnlyList<NetworkAdapterMetrics> _latestNets = [];
    private AppSettings? _latestCfg;

    [ObservableProperty] private int _selectedAdapterIndex;
    [ObservableProperty] private string _downloadSpeedText = "0 B/s";
    [ObservableProperty] private string _uploadSpeedText = "0 B/s";
    [ObservableProperty] private IReadOnlyList<double> _downHistory = [];
    [ObservableProperty] private IReadOnlyList<double> _upHistory = [];
    public ObservableCollection<string> AdapterOptions { get; } = ["All Active Adapters"];
    public ObservableCollection<NetworkDisplayItem> Adapters { get; } = [];

    partial void OnSelectedAdapterIndexChanged(int value)
    {
        _downRing.Clear();
        _upRing.Clear();
        DownHistory = [];
        UpHistory = [];
        if (_latestNets.Count > 0 && _latestCfg is not null)
        {
            Update(_latestNets, _latestCfg, syncCollections: true);
        }
    }

    public void Update(IReadOnlyList<NetworkAdapterMetrics> nets, AppSettings cfg, bool syncCollections = true)
    {
        _latestNets = nets;
        _latestCfg = cfg;
        if (AdapterOptions.Count != nets.Count + 1)
        {
            AdapterOptions.Clear();
            AdapterOptions.Add("All Active Adapters");
            foreach (var n in nets) AdapterOptions.Add(n.Name);
            if (SelectedAdapterIndex >= AdapterOptions.Count) SelectedAdapterIndex = 0;
        }

        double down;
        double up;
        if (SelectedAdapterIndex > 0 && SelectedAdapterIndex - 1 < nets.Count)
        {
            var sel = nets[SelectedAdapterIndex - 1];
            down = sel.DownloadBytesPerSec;
            up = sel.UploadBytesPerSec;
        }
        else
        {
            down = nets.Where(n => n.IsUp).Sum(n => n.DownloadBytesPerSec);
            up = nets.Where(n => n.IsUp).Sum(n => n.UploadBytesPerSec);
        }

        _downRing.Add(down / 1024.0);
        _upRing.Add(up / 1024.0);

        if (!syncCollections) return;

        DownloadSpeedText = FormatHelpers.FormatBytesPerSec(down, cfg.NetSpeedUnit);
        UploadSpeedText = FormatHelpers.FormatBytesPerSec(up, cfg.NetSpeedUnit);
        DownHistory = _downRing.ToArray();
        UpHistory = _upRing.ToArray();

        Adapters.Clear();
        foreach (var n in nets)
        {
            Adapters.Add(new NetworkDisplayItem(
                n.Name,
                $"{n.Description} • {n.InterfaceType}",
                n.IsUp ? "Connected" : "Disconnected",
                n.LinkSpeedBps > 0 ? $"{n.LinkSpeedBps / 1_000_000.0:F0} Mbps" : "N/A",
                FormatHelpers.FormatBytesPerSec(n.DownloadBytesPerSec, cfg.NetSpeedUnit),
                FormatHelpers.FormatBytesPerSec(n.UploadBytesPerSec, cfg.NetSpeedUnit),
                $"Rx: {FormatHelpers.FormatBytes(n.TotalBytesReceived)}  Tx: {FormatHelpers.FormatBytes(n.TotalBytesSent)}"));
        }
    }
}

public sealed record NetworkDisplayItem(
    string Name, string Description, string Status, string LinkSpeed,
    string DownSpeed, string UpSpeed, string Totals);
