using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;
using SensorValue = PcPerfDashboard.Core.Models.SensorValue;

namespace PcPerfDashboard.Core.Services;

public sealed class HybridHardwareMonitorService : IHardwareMonitorService
{
    private readonly IDiagnosticLogger _logger;
    private Computer? _computer;
    private bool _initialized;
    private bool _isElevated;

    // Cached static hardware info (queried once on Initialize)
    private string _cpuModel = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "Unknown CPU";
    private int _physicalCores = Environment.ProcessorCount;
    private int _logicalProcessors = Environment.ProcessorCount;
    private double? _baseClockMhz;
    private readonly List<MemoryModuleInfo> _memoryModules = [];
    private string _memoryType = "Unknown";
    private int? _memorySpeedMhz;
    private readonly List<(string Name, string Vendor, long AdapterRamBytes)> _wmiGpus = [];
    private readonly Dictionary<string, (string Model, string MediaType)> _driveModels = new(StringComparer.OrdinalIgnoreCase);

    // Windows Performance Counters (no Admin required)
    private PerformanceCounter? _cpuTotalCounter;
    private PerformanceCounter? _cpuPerfCounter;
    private readonly List<(int Index, string Name, PerformanceCounter Counter)> _coreCounters = [];
    private readonly Dictionary<string, (PerformanceCounter Read, PerformanceCounter Write, PerformanceCounter Active, PerformanceCounter? SecPerTransfer)> _diskCounters = new(StringComparer.OrdinalIgnoreCase);

    // Network delta tracking
    private readonly Dictionary<string, (long Rx, long Tx, DateTime TimeUtc)> _netPrev = new();

    private bool _disposed;

    public HybridHardwareMonitorService(IDiagnosticLogger logger)
    {
        _logger = logger;
    }

    public void Initialize()
    {
        if (_initialized) return;

        _isElevated = CheckIsElevated();
        _logger.Info("Hardware", $"Initializing HybridHardwareMonitorService (Elevated: {_isElevated})");

        QueryStaticWmiInfo();
        InitializePerformanceCounters();
        InitializeLibreHardwareMonitor();

        _initialized = true;
    }

    public SystemSnapshot CollectSnapshot(AppSettings settings)
    {
        if (!_initialized) Initialize();

        UpdateLibreHardwareMonitor(settings);

        var temps = new List<TemperatureEntry>();
        var fans = new List<FanMetrics>();

        CpuMetrics? cpu = settings.EnableCpuMonitoring ? CollectCpu(temps) : null;
        IReadOnlyList<GpuMetrics> gpus = settings.EnableGpuMonitoring ? CollectGpus(temps, fans) : [];
        MemoryMetrics? memory = settings.EnableMemoryMonitoring ? CollectMemory() : null;
        IReadOnlyList<DriveMetrics> drives = settings.EnableStorageMonitoring ? CollectDrives(temps) : [];
        IReadOnlyList<NetworkAdapterMetrics> networks = settings.EnableNetworkMonitoring ? CollectNetworks() : [];

        if (settings.EnableFanMonitoring)
        {
            CollectMotherboardFans(fans, temps);
        }

        var uptime = TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64());

