using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class SystemHealthService
{
    private readonly IDiagnosticLogger _logger;

    public SystemHealthService(IDiagnosticLogger logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<SystemHealthCheck> Evaluate(SystemSnapshot snapshot, AppSettings settings)
    {
        var checks = new List<SystemHealthCheck>();

        // 1. CPU & GPU Thermals (never report Healthy if temperature sensors are missing)
        var validTemps = snapshot.Temperatures.Where(t => t.Reading.IsAvailable && t.Reading.Value.HasValue).ToList();
        if (validTemps.Count == 0)
        {
            checks.Add(new SystemHealthCheck(
                "Thermal Sensors",
                HealthStatus.Unavailable,
                "No temperature sensors exposed",
                snapshot.IsElevated
                    ? "Hardware did not expose thermal sensors."
                    : "Run as Administrator to unlock CPU MSR/Ring0 and SMART temperatures."));
        }
        else
        {
            bool missingCpuTemp = snapshot.Cpu is not null && !snapshot.Cpu.Temperature.IsAvailable;
            var hottest = validTemps.OrderByDescending(t => t.Reading.Value!.Value).First();
            double hotVal = hottest.Reading.Value!.Value;

            HealthStatus thermalStatus = hotVal >= settings.CpuTempAlertCelsius ? HealthStatus.Critical
                : hotVal >= 78 ? HealthStatus.Warning
                : missingCpuTemp ? HealthStatus.PartialData
                : HealthStatus.Healthy;

            checks.Add(new SystemHealthCheck(
                "Thermal Sensors",
                thermalStatus,
                $"Peak {hottest.Label}: {FormatHelpers.FormatTemperature(hotVal, settings.TempUnit)}",
                missingCpuTemp
                    ? "GPU/Board temps active, but CPU package temperature is unavailable."
                    : $"{validTemps.Count} active thermal sensor(s) within operating range."));
        }

        // 2. Memory Pressure
        if (snapshot.Memory is null)
        {
            checks.Add(new SystemHealthCheck("Memory Pressure", HealthStatus.Unavailable, "Memory telemetry disabled or unavailable", ""));
        }
        else
        {
            double pct = snapshot.Memory.UsagePercent;
            var status = pct >= settings.MemoryUsageAlertPercent ? HealthStatus.Critical
                : pct >= 78 ? HealthStatus.Warning
                : HealthStatus.Healthy;
            checks.Add(new SystemHealthCheck(
                "Memory Pressure",
                status,
                $"{pct:F1}% used ({FormatHelpers.FormatBytes(snapshot.Memory.AvailableBytes)} free)",
                $"Committed: {FormatHelpers.FormatBytes(snapshot.Memory.CommittedBytes)} / {FormatHelpers.FormatBytes(snapshot.Memory.CommitLimitBytes)}"));
        }

        // 3. Storage Capacity & SMART Health
        if (snapshot.Drives.Count == 0)
        {
            checks.Add(new SystemHealthCheck("Storage Capacity", HealthStatus.Unavailable, "No storage drives detected", ""));
        }
        else
        {
            var lowestFree = snapshot.Drives.OrderBy(d => 100.0 - d.UsagePercent).First();
            double freePct = 100.0 - lowestFree.UsagePercent;
            var status = freePct <= settings.LowDiskFreeAlertPercent ? HealthStatus.Critical
                : freePct <= 18 ? HealthStatus.Warning
                : HealthStatus.Healthy;
            checks.Add(new SystemHealthCheck(
                "Storage Capacity",
                status,
                $"{lowestFree.DriveLetter} has {freePct:F1}% free ({FormatHelpers.FormatBytes(lowestFree.FreeBytes)})",
                $"{snapshot.Drives.Count} drive(s) monitored ({lowestFree.ModelName})."));
        }

        // 4. Sensor Coverage & Missing Sensors
        int missingCount = 0;
        if (snapshot.Cpu is { Temperature.IsAvailable: false }) missingCount++;
        if (snapshot.Cpu is { PackagePowerWatts.IsAvailable: false }) missingCount++;
        if (snapshot.Fans.Count == 0) missingCount++;
        if (snapshot.Gpus.Any(g => !g.UtilizationPercent.IsAvailable)) missingCount++;

        checks.Add(new SystemHealthCheck(
            "Sensor Coverage",
            missingCount == 0 ? HealthStatus.Healthy : (snapshot.IsElevated ? HealthStatus.PartialData : HealthStatus.Warning),
            missingCount == 0 ? "All primary hardware sensors active" : $"{missingCount} sensor group(s) unavailable",
            snapshot.IsElevated
                ? "Running with Administrator privileges."
                : "Running as Standard User; MSR/SuperIO/SMART sensors may require elevation."));

        // 5. Monitoring Service Errors
        var recentErrors = _logger.GetRecentEntries()
            .Where(e => e.Level == "ERROR" && (DateTime.UtcNow - e.TimestampUtc).TotalMinutes <= 15)
            .ToList();

        checks.Add(new SystemHealthCheck(
            "Monitoring Service",
            recentErrors.Count > 0 ? HealthStatus.Warning : HealthStatus.Healthy,
            recentErrors.Count > 0 ? $"{recentErrors.Count} error(s) in last 15 min" : "Polling healthy, zero service errors",
            recentErrors.Count > 0 ? recentErrors[^1].Message : "All collection loops operating normally."));

        return checks;
    }
}
