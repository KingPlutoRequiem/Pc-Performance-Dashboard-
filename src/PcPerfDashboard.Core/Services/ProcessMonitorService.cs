using System.Diagnostics;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class ProcessMonitorService : IProcessMonitorService
{
    private static readonly HashSet<string> CriticalProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services",
        "lsass", "svchost", "winlogon", "dwm", "fontdrvhost", "Memory Compression"
    };

    private sealed record PrevProcSample(TimeSpan CpuTime, ulong IoBytes, DateTime TimestampUtc);

    private readonly Dictionary<int, PrevProcSample> _prevSamples = new();
    private readonly IDiagnosticLogger _logger;
    private readonly int _logicalProcessors = Math.Max(1, Environment.ProcessorCount);

    public ProcessMonitorService(IDiagnosticLogger logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<ProcessInfoModel> CollectProcesses()
    {
        var result = new List<ProcessInfoModel>(256);
        var now = DateTime.UtcNow;
        var seenPids = new HashSet<int>();

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            _logger.Error("Processes", "Failed to enumerate processes.", ex);
            return result;
        }

        foreach (var p in processes)
        {
            try
            {
                int pid = p.Id;
                seenPids.Add(pid);
                if (pid == 0) continue; // System Idle Process

                string name = p.ProcessName;
                long memBytes = p.WorkingSet64;
                int threads = p.Threads.Count;
                string status = p.Responding ? "Running" : "Not Responding";
                bool isCritical = CriticalProcessNames.Contains(name) || pid <= 4;

                TimeSpan totalCpu = TimeSpan.Zero;
                try { totalCpu = p.TotalProcessorTime; } catch { /* Access denied for protected processes */ }

                ulong ioBytes = 0;
                try
                {
                    if (NativeMethods.GetProcessIoCounters(p.Handle, out var io))
                    {
                        ioBytes = io.ReadTransferCount + io.WriteTransferCount;
                    }
                }
                catch { /* Access denied for protected processes */ }

                double cpuPct = 0;
                double diskBps = 0;

                if (_prevSamples.TryGetValue(pid, out var prev))
                {
                    double wallMs = (now - prev.TimestampUtc).TotalMilliseconds;
                    if (wallMs > 50)
                    {
                        double cpuMs = (totalCpu - prev.CpuTime).TotalMilliseconds;
                        if (cpuMs >= 0)
                        {
                            cpuPct = Math.Clamp((cpuMs / (wallMs * _logicalProcessors)) * 100.0, 0, 100);
                        }
                        if (ioBytes >= prev.IoBytes)
                        {
                            diskBps = (ioBytes - prev.IoBytes) / (wallMs / 1000.0);
                        }
                    }
                }

                _prevSamples[pid] = new PrevProcSample(totalCpu, ioBytes, now);

                string? exePath = null;
                DateTime? startTime = null;
                try { exePath = p.MainModule?.FileName; } catch { /* protected */ }
                try { startTime = p.StartTime; } catch { /* protected */ }

                result.Add(new ProcessInfoModel(
                    pid, name, status, cpuPct, memBytes, diskBps, threads, exePath, startTime, isCritical));
            }
            catch
            {
                // Process may have exited mid-enumeration
            }
            finally
            {
                p.Dispose();
            }
        }

        // Prune exited PIDs so dictionary never leaks memory
        if (_prevSamples.Count > seenPids.Count + 32)
        {
            var dead = _prevSamples.Keys.Where(k => !seenPids.Contains(k)).ToList();
            foreach (var k in dead) _prevSamples.Remove(k);
        }

        return result;
    }

    public void Dispose()
    {
        _prevSamples.Clear();
    }
}
