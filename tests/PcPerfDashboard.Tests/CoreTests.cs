using PcPerfDashboard.Core.Models;
using PcPerfDashboard.Core.Services;
using PcPerfDashboard.Core.Services.Fps;
using Xunit;

namespace PcPerfDashboard.Tests;

public sealed class CoreTests
{
    [Fact]
    public void RingBuffer_OverwritesOldestAndPreservesOrder()
    {
        var rb = new RingBuffer<int>(3);
        rb.Add(1);
        rb.Add(2);
        rb.Add(3);
        rb.Add(4);

        Assert.Equal(3, rb.Count);
        Assert.Equal([2, 3, 4], rb.ToArray());
        Assert.Equal(4, rb.LastOrDefault());

        rb.Clear();
        Assert.Equal(0, rb.Count);
    }

    [Fact]
    public void FormatHelpers_FormatsUnitsAccurately()
    {
        Assert.Equal("1.0 KB", FormatHelpers.FormatBytes(1024));
        Assert.Equal("2.0 MB/s", FormatHelpers.FormatBytesPerSec(2 * 1024 * 1024, NetworkSpeedUnit.BytesPerSec));
        Assert.Equal("8.0 Mbps", FormatHelpers.FormatBytesPerSec(1_000_000, NetworkSpeedUnit.BitsPerSec));
        Assert.Equal("212.0°F", FormatHelpers.FormatTemperature(100, TemperatureUnit.Fahrenheit));
        Assert.Equal("N/A", FormatHelpers.FormatTemperature(null, TemperatureUnit.Celsius));
    }

    [Fact]
    public void SettingsService_PersistsAndResets()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var svc = new SettingsService(logger, tempDir);
            svc.Load();

            var custom = svc.Current.Clone();
            custom.RefreshIntervalMs = 2000;
            custom.TempUnit = TemperatureUnit.Fahrenheit;
            custom.Theme = AppThemeMode.Light;
            svc.Save(custom);

            var svc2 = new SettingsService(logger, tempDir);
            svc2.Load();
            Assert.Equal(2000, svc2.Current.RefreshIntervalMs);
            Assert.Equal(TemperatureUnit.Fahrenheit, svc2.Current.TempUnit);
            Assert.Equal(AppThemeMode.Light, svc2.Current.Theme);

            svc2.ResetToDefaults();
            Assert.Equal(1000, svc2.Current.RefreshIntervalMs);
            Assert.Equal(AppThemeMode.Dark, svc2.Current.Theme);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task HistoryService_RecordsFiltersAndExportsCsv()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfHist_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var settings = new SettingsService(logger, tempDir);
            settings.Load();

            using var history = new HistoryService(logger, settings, tempDir);
            history.RecordSample(new HistorySample(DateTime.UtcNow.AddMinutes(-10), 10, 45, 20, 50, 40, 100, 200, 300, 400));
            history.RecordSample(new HistorySample(DateTime.UtcNow, 55, 62, 70, 68, 52, 1024, 2048, 4096, 512));

            var fiveMin = history.GetSamples(TimeSpan.FromMinutes(5));
            Assert.Single(fiveMin);
            Assert.Equal(55, fiveMin[0].CpuPercent);

            string csvPath = Path.Combine(tempDir, "export.csv");
            await history.ExportCsvAsync(csvPath, TimeSpan.FromMinutes(60));
            string[] lines = await File.ReadAllLinesAsync(csvPath);
            Assert.Equal(3, lines.Length);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void HybridHardwareMonitor_CollectsLiveSystemSnapshot()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfHw_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            using var hw = new HybridHardwareMonitorService(logger);
            hw.Initialize();
            var snapshot = hw.CollectSnapshot(new AppSettings());

            Assert.NotNull(snapshot.Cpu);
            Assert.False(string.IsNullOrWhiteSpace(snapshot.Cpu!.ModelName));
            Assert.True(snapshot.Cpu.LogicalProcessors >= 1);
            Assert.True(snapshot.Cpu.PhysicalCoreLoads.Count >= 1);
            if (snapshot.Cpu.Temperature.IsAvailable)
                Assert.True(snapshot.Cpu.Temperature.Value > 0);
            if (snapshot.Cpu.PackagePowerWatts.IsAvailable)
                Assert.True(snapshot.Cpu.PackagePowerWatts.Value > 0);

            Assert.NotNull(snapshot.Memory);
            Assert.True(snapshot.Memory!.TotalBytes > 0);
            Assert.True(snapshot.Memory.CommittedBytes > 0);

