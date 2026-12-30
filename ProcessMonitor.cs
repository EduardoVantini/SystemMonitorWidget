using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace SystemMonitorWidget
{
    public record ProcUsage(string Name, double Value);

    public sealed class ProcessSnapshot
    {
        public IReadOnlyList<ProcUsage> TopCpu { get; init; } = Array.Empty<ProcUsage>();
        public IReadOnlyList<ProcUsage> TopMem { get; init; } = Array.Empty<ProcUsage>();
        public double? WslMemGB { get; init; }
    }

    public sealed class ProcessMonitor
    {
        private static readonly int Cpus = Environment.ProcessorCount;
        private Dictionary<int, TimeSpan> _lastCpu = new();
        private DateTime _lastSample = DateTime.MinValue;

        // CPU em % da máquina inteira; RAM em bytes (working set) somada por nome de processo.
        public ProcessSnapshot Sample(int top)
        {
            var now = DateTime.UtcNow;
            double elapsedMs = _lastSample == DateTime.MinValue ? 0 : (now - _lastSample).TotalMilliseconds;

            var cpuByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var memByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var current = new Dictionary<int, TimeSpan>();
            double wslBytes = 0;
            bool wslFound = false;

            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id == 0) continue;

                    string name;
                    try { name = p.ProcessName; } catch { continue; }

                    try
                    {
                        long ws = p.WorkingSet64;
                        memByName[name] = memByName.GetValueOrDefault(name) + ws;
                        if (name.Equals("vmmemWSL", StringComparison.OrdinalIgnoreCase))
                        {
                            wslBytes += ws;
                            wslFound = true;
                        }
                    }
                    catch { }

                    try
                    {
                        var t = p.TotalProcessorTime;
                        current[p.Id] = t;
                        if (elapsedMs > 0 && _lastCpu.TryGetValue(p.Id, out var prev))
                        {
                            double d = (t - prev).TotalMilliseconds;
                            if (d > 0) cpuByName[name] = cpuByName.GetValueOrDefault(name) + d;
                        }
                    }
                    catch { }
                }
            }

            _lastCpu = current;
            _lastSample = now;

            var topCpu = elapsedMs > 0
                ? cpuByName.Select(kv => new ProcUsage(kv.Key, kv.Value / (elapsedMs * Cpus) * 100))
                           .Where(u => u.Value >= 0.1)
                           .OrderByDescending(u => u.Value).Take(top).ToList()
                : new List<ProcUsage>();

            var topMem = memByName.Select(kv => new ProcUsage(kv.Key, kv.Value))
                                  .OrderByDescending(u => u.Value).Take(top).ToList();

            return new ProcessSnapshot
            {
                TopCpu = topCpu,
                TopMem = topMem,
                WslMemGB = wslFound ? wslBytes / (1024d * 1024 * 1024) : null
            };
        }
    }
}
