using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services.Fps;

public sealed class FpsMonitorService : IFpsMonitorService
{
    private readonly IReadOnlyList<IFpsProvider> _providers;
    private readonly RingBuffer<double> _recentFrameTimes = new(180);
    private readonly RingBuffer<double> _sessionFrameTimes = new(3600);

    private bool _isRecording;
    private int _spikeCount;

    public FpsMonitorService(IEnumerable<IFpsProvider>? providers = null)
    {
        _providers = providers?.ToList() ?? [new RtssFpsProvider()];
    }

    public void StartRecording()
    {
        ResetSessionStats();
        _isRecording = true;
    }

    public void StopRecording()
    {
        _isRecording = false;
    }

    public void ResetSessionStats()
    {
        _spikeCount = 0;
        _recentFrameTimes.Clear();
        _sessionFrameTimes.Clear();
    }

    public FpsMetrics Poll()
    {
        string lastStatus = "No FPS provider active";
        string providerName = _providers.Count > 0 ? _providers[0].Name : "None";

        foreach (var provider in _providers)
        {
            providerName = provider.Name;
            if (provider.TryRead(out string? proc, out double fps, out double frameTimeMs, out string status))
            {
                if (frameTimeMs > 0)
                {
                    _recentFrameTimes.Add(frameTimeMs);
                    if (_isRecording)
                    {
                        _sessionFrameTimes.Add(frameTimeMs);
                        if (frameTimeMs > 33.33) // >30 FPS threshold spike
                            _spikeCount++;
                    }
                }

                var stats = ComputeStats(_sessionFrameTimes.ToArray());
                return new FpsMetrics(
                    provider.Name,
                    true,
                    _isRecording,
                    status,
                    proc,
                    fps,
                    stats.AvgFps,
                    stats.MinFps,
                    stats.MaxFps,
                    stats.OnePercentLowFps,
                    stats.PointOnePercentLowFps,
                    frameTimeMs,
                    _spikeCount,
                    _sessionFrameTimes.Count,
                    _recentFrameTimes.ToArray());
            }

            lastStatus = status;
        }

        var existingStats = ComputeStats(_sessionFrameTimes.ToArray());
        return new FpsMetrics(
            providerName,
            false,
            _isRecording,
            lastStatus,
            null,
            null,
            existingStats.AvgFps,
            existingStats.MinFps,
            existingStats.MaxFps,
            existingStats.OnePercentLowFps,
            existingStats.PointOnePercentLowFps,
            null,
            _spikeCount,
            _sessionFrameTimes.Count,
            _recentFrameTimes.ToArray());
    }

    /// <summary>
    /// Computes Average, Min, Max, 1% Low, and 0.1% Low FPS directly from actual frame-time samples.
    /// </summary>
    public static (double? AvgFps, double? MinFps, double? MaxFps, double? OnePercentLowFps, double? PointOnePercentLowFps)
        ComputeStats(IReadOnlyList<double> frameTimesMs)
    {
        if (frameTimesMs.Count == 0)
            return (null, null, null, null, null);

        var valid = frameTimesMs.Where(ft => ft is > 0.1 and < 10000).OrderBy(ft => ft).ToArray();
        if (valid.Length == 0)
            return (null, null, null, null, null);

        double avgFt = valid.Average();
        double minFt = valid[0];
        double maxFt = valid[^1];

        int p99Index = Math.Clamp((int)(valid.Length * 0.99), 0, valid.Length - 1);
        int p999Index = Math.Clamp((int)(valid.Length * 0.999), 0, valid.Length - 1);

        double onePctFt = valid[p99Index];
        double pointOnePctFt = valid[p999Index];

        return (
            1000.0 / avgFt,
            1000.0 / maxFt,
            1000.0 / minFt,
            1000.0 / onePctFt,
            1000.0 / pointOnePctFt);
    }

    public void Dispose()
    {
        foreach (var p in _providers) p.Dispose();
    }
}
