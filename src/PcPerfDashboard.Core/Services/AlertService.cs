using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class AlertService
{
    private readonly IDiagnosticLogger _logger;
    private readonly RingBuffer<AlertEvent> _history = new(200);
    private readonly Dictionary<string, DateTime> _cooldowns = new();

    public AlertService(IDiagnosticLogger logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<AlertEvent> GetHistory() => _history.ToArray().Reverse().ToList();

    public IReadOnlyList<AlertEvent> Evaluate(SystemSnapshot snapshot, AppSettings settings)
    {
        var active = new List<AlertEvent>();
        var now = DateTime.UtcNow;

        if (snapshot.Cpu?.Temperature.IsAvailable == true &&
            snapshot.Cpu.Temperature.Value is double cpuT &&
            cpuT >= settings.CpuTempAlertCelsius)
        {
            var ev = new AlertEvent(now, "CPU Overheating", HealthStatus.Critical,
                $"CPU temperature {FormatHelpers.FormatTemperature(cpuT, settings.TempUnit)} exceeds {settings.CpuTempAlertCelsius:F0}°C", true);
            active.Add(ev);
            RecordIfCooldownElapsed("CPU_TEMP", ev);
        }

        foreach (var gpu in snapshot.Gpus)
        {
            if (gpu.Temperature.IsAvailable && gpu.Temperature.Value is double gpuT && gpuT >= settings.GpuTempAlertCelsius)
            {
                var ev = new AlertEvent(now, "GPU Overheating", HealthStatus.Critical,
                    $"{gpu.Name} reached {FormatHelpers.FormatTemperature(gpuT, settings.TempUnit)} (limit {settings.GpuTempAlertCelsius:F0}°C)", true);
                active.Add(ev);
                RecordIfCooldownElapsed($"GPU_TEMP_{gpu.Index}", ev);
            }
        }

        if (snapshot.Memory is not null && snapshot.Memory.UsagePercent >= settings.MemoryUsageAlertPercent)
        {
            var ev = new AlertEvent(now, "High Memory Usage", HealthStatus.Warning,
                $"RAM usage at {snapshot.Memory.UsagePercent:F1}% (limit {settings.MemoryUsageAlertPercent:F0}%)", true);
            active.Add(ev);
            RecordIfCooldownElapsed("RAM_HIGH", ev);
        }

        foreach (var drive in snapshot.Drives)
        {
            double freePct = 100.0 - drive.UsagePercent;
            if (freePct <= settings.LowDiskFreeAlertPercent)
            {
                var ev = new AlertEvent(now, "Low Disk Space", HealthStatus.Warning,
                    $"Drive {drive.DriveLetter} only has {freePct:F1}% free ({FormatHelpers.FormatBytes(drive.FreeBytes)})", true);
                active.Add(ev);
                RecordIfCooldownElapsed($"DISK_LOW_{drive.DriveLetter}", ev);
            }
        }

        if (settings.AlertOnMonitoringErrors)
        {
            var err = _logger.GetRecentEntries()
                .LastOrDefault(e => e.Level == "ERROR" && (now - e.TimestampUtc).TotalSeconds < 30);
            if (err is not null)
            {
                var ev = new AlertEvent(now, "Monitoring Service Error", HealthStatus.Warning, err.Message, true);
                active.Add(ev);
                RecordIfCooldownElapsed("MON_ERR", ev);
            }
        }

        return active;
    }

    private void RecordIfCooldownElapsed(string key, AlertEvent ev)
    {
        if (_cooldowns.TryGetValue(key, out var last) && (ev.TimestampUtc - last).TotalMinutes < 2)
            return;

        _cooldowns[key] = ev.TimestampUtc;
        _history.Add(ev);
        _logger.Warn("Alert", $"{ev.RuleName}: {ev.Message}");
    }

    public void ClearHistory() => _history.Clear();
}
