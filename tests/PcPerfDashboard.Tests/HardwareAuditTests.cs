using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;
using Xunit;
using Xunit.Abstractions;

namespace PcPerfDashboard.Tests;

public sealed class HardwareAuditTests
{
    private readonly ITestOutputHelper _out;

    public HardwareAuditTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Audit_LiveHardwareReadingsAndMultiGpu()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfAudit_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            using var hw = new HybridHardwareMonitorService(logger);
            hw.Initialize();

            // Two polls (150ms apart) so PDH delta counters settle
            _ = hw.CollectSnapshot(new AppSettings());
            Thread.Sleep(150);
            var snap = hw.CollectSnapshot(new AppSettings());

            _out.WriteLine($"Elevated: {snap.IsElevated}");
            _out.WriteLine($"CPU: {snap.Cpu?.ModelName} | Cores: {snap.Cpu?.PhysicalCores}/{snap.Cpu?.LogicalProcessors} | Load: {snap.Cpu?.TotalLoadPercent:F1}% | Clock: {snap.Cpu?.CurrentClockMhz:F0} MHz | Temp: {snap.Cpu?.Temperature.Format()} ({snap.Cpu?.Temperature.UnavailableReason}) | Power: {snap.Cpu?.PackagePowerWatts.Format()}");
            _out.WriteLine($"GPUs detected: {snap.Gpus.Count}");
            foreach (var g in snap.Gpus)
            {
                _out.WriteLine($"  GPU {g.Index}: {g.Name} | Vendor: {g.Vendor} | Dedicated: {g.IsDedicated} | Load: {g.UtilizationPercent.Format()} | Temp: {g.Temperature.Format()} | Hotspot: {g.HotspotTemperature.Format()} | VRAM: {g.VramUsedMb.Format("F0")}/{g.VramTotalMb.Format("F0")} | Clock: {g.CoreClockMhz.Format("F0")} | MemClock: {g.MemoryClockMhz.Format("F0")} | Power: {g.PowerWatts.Format()} | Fan: {g.FanRpm.Format("F0")}");
            }
            _out.WriteLine($"RAM: {FormatHelpers.FormatBytes(snap.Memory?.UsedBytes ?? 0)} / {FormatHelpers.FormatBytes(snap.Memory?.TotalBytes ?? 0)} ({snap.Memory?.UsagePercent:F1}%) | Speed: {snap.Memory?.ConfiguredSpeedMhz} MHz | Modules: {snap.Memory?.Modules.Count}");
            _out.WriteLine($"Drives: {snap.Drives.Count}");
            foreach (var d in snap.Drives)
            {
                _out.WriteLine($"  {d.DriveLetter} {d.ModelName} ({d.MediaType}) | Used: {d.UsagePercent:F1}% | R: {FormatHelpers.FormatBytesPerSec(d.ReadBytesPerSec)} W: {FormatHelpers.FormatBytesPerSec(d.WriteBytesPerSec)} | Act: {d.ActivityPercent.Format("F0")} | Resp: {d.ResponseTimeMs.Format("F1")} | Temp: {d.Temperature.Format()}");
            }
            _out.WriteLine($"Networks: {snap.Networks.Count(n => n.IsUp)} up / {snap.Networks.Count} total");
            _out.WriteLine($"Temps: {snap.Temperatures.Count}, Fans: {snap.Fans.Count}");

            Assert.NotNull(snap.Cpu);
            Assert.NotEmpty(snap.Gpus);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