            Assert.True(snapshot.Drives.Count >= 1);
            Assert.False(string.IsNullOrWhiteSpace(snapshot.Drives[0].DriveLetter));
            Assert.False(string.IsNullOrWhiteSpace(snapshot.Drives[0].ModelName));
            Assert.True(snapshot.Uptime > TimeSpan.Zero);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ProcessMonitor_CollectsLiveProcesses()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfProc_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            using var proc = new ProcessMonitorService(logger);
            var list = proc.CollectProcesses();
            Assert.NotEmpty(list);
            Assert.Contains(list, p => p.Pid == Environment.ProcessId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void FpsMonitorService_HandlesNoRtssGracefully()
    {
        using var fps = new FpsMonitorService();
        fps.StartRecording();
        var metrics = fps.Poll();
        Assert.True(metrics.IsRecording);
        Assert.False(string.IsNullOrWhiteSpace(metrics.StatusMessage));
    }

    [Fact]
    public void FpsMonitorService_ComputesOnePercentAndPointOnePercentLowsFromFrameTimes()
    {
        var frameTimes = new List<double>();
        for (int i = 0; i < 99; i++) frameTimes.Add(10.0); // 100 FPS
        frameTimes.Add(50.0); // 1% slowest frame = 50ms -> 20 FPS

        var stats = FpsMonitorService.ComputeStats(frameTimes);
        Assert.NotNull(stats.AvgFps);
        Assert.NotNull(stats.OnePercentLowFps);
        Assert.NotNull(stats.PointOnePercentLowFps);
        Assert.True(stats.OnePercentLowFps < stats.AvgFps);
        Assert.Equal(20.0, stats.OnePercentLowFps!.Value, 1);
    }

    [Fact]
    public void SystemHealthService_NeverReportsHealthyWhenSensorsMissing()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfHealth_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var health = new SystemHealthService(logger);
            var snap = new SystemSnapshot(
                DateTime.UtcNow, TimeSpan.FromMinutes(10), "HOST", "Win11", false,
                new CpuMetrics("TestCPU", 4, 8, 12, 3600, 3600, 4200,
                    SensorValue.Unavailable("°C", "LHM", "Requires Admin"),
                    SensorValue.Unavailable("W", "LHM", "Requires Admin"),
                    [], [], "PDH"),
                [], null, [], [], [], [], null);

            var checks = health.Evaluate(snap, new AppSettings());
            Assert.Contains(checks, c => c.Status is HealthStatus.Unavailable or HealthStatus.Warning or HealthStatus.PartialData);
            Assert.DoesNotContain(checks, c => c.Component == "Thermal Sensors" && c.Status == HealthStatus.Healthy);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task BenchmarkService_RunsRealMemoryBenchmark()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfBench_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var bench = new BenchmarkService(logger, tempDir);
            var res = await bench.RunMemoryBenchmarkAsync(() => null);
            Assert.Equal(BenchmarkKind.Memory, res.Kind);
            Assert.True(res.Score > 0);
            Assert.Single(bench.GetHistory());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task HistoryService_ExportsJsonAndSettingsBackupRestores()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfBackup_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var settings = new SettingsService(logger, tempDir);
            settings.Load();

            var custom = settings.Current.Clone();
            custom.Profile = MonitoringProfile.LowResource;
            custom.QuietMode = true;
            settings.Save(custom);

            string backupPath = Path.Combine(tempDir, "backup.json");
            settings.ExportBackup(backupPath);
            settings.ResetToDefaults();
            Assert.Equal(MonitoringProfile.Desktop, settings.Current.Profile);

            Assert.True(settings.ImportBackup(backupPath));
            Assert.Equal(MonitoringProfile.LowResource, settings.Current.Profile);
            Assert.True(settings.Current.QuietMode);

            using var history = new HistoryService(logger, settings, tempDir);
            history.RecordSample(new HistorySample(DateTime.UtcNow, 42, 55, 30, 52, 48, 500, 250, 1000, 500));
            string jsonPath = Path.Combine(tempDir, "history.json");
            await history.ExportJsonAsync(jsonPath, TimeSpan.FromMinutes(15));
            Assert.True(File.Exists(jsonPath));
            Assert.Contains("42", await File.ReadAllTextAsync(jsonPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void AlertService_TriggersCpuTempAndMemoryAlerts()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfAlert_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var alerts = new AlertService(logger);
            var snap = new SystemSnapshot(
                DateTime.UtcNow, TimeSpan.FromMinutes(5), "HOST", "Win11", true,
                new CpuMetrics("TestCPU", 4, 8, 80, 3600, 4200, 4500,
                    SensorValue.Available(95, "°C", "LHM"),
                    SensorValue.Available(65, "W", "LHM"),
                    [], [], "PDH"),
                [],
                new MemoryMetrics(16L * 1024 * 1024 * 1024, 15L * 1024 * 1024 * 1024, 1L * 1024 * 1024 * 1024,
                    0, 0, 0, 93.75, 0, 0, 3200, "DDR4", [], "Test"),
                [], [], [], [], null);

            var active = alerts.Evaluate(snap, new AppSettings());
            Assert.Contains(active, a => a.RuleName == "CPU Overheating");
            Assert.Contains(active, a => a.RuleName == "High Memory Usage");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void SettingsService_RecoversFromCorruptedJsonAndClampsInvalidValues()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfCorrupt_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{ invalid json !!!");

            var logger = new DiagnosticLogger(tempDir);
            var svc = new SettingsService(logger, tempDir);
            svc.Load();

            Assert.Equal(1000, svc.Current.RefreshIntervalMs);
            Assert.Contains(logger.GetRecentEntries(), e => e.Level == "ERROR");

            var bad = svc.Current.Clone();
            bad.RefreshIntervalMs = -100;
            bad.CpuTempAlertCelsius = 999;
            bad.OverlayOpacity = 0.01;
            svc.Save(bad);

            Assert.Equal(500, svc.Current.RefreshIntervalMs);
            Assert.Equal(110, svc.Current.CpuTempAlertCelsius);
            Assert.Equal(0.35, svc.Current.OverlayOpacity);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void HistoryService_FlushesIncrementallyWithoutRewriting()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfFlush_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var settings = new SettingsService(logger, tempDir);
            settings.Load();

            using var history = new HistoryService(logger, settings, tempDir);
            history.RecordSample(new HistorySample(DateTime.UtcNow.AddSeconds(-2), 10, null, null, null, 40, 0, 0, 0, 0));
            history.FlushToDisk();

            string csvPath = Path.Combine(tempDir, "history_session.csv");
            Assert.Equal(2, File.ReadAllLines(csvPath).Length); // header + 1 row

            history.RecordSample(new HistorySample(DateTime.UtcNow, 25, null, null, null, 42, 0, 0, 0, 0));
            history.FlushToDisk();

            Assert.Equal(3, File.ReadAllLines(csvPath).Length); // header + 2 rows (appended)
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task BenchmarkService_SupportsCancellation()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfCancel_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            var bench = new BenchmarkService(logger, tempDir);
            using var cts = new CancellationTokenSource(120);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bench.RunCpuBenchmarkAsync(() => null, cts.Token));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void StressTest_RepeatedHardwareAndProcessPollsRemainBounded()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfStress_" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new DiagnosticLogger(tempDir);
            using var hw = new HybridHardwareMonitorService(logger);
            using var procs = new ProcessMonitorService(logger);
            hw.Initialize();

            // Warmup
            var cfg = new AppSettings();
            _ = hw.CollectSnapshot(cfg);
            _ = procs.CollectProcesses();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            long memBefore = GC.GetTotalMemory(true);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 25; i++)
            {
                var snap = hw.CollectSnapshot(cfg);
                Assert.NotNull(snap.Cpu);
                var list = procs.CollectProcesses();
                Assert.NotEmpty(list);
            }
            sw.Stop();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            long memAfter = GC.GetTotalMemory(true);
            long deltaBytes = memAfter - memBefore;

            // 25 full hardware+process polls should complete comfortably and not leak tens of MB
            Assert.True(sw.ElapsedMilliseconds < 25000, $"25 polls took too long: {sw.ElapsedMilliseconds}ms");
            Assert.True(deltaBytes < 20 * 1024 * 1024, $"Managed memory grew unexpectedly by {deltaBytes} bytes");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GamingHubService_ManualRegistrationAndDeduplication()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "PcPerfGaming_" + Guid.NewGuid().ToString("N"));
        string dummyExe = Path.Combine(tempDir, "TestGame.exe");
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(dummyExe, "MZ");

            var logger = new DiagnosticLogger(tempDir);
            var settings = new SettingsService(logger, tempDir);
            settings.Load();

            var hub = new GamingHubService(logger, settings, tempDir);
            hub.AddManualGame(dummyExe, "Test Game");
            hub.AddManualGame(dummyExe, "Test Game");

            Assert.Single(hub.GetGames(), g => g.ExecutablePath == dummyExe);

            hub.RemoveManualGame(dummyExe);
            Assert.DoesNotContain(hub.GetGames(), g => g.ExecutablePath == dummyExe);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void PrivilegeService_AccuratelyReportsNonElevatedDiagnostics()
    {
        var diag = PrivilegeService.GetDiagnostics(hasPermissionLimitedSensors: true);
        Assert.Equal(PrivilegeService.IsCurrentProcessElevated(), diag.IsElevated);
        Assert.False(string.IsNullOrWhiteSpace(diag.CurrentLevelText));
        Assert.False(string.IsNullOrWhiteSpace(diag.DetailsText));
        if (!diag.IsElevated)
        {
            Assert.Contains("Standard User", diag.CurrentLevelText);
            Assert.Contains("Administrator", diag.DetailsText);
        }
    }

    [Fact]
    public void AppInfo_ReportsOfficialV1Version()
    {
        Assert.Equal("1.0.0", PcPerfDashboard.Core.AppInfo.Version);
        Assert.Equal("v1.0.0", PcPerfDashboard.Core.AppInfo.DisplayVersion);
        Assert.Equal("1.0.0.0", typeof(PcPerfDashboard.Core.AppInfo).Assembly.GetName().Version?.ToString());
    }
}
