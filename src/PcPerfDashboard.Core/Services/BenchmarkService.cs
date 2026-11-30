using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class BenchmarkService
{
    private readonly IDiagnosticLogger _logger;
    private readonly string _historyPath;
    private readonly string _benchDir;
    private readonly List<BenchmarkResult> _history = [];

    public BenchmarkService(IDiagnosticLogger logger, string? baseDirectory = null)
    {
        _logger = logger;
        _benchDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcPerfDashboard");
        Directory.CreateDirectory(_benchDir);
        _historyPath = Path.Combine(_benchDir, "benchmarks.json");
        LoadHistory();
    }

    public IReadOnlyList<BenchmarkResult> GetHistory() => _history.OrderByDescending(b => b.TimestampUtc).ToList();

    public async Task<BenchmarkResult> RunCpuBenchmarkAsync(Func<SystemSnapshot?> getLatestSnapshot, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        long totalIterations = 0;

        await Task.Run(() =>
        {
            int threads = Environment.ProcessorCount;
            var counts = new long[threads];
            Parallel.For(0, threads, new ParallelOptions { CancellationToken = ct }, tid =>
            {
                using var sha = SHA256.Create();
                byte[] buffer = new byte[4096];
                Random.Shared.NextBytes(buffer);
                long localCount = 0;
                var endTick = Environment.TickCount64 + 2500;
                while (Environment.TickCount64 < endTick && !ct.IsCancellationRequested)
                {
                    sha.TryComputeHash(buffer, buffer, out _);
                    localCount++;
                }
                counts[tid] = localCount;
            });
            totalIterations = counts.Sum();
        }, ct).ConfigureAwait(false);

        sw.Stop();
        double opsPerSec = totalIterations / Math.Max(0.1, sw.Elapsed.TotalSeconds);
        double score = Math.Round(opsPerSec / 100.0, 0);

        var snap = getLatestSnapshot();
        var result = new BenchmarkResult(
            Guid.NewGuid(),
            BenchmarkKind.Cpu,
            "Multi-Core SHA-256 & Integer Throughput",
            $"All {Environment.ProcessorCount} logical threads (2.5s compute pass)",
            DateTime.UtcNow,
            score,
            "pts",
            sw.Elapsed.TotalSeconds,
            snap?.Cpu?.Temperature.Value,
            snap?.Cpu?.CurrentClockMhz,
            snap?.Cpu?.PackagePowerWatts.Value,
            $"{totalIterations:N0} hashes ({opsPerSec:N0} ops/s)");

        SaveResult(result);
        return result;
    }

    public async Task<BenchmarkResult> RunMemoryBenchmarkAsync(Func<SystemSnapshot?> getLatestSnapshot, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        long bytesCopied = 0;

        await Task.Run(() =>
        {
            const int blockBytes = 32 * 1024 * 1024; // 32 MB
            byte[] src = new byte[blockBytes];
            byte[] dst = new byte[blockBytes];
            Array.Fill(src, (byte)0x5A);

            var endTick = Environment.TickCount64 + 1800;
            while (Environment.TickCount64 < endTick && !ct.IsCancellationRequested)
            {
                Buffer.BlockCopy(src, 0, dst, 0, blockBytes);
                bytesCopied += blockBytes;
            }
        }, ct).ConfigureAwait(false);

        sw.Stop();
        double mbPerSec = (bytesCopied / (1024.0 * 1024.0)) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
        var snap = getLatestSnapshot();

        var result = new BenchmarkResult(
            Guid.NewGuid(),
            BenchmarkKind.Memory,
            "Sequential Memory Bandwidth Copy",
            "32 MB buffer block-copy throughput (1.8s pass)",
            DateTime.UtcNow,
            Math.Round(mbPerSec, 0),
            "MB/s",
            sw.Elapsed.TotalSeconds,
            null,
            snap?.Memory?.ConfiguredSpeedMhz,
            null,
            $"{FormatHelpers.FormatBytes(bytesCopied)} transferred");

        SaveResult(result);
        return result;
    }

    public async Task<BenchmarkResult> RunStorageBenchmarkAsync(Func<SystemSnapshot?> getLatestSnapshot, CancellationToken ct = default)
    {
        string tempFile = Path.Combine(_benchDir, $"bench_io_{Guid.NewGuid():N}.tmp");
        var sw = Stopwatch.StartNew();
        double writeMbSec = 0;
        double readMbSec = 0;

        try
        {
            byte[] chunk = new byte[1024 * 1024]; // 64 chunks = 64 MB
            Random.Shared.NextBytes(chunk);

            var wSw = Stopwatch.StartNew();
            await using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                for (int i = 0; i < 64; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await fs.WriteAsync(chunk, ct).ConfigureAwait(false);
                }
                await fs.FlushAsync(ct).ConfigureAwait(false);
            }
            wSw.Stop();
            writeMbSec = 64.0 / Math.Max(0.01, wSw.Elapsed.TotalSeconds);

            var rSw = Stopwatch.StartNew();
            await using (var fs = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.None, 65536))
            {
                while (await fs.ReadAsync(chunk, ct).ConfigureAwait(false) > 0) { }
            }
            rSw.Stop();
            readMbSec = 64.0 / Math.Max(0.01, rSw.Elapsed.TotalSeconds);
        }
        finally
        {
            sw.Stop();
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { /* ignore */ }
        }

        double combined = Math.Round((readMbSec + writeMbSec) / 2.0, 0);
        var snap = getLatestSnapshot();
        var drive = snap?.Drives.FirstOrDefault();

        var result = new BenchmarkResult(
            Guid.NewGuid(),
            BenchmarkKind.Storage,
            "Sequential Disk Write-Through & Read (64 MB)",
            $"Target: {Path.GetPathRoot(tempFile)} ({drive?.ModelName ?? "Local Disk"})",
            DateTime.UtcNow,
            combined,
            "MB/s",
            sw.Elapsed.TotalSeconds,
            drive?.Temperature.Value,
            null,
            null,
            $"Read: {readMbSec:F0} MB/s  •  Write: {writeMbSec:F0} MB/s");

        SaveResult(result);
        return result;
    }

    public BenchmarkResult RecordGpuResult(double scoreFps, double durationSec, string details, SystemSnapshot? snap)
    {
        var gpu = snap?.Gpus.FirstOrDefault();
        var result = new BenchmarkResult(
            Guid.NewGuid(),
            BenchmarkKind.Gpu,
            "Direct2D / WPF Hardware Rasterization Pass",
            $"GPU: {gpu?.Name ?? "Primary Display Adapter"}",
            DateTime.UtcNow,
            Math.Round(scoreFps, 1),
            "FPS",
            durationSec,
            gpu?.Temperature.Value,
            gpu?.CoreClockMhz.Value,
            gpu?.PowerWatts.Value,
            details);

        SaveResult(result);
        return result;
    }

    private void SaveResult(BenchmarkResult result)
    {
        _history.Add(result);
        try
        {
            var trimmed = _history.TakeLast(100).ToList();
            File.WriteAllText(_historyPath, JsonSerializer.Serialize(trimmed, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            _logger.Warn("Benchmark", $"Failed to save benchmark history: {ex.Message}");
        }
    }

    private void LoadHistory()
    {
        try
        {
            if (File.Exists(_historyPath))
            {
                var loaded = JsonSerializer.Deserialize<List<BenchmarkResult>>(File.ReadAllText(_historyPath));
                if (loaded is not null) _history.AddRange(loaded.TakeLast(100));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Benchmark", $"Failed to load benchmark history: {ex.Message}");
        }
    }
}