        return new SystemSnapshot(
            DateTime.UtcNow,
            uptime,
            Environment.MachineName,
            Environment.OSVersion.VersionString,
            _isElevated,
            cpu,
            gpus,
            memory,
            drives,
            networks,
            fans,
            temps,
            null);
    }

    private static bool CheckIsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private void QueryStaticWmiInfo()
    {
        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor");
            foreach (ManagementObject obj in cpuSearcher.Get())
            {
                _cpuModel = (obj["Name"]?.ToString() ?? _cpuModel).Trim();
                if (obj["NumberOfCores"] is uint cores && cores > 0) _physicalCores = (int)cores;
                if (obj["NumberOfLogicalProcessors"] is uint logical && logical > 0) _logicalProcessors = (int)logical;
                if (obj["MaxClockSpeed"] is uint maxMhz && maxMhz > 0) _baseClockMhz = maxMhz;
                break;
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"WMI Win32_Processor query failed: {ex.Message}");
        }

        try
        {
            using var memSearcher = new ManagementObjectSearcher("SELECT BankLabel, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, Manufacturer FROM Win32_PhysicalMemory");
            foreach (ManagementObject obj in memSearcher.Get())
            {
                string bank = obj["BankLabel"]?.ToString()?.Trim() ?? "DIMM";
                long cap = obj["Capacity"] is ulong c ? (long)c : 0;
                int? speed = obj["ConfiguredClockSpeed"] is uint cs && cs > 0
                    ? (int)cs
                    : (obj["Speed"] is uint s && s > 0 ? (int)s : null);
                string mfr = obj["Manufacturer"]?.ToString()?.Trim() ?? "Unknown";

                if (speed.HasValue && !_memorySpeedMhz.HasValue)
                    _memorySpeedMhz = speed;

                if (obj["SMBIOSMemoryType"] is uint memTypeCode && _memoryType == "Unknown")
                {
                    _memoryType = memTypeCode switch
                    {
                        24 => "DDR3",
                        26 => "DDR4",
                        34 => "DDR5",
                        _ => $"Type {memTypeCode}"
                    };
                }

                _memoryModules.Add(new MemoryModuleInfo(bank, cap, speed, mfr));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"WMI Win32_PhysicalMemory query failed: {ex.Message}");
        }

        try
        {
            using var gpuSearcher = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, AdapterRAM FROM Win32_VideoController");
            foreach (ManagementObject obj in gpuSearcher.Get())
            {
                string name = obj["Name"]?.ToString()?.Trim() ?? "Unknown GPU";
                string vendor = obj["AdapterCompatibility"]?.ToString()?.Trim() ?? DetectVendor(name);
                long vram = obj["AdapterRAM"] is uint ram ? ram : 0;
                _wmiGpus.Add((name, vendor, vram));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"WMI Win32_VideoController query failed: {ex.Message}");
        }

        QueryDriveModelsWmi();
    }

    private void QueryDriveModelsWmi()
    {
        var physicalMediaMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var msftSearcher = new ManagementObjectSearcher(@"ROOT\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus FROM MSFT_PhysicalDisk");
            foreach (ManagementObject pd in msftSearcher.Get())
            {
                string devId = pd["DeviceId"]?.ToString()?.Trim() ?? "";
                ushort mediaType = pd["MediaType"] is ushort mt ? mt : (ushort)0;
                ushort busType = pd["BusType"] is ushort bt ? bt : (ushort)0;

                string mediaLabel = mediaType switch
                {
                    4 => busType == 17 ? "NVMe SSD" : "SSD",
                    3 => "HDD",
                    5 => "SCM",
                    _ => busType == 17 ? "NVMe SSD" : (busType == 7 ? "USB Drive" : "Fixed Disk")
                };

                if (!string.IsNullOrEmpty(devId))
                {
                    physicalMediaMap[devId] = mediaLabel;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"MSFT_PhysicalDisk query unavailable: {ex.Message}");
        }

        try
        {
            using var diskSearcher = new ManagementObjectSearcher("SELECT Index, DeviceID, Model, InterfaceType, MediaType FROM Win32_DiskDrive");
            foreach (ManagementObject disk in diskSearcher.Get())
            {
                string diskIndex = disk["Index"]?.ToString()?.Trim() ?? "";
                string model = disk["Model"]?.ToString()?.Trim() ?? "Disk Drive";
                string iface = disk["InterfaceType"]?.ToString()?.Trim() ?? "";
                string media = disk["MediaType"]?.ToString()?.Trim() ?? "";

                string inferredType = physicalMediaMap.TryGetValue(diskIndex, out string? msftType)
                    ? msftType
                    : (model.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ? "NVMe SSD"
                        : (media.Contains("SSD", StringComparison.OrdinalIgnoreCase) || iface.Contains("NVMe", StringComparison.OrdinalIgnoreCase)) ? "SSD"
                        : media.Contains("Removable", StringComparison.OrdinalIgnoreCase) ? "Removable"
                        : "Fixed Disk");

                foreach (ManagementObject part in disk.GetRelated("Win32_DiskPartition"))
                {
                    foreach (ManagementObject logical in part.GetRelated("Win32_LogicalDisk"))
                    {
                        string? letter = logical["DeviceID"]?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(letter))
                        {
                            _driveModels[letter] = (model, inferredType);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"WMI drive-to-letter mapping failed: {ex.Message}");
        }
    }

    private void InitializePerformanceCounters()
    {
        try
        {
            if (PerformanceCounterCategory.Exists("Processor Information"))
            {
                var cat = new PerformanceCounterCategory("Processor Information");
                var instances = cat.GetInstanceNames();

                if (instances.Contains("_Total"))
                {
                    _cpuTotalCounter = TryCreateCounter("Processor Information", "% Processor Utility", "_Total")
                                    ?? TryCreateCounter("Processor Information", "% Processor Time", "_Total");
                    _cpuPerfCounter = TryCreateCounter("Processor Information", "% Processor Performance", "_Total");
                }

                var coreInstances = instances
                    .Where(i => i.Contains(',') && !i.EndsWith("_Total", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(i => i, StringComparer.Ordinal)
                    .ToList();

                int idx = 0;
                foreach (string inst in coreInstances)
                {
                    var c = TryCreateCounter("Processor Information", "% Processor Utility", inst)
                         ?? TryCreateCounter("Processor Information", "% Processor Time", inst);
                    if (c is not null)
                    {
                        _coreCounters.Add((idx, $"Thread {idx}", c));
                        idx++;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"Failed to initialize CPU performance counters: {ex.Message}");
        }

        try
        {
            if (PerformanceCounterCategory.Exists("LogicalDisk"))
            {
                var cat = new PerformanceCounterCategory("LogicalDisk");
                foreach (string inst in cat.GetInstanceNames())
                {
                    if (inst.Length == 2 && inst[1] == ':')
                    {
                        var r = TryCreateCounter("LogicalDisk", "Disk Read Bytes/sec", inst);
                        var w = TryCreateCounter("LogicalDisk", "Disk Write Bytes/sec", inst);
                        var a = TryCreateCounter("LogicalDisk", "% Disk Time", inst);
                        var lat = TryCreateCounter("LogicalDisk", "Avg. Disk sec/Transfer", inst);
                        if (r is not null && w is not null && a is not null)
                        {
                            _diskCounters[inst] = (r, w, a, lat);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Hardware", $"Failed to initialize LogicalDisk counters: {ex.Message}");
        }
    }

    private static PerformanceCounter? TryCreateCounter(string category, string counter, string instance)
    {
        try
        {
            var pc = new PerformanceCounter(category, counter, instance, readOnly: true);
            _ = pc.NextValue();
            return pc;
        }
        catch
        {
            return null;
        }
    }

    private void InitializeLibreHardwareMonitor()
    {
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = false,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
                IsStorageEnabled = true,
                IsNetworkEnabled = false
            };
            _computer.Open();
            _logger.Info("Hardware", $"LibreHardwareMonitor opened with {_computer.Hardware.Count} root hardware nodes.");
        }
        catch (Exception ex)
        {
            _logger.Error("Hardware", "Failed to initialize LibreHardwareMonitorLib.", ex);
            _computer = null;
        }
    }

    private void UpdateLibreHardwareMonitor(AppSettings settings)
    {
        if (_computer is null) return;

        foreach (var hw in _computer.Hardware)
        {
            bool shouldUpdate = hw.HardwareType switch
            {
                HardwareType.Cpu => settings.EnableCpuMonitoring,
                HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => settings.EnableGpuMonitoring,
                HardwareType.Storage => settings.EnableStorageMonitoring,
                HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.Cooler => settings.EnableFanMonitoring || settings.EnableCpuMonitoring,
                _ => false
            };

            if (!shouldUpdate) continue;

            try
            {
                hw.Update();
                foreach (var sub in hw.SubHardware)
                {
                    sub.Update();
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Hardware", $"Sensor update failed for {hw.Name}: {ex.Message}");
            }
        }
    }

    private CpuMetrics CollectCpu(List<TemperatureEntry> temps)
    {
        var lhmCpu = _computer?.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);

        double? pdhTotal = SafeNextValue(_cpuTotalCounter);
        if (pdhTotal.HasValue) pdhTotal = Math.Clamp(pdhTotal.Value, 0, 100);

        double? lhmTotal = lhmCpu?.Sensors
            .FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
            ?.Value;

        double totalLoad = pdhTotal ?? lhmTotal ?? 0;
        string loadSource = pdhTotal.HasValue ? "Windows PDH" : (lhmTotal.HasValue ? "LibreHardwareMonitor" : "Unavailable");

        // Validate CPU temperature (> 0°C and < 125°C — never report 0°C as valid)
        var tempSensor = lhmCpu?.Sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value is > 0f and < 125f)
            .OrderByDescending(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

        SensorValue cpuTemp = tempSensor?.Value is float tv && tv > 0
            ? SensorValue.Available(tv, "°C", "LibreHardwareMonitor")
            : SensorValue.Unavailable("°C", "LibreHardwareMonitor",
                _isElevated ? "Sensor not exposed by CPU" : "Requires Administrator privileges (MSR/Ring0)");

        temps.Add(new TemperatureEntry(
            "CPU Package",
            "CPU",
            cpuTemp.Source,
            cpuTemp,
            FormatHelpers.ClassifyTemperature(cpuTemp.Value)));

        // Individual core temperatures when exposed
        var coreTempSensors = lhmCpu?.Sensors
            .Where(s => s.SensorType == SensorType.Temperature &&
                        s.Value is > 0f and < 125f &&
                        s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
            .ToList() ?? [];

        // Validate Package Power (> 0 W — never report 0 W as valid)
        var powerSensor = lhmCpu?.Sensors
            .Where(s => s.SensorType == SensorType.Power && s.Value is > 0.1f)
            .OrderByDescending(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

        SensorValue pkgPower = powerSensor?.Value is float pv && pv > 0.1f
            ? SensorValue.Available(pv, "W", "LibreHardwareMonitor")
            : SensorValue.Unavailable("W", "LibreHardwareMonitor",
                _isElevated ? "Power sensor not exposed" : "Requires Administrator privileges");

        // Validate Clock speeds (> 100 MHz — never report 0 MHz as valid)
        var clockSensors = lhmCpu?.Sensors
            .Where(s => s.SensorType == SensorType.Clock && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) && s.Value is > 100f)
            .Select(s => (double)s.Value!.Value)
            .ToList() ?? [];

        double? currentClock = clockSensors.Count > 0 ? clockSensors.Average() : null;
        if (!currentClock.HasValue && _baseClockMhz is > 100)
        {
            double? perfPct = SafeNextValue(_cpuPerfCounter);
            if (perfPct is > 1)
            {
                currentClock = _baseClockMhz.Value * (perfPct.Value / 100.0);
            }
        }

        double? maxClock = clockSensors.Count > 0 ? clockSensors.Max() : _baseClockMhz;

        // Per-thread utilization
        var threads = new List<CpuCoreMetrics>();
        if (_coreCounters.Count > 0)
        {
            foreach (var (idx, name, counter) in _coreCounters)
            {
                double load = Math.Clamp(SafeNextValue(counter) ?? 0, 0, 100);
                double? cClock = idx < clockSensors.Count ? clockSensors[idx] : currentClock;
                double? cTemp = idx < coreTempSensors.Count ? coreTempSensors[idx].Value : null;
                threads.Add(new CpuCoreMetrics(idx, name, load, cClock, cTemp));
            }
        }
        else if (lhmCpu is not null)
        {
            var lhmCores = lhmCpu.Sensors
                .Where(s => s.SensorType == SensorType.Load && !s.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
                .ToList();
            for (int i = 0; i < lhmCores.Count; i++)
            {
                double? cTemp = i < coreTempSensors.Count ? coreTempSensors[i].Value : null;
                threads.Add(new CpuCoreMetrics(i, lhmCores[i].Name, lhmCores[i].Value ?? 0, currentClock, cTemp));
            }
        }

        // Physical core rollup
        var physicalLoads = new List<CpuCoreMetrics>();
        int threadsPerCore = _physicalCores > 0 ? Math.Max(1, threads.Count / _physicalCores) : 1;
        for (int c = 0; c < _physicalCores && c * threadsPerCore < threads.Count; c++)
        {
            var slice = threads.Skip(c * threadsPerCore).Take(threadsPerCore).ToList();
            double avgLoad = slice.Average(t => t.LoadPercent);
            double? cClock = c < clockSensors.Count ? clockSensors[c] : currentClock;
            double? cTemp = c < coreTempSensors.Count ? coreTempSensors[c].Value : null;
            physicalLoads.Add(new CpuCoreMetrics(c, $"Core {c}", avgLoad, cClock, cTemp));
        }

        return new CpuMetrics(
            _cpuModel,
            _physicalCores,
            _logicalProcessors,
            totalLoad,
            _baseClockMhz,
            currentClock,
            maxClock,
            cpuTemp,
            pkgPower,
            physicalLoads,
            threads,
            loadSource);
    }

    private List<GpuMetrics> CollectGpus(List<TemperatureEntry> temps, List<FanMetrics> fans)
    {
        var result = new List<GpuMetrics>();
        var lhmGpus = _computer?.Hardware
            .Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            .ToList() ?? [];

        for (int i = 0; i < lhmGpus.Count; i++)
        {
            var g = lhmGpus[i];
            string vendor = g.HardwareType switch
            {
                HardwareType.GpuNvidia => "NVIDIA",
                HardwareType.GpuAmd => "AMD",
                HardwareType.GpuIntel => "Intel",
                _ => "Unknown"
            };

            bool isDedicated = IsDedicatedGpu(g.Name, vendor);

            var util = FindSensor(g, SensorType.Load, "Core", "%", "LibreHardwareMonitor", "GPU load unavailable");
            var temp = FindPositiveSensor(g, SensorType.Temperature, "Core", "°C", "LibreHardwareMonitor", "GPU temp unavailable", 125);
            var hotspot = FindPositiveSensor(g, SensorType.Temperature, "Hot Spot", "°C", "LibreHardwareMonitor", "Hotspot sensor unavailable", 130);
            var vramUsed = FindSensor(g, SensorType.SmallData, "Memory Used", "MB", "LibreHardwareMonitor", "VRAM used unavailable");
            var vramTotal = FindPositiveSensor(g, SensorType.SmallData, "Memory Total", "MB", "LibreHardwareMonitor", "VRAM total unavailable");
            var coreClock = FindPositiveSensor(g, SensorType.Clock, "Core", "MHz", "LibreHardwareMonitor", "GPU clock unavailable");
            var memClock = FindPositiveSensor(g, SensorType.Clock, "Memory", "MHz", "LibreHardwareMonitor", "Memory clock unavailable");
            var power = FindPositiveSensor(g, SensorType.Power, "Package", "W", "LibreHardwareMonitor", "GPU power unavailable");
            if (!power.IsAvailable)
                power = FindPositiveSensor(g, SensorType.Power, "", "W", "LibreHardwareMonitor", "GPU power unavailable");

            var fanRpm = FindSensor(g, SensorType.Fan, "", "RPM", "LibreHardwareMonitor", "No GPU fan RPM sensor");
            var fanPct = FindSensor(g, SensorType.Control, "Fan", "%", "LibreHardwareMonitor", "No GPU fan % sensor");

            result.Add(new GpuMetrics(
                i, g.Name, vendor, isDedicated, util, temp, hotspot, vramUsed, vramTotal, coreClock, memClock, power, fanRpm, fanPct));

            temps.Add(new TemperatureEntry(
                g.Name,
                "GPU",
                temp.Source,
                temp,
                FormatHelpers.ClassifyTemperature(temp.Value)));

            if (fanRpm.IsAvailable || fanPct.IsAvailable)
            {
                fans.Add(new FanMetrics($"{g.Name} Fan", "LibreHardwareMonitor", fanRpm, fanPct));
            }
        }

        // Add any WMI GPUs not already represented by LHM (e.g. integrated graphics alongside dGPU)
        foreach (var (wmiName, wmiVendor, adapterRam) in _wmiGpus)
        {
            if (result.Any(r => r.Name.Contains(wmiName, StringComparison.OrdinalIgnoreCase) ||
                                wmiName.Contains(r.Name, StringComparison.OrdinalIgnoreCase)))
                continue;

            bool isDedicated = IsDedicatedGpu(wmiName, wmiVendor);
            var unavail = "Telemetry not exposed by driver";
            var totalMb = adapterRam > 0
                ? SensorValue.Available(adapterRam / (1024.0 * 1024.0), "MB", "WMI")
                : SensorValue.Unavailable("MB", "WMI", "VRAM total unavailable");

            result.Add(new GpuMetrics(
                result.Count,
                wmiName,
                wmiVendor,
                isDedicated,
                SensorValue.Unavailable("%", "WMI", unavail),
                SensorValue.Unavailable("°C", "WMI", unavail),
                SensorValue.Unavailable("°C", "WMI", unavail),
                SensorValue.Unavailable("MB", "WMI", unavail),
                totalMb,
                SensorValue.Unavailable("MHz", "WMI", unavail),
                SensorValue.Unavailable("MHz", "WMI", unavail),
                SensorValue.Unavailable("W", "WMI", unavail),
                SensorValue.Unavailable("RPM", "WMI", unavail),
                SensorValue.Unavailable("%", "WMI", unavail)));
        }

        // Order dedicated GPUs first so Overview always selects the true discrete GPU over iGPU
        return result
            .OrderByDescending(g => g.IsDedicated)
            .ThenByDescending(g => g.VramTotalMb.Value ?? 0)
            .Select((g, idx) => g with { Index = idx })
            .ToList();
    }

    private MemoryMetrics CollectMemory()
    {
        var memStatus = new NativeMethods.MEMORYSTATUSEX
        {
            dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>()
        };

        long cachedBytes = 0;
        long committedBytes = 0;
        long commitLimitBytes = 0;

        if (NativeMethods.GetPerformanceInfo(out var perfInfo, (uint)Marshal.SizeOf<NativeMethods.PERFORMANCE_INFORMATION>()))
        {
            long pageSize = (long)perfInfo.PageSize;
            cachedBytes = (long)perfInfo.SystemCache * pageSize;
            committedBytes = (long)perfInfo.CommitTotal * pageSize;
            commitLimitBytes = (long)perfInfo.CommitLimit * pageSize;
        }

        if (NativeMethods.GlobalMemoryStatusEx(ref memStatus))
        {
            long total = (long)memStatus.ullTotalPhys;
            long avail = (long)memStatus.ullAvailPhys;
            long used = Math.Max(0, total - avail);
            double pct = total > 0 ? (used * 100.0) / total : 0;

            long pfTotal = (long)memStatus.ullTotalPageFile;
            long pfUsed = Math.Max(0, pfTotal - (long)memStatus.ullAvailPageFile);

            return new MemoryMetrics(
                total, used, avail, cachedBytes, committedBytes, commitLimitBytes,
                pct, pfTotal, pfUsed,
                _memorySpeedMhz, _memoryType, _memoryModules, "Win32 GlobalMemoryStatusEx + PSAPI");
        }

        return new MemoryMetrics(0, 0, 0, 0, 0, 0, 0, 0, 0, _memorySpeedMhz, _memoryType, _memoryModules, "Unavailable");
    }

    private List<DriveMetrics> CollectDrives(List<TemperatureEntry> temps)
    {
        var result = new List<DriveMetrics>();

        var lhmStorages = _computer?.Hardware.Where(h => h.HardwareType == HardwareType.Storage).ToList() ?? [];
        foreach (var st in lhmStorages)
        {
            var stTemp = FindPositiveSensor(st, SensorType.Temperature, "", "°C", "SMART / LHM", "Drive temperature unavailable", 110);
            if (stTemp.IsAvailable)
            {
                temps.Add(new TemperatureEntry(st.Name, "Storage", stTemp.Source, stTemp, FormatHelpers.ClassifyTemperature(stTemp.Value)));
            }
        }

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                continue;

            try
            {
                string letter = drive.Name.TrimEnd('\\');
                long total = drive.TotalSize;
                long free = drive.AvailableFreeSpace;
                long used = Math.Max(0, total - free);
                double pct = total > 0 ? (used * 100.0) / total : 0;

                double readBps = 0;
                double writeBps = 0;
                SensorValue activity = SensorValue.Unavailable("%", "Windows PDH", "Counter unavailable");
                SensorValue responseMs = SensorValue.Unavailable("ms", "Windows PDH", "Counter unavailable");

                if (_diskCounters.TryGetValue(letter, out var counters))
                {
                    readBps = Math.Max(0, SafeNextValue(counters.Read) ?? 0);
                    writeBps = Math.Max(0, SafeNextValue(counters.Write) ?? 0);
                    double? act = SafeNextValue(counters.Active);
                    if (act.HasValue)
                    {
                        activity = SensorValue.Available(Math.Clamp(act.Value, 0, 100), "%", "Windows PDH");
                    }
                    double? sec = SafeNextValue(counters.SecPerTransfer);
                    if (sec.HasValue)
                    {
                        responseMs = SensorValue.Available(Math.Max(0, sec.Value * 1000.0), "ms", "Windows PDH");
                    }
                }

                (string modelName, string mediaType) = _driveModels.TryGetValue(letter, out var info)
                    ? info
                    : (string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel, drive.DriveType.ToString());

                SensorValue driveTemp = SensorValue.Unavailable("°C", "SMART",
                    _isElevated ? "SMART temperature not exposed" : "SMART temp often requires Admin");
                var matchedLhm = lhmStorages.FirstOrDefault(s =>
                    modelName.Contains(s.Name, StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Contains(modelName, StringComparison.OrdinalIgnoreCase))
                    ?? (result.Count < lhmStorages.Count ? lhmStorages[result.Count] : null);

                if (matchedLhm is not null)
                {
                    var matched = FindPositiveSensor(matchedLhm, SensorType.Temperature, "", "°C", "SMART / LHM", "Unavailable", 110);
                    if (matched.IsAvailable) driveTemp = matched;
                }

                string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel;
                result.Add(new DriveMetrics(
                    $"{label} ({letter})",
                    letter,
                    modelName,
                    drive.RootDirectory.FullName,
                    drive.DriveFormat,
                    mediaType,
                    total, used, free, pct,
                    readBps, writeBps, activity, responseMs, driveTemp));
            }
            catch (Exception ex)
            {
                _logger.Warn("Storage", $"Error reading drive {drive.Name}: {ex.Message}");
            }
        }

        return result;
    }

    private List<NetworkAdapterMetrics> CollectNetworks()
    {
        var result = new List<NetworkAdapterMetrics>();
        DateTime now = DateTime.UtcNow;

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;

                var stats = ni.GetIPStatistics();
                long rx = stats.BytesReceived;
                long tx = stats.BytesSent;

                double downBps = 0;
                double upBps = 0;

                if (_netPrev.TryGetValue(ni.Id, out var prev))
                {
                    double dt = (now - prev.TimeUtc).TotalSeconds;
                    if (dt > 0.05)
                    {
                        downBps = Math.Max(0, (rx - prev.Rx) / dt);
                        upBps = Math.Max(0, (tx - prev.Tx) / dt);
                    }
                }

                _netPrev[ni.Id] = (rx, tx, now);

                result.Add(new NetworkAdapterMetrics(
                    ni.Id,
                    ni.Name,
                    ni.Description,
                    ni.NetworkInterfaceType.ToString(),
                    ni.OperationalStatus == OperationalStatus.Up,
                    ni.Speed,
                    downBps,
                    upBps,
                    rx,
                    tx));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Network", $"Error polling network adapters: {ex.Message}");
        }

        return result
            .OrderByDescending(n => n.IsUp)
            .ThenByDescending(n => n.DownloadBytesPerSec + n.UploadBytesPerSec)
            .ToList();
    }

    private void CollectMotherboardFans(List<FanMetrics> fans, List<TemperatureEntry> temps)
    {
        if (_computer is null) return;

        foreach (var hw in _computer.Hardware)
        {
            if (hw.HardwareType is not (HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.Cooler))
                continue;

            CollectFansFromNode(hw, fans, temps);
            foreach (var sub in hw.SubHardware)
            {
                CollectFansFromNode(sub, fans, temps);
            }
        }
    }

    private static void CollectFansFromNode(IHardware node, List<FanMetrics> fans, List<TemperatureEntry> temps)
    {
        foreach (var s in node.Sensors)
        {
            if (s.SensorType == SensorType.Fan && s.Value is > 0)
            {
                fans.Add(new FanMetrics(
                    $"{node.Name} - {s.Name}",
                    "LibreHardwareMonitor",
                    SensorValue.Available(s.Value.Value, "RPM", "LibreHardwareMonitor"),
                    SensorValue.Unavailable("%", "LibreHardwareMonitor", "Control % not paired")));
            }
            else if (s.SensorType == SensorType.Temperature && s.Value is > 0f and < 125f)
            {
                temps.Add(new TemperatureEntry(
                    $"{node.Name} - {s.Name}",
                    "Motherboard",
                    "LibreHardwareMonitor",
                    SensorValue.Available(s.Value.Value, "°C", "LibreHardwareMonitor"),
                    FormatHelpers.ClassifyTemperature(s.Value.Value)));
            }
        }
    }

    private static SensorValue FindSensor(IHardware hw, SensorType type, string nameContains, string unit, string source, string unavailableReason)
    {
        var sensor = hw.Sensors.FirstOrDefault(s =>
            s.SensorType == type &&
            s.Value.HasValue &&
            (string.IsNullOrEmpty(nameContains) || s.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase)));

        return sensor?.Value is float v
            ? SensorValue.Available(v, unit, source)
            : SensorValue.Unavailable(unit, source, unavailableReason);
    }

    private static SensorValue FindPositiveSensor(IHardware hw, SensorType type, string nameContains, string unit, string source, string unavailableReason, float maxValid = float.MaxValue)
    {
        var sensor = hw.Sensors.FirstOrDefault(s =>
            s.SensorType == type &&
            s.Value is > 0f &&
            s.Value.Value < maxValid &&
            (string.IsNullOrEmpty(nameContains) || s.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase)));

        return sensor?.Value is float v
            ? SensorValue.Available(v, unit, source)
            : SensorValue.Unavailable(unit, source, unavailableReason);
    }

    private static bool IsDedicatedGpu(string name, string vendor)
    {
        if (name.Contains("UHD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Iris", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("780M", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("760M", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("680M", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("660M", StringComparison.OrdinalIgnoreCase) ||
            (name.Contains("Vega", StringComparison.OrdinalIgnoreCase) && !name.Contains("RX", StringComparison.OrdinalIgnoreCase)) ||
            name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return vendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Quadro", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Arc ", StringComparison.OrdinalIgnoreCase);
    }

    private static double? SafeNextValue(PerformanceCounter? counter)
    {
        if (counter is null) return null;
        try { return counter.NextValue(); }
        catch { return null; }
    }

    private static string DetectVendor(string name)
    {
        if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
        if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (name.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        return "Unknown";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cpuTotalCounter?.Dispose();
        _cpuPerfCounter?.Dispose();
        foreach (var c in _coreCounters) c.Counter.Dispose();
        foreach (var d in _diskCounters.Values)
        {
            d.Read.Dispose();
            d.Write.Dispose();
            d.Active.Dispose();
            d.SecPerTransfer?.Dispose();
        }
        try { _computer?.Close(); } catch { /* ignore */ }
    }
}
