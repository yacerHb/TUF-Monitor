using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    /// <summary>Liste des processus et deltas CPU via API Win32. Les processus protégés sont ignorés silencieusement.</summary>
    public sealed class ProcessSampler
    {
        private struct ProcessKey : IEquatable<ProcessKey>
        {
            public int Pid;
            public long Creation;

            public bool Equals(ProcessKey other) { return Pid == other.Pid && Creation == other.Creation; }
            public override bool Equals(object obj) { return obj is ProcessKey && Equals((ProcessKey)obj); }
            public override int GetHashCode() { unchecked { return (Pid * 397) ^ Creation.GetHashCode(); } }
        }

        private sealed class CpuState
        {
            public ulong CpuTime100ns;
        }

        private readonly Dictionary<ProcessKey, CpuState> _states = new Dictionary<ProcessKey, CpuState>();
        private readonly int _logicalProcessors;
        private long _lastTimestamp;
        private bool _hasLastTimestamp;

        private PdhQuery _gpu;
        private bool _gpuTried;

        private Dictionary<int, double> SampleGpu()
        {
            if (!_gpuTried)
            {
                _gpuTried = true;
                _gpu = PdhQuery.TryOpen();
                if (_gpu != null && !_gpu.TryAddCounter("gpu", "\\GPU Engine(*)\\Utilization Percentage")) { _gpu.Dispose(); _gpu = null; }
            }
            List<KeyValuePair<string, double>> values;
            return _gpu != null && _gpu.Collect() && _gpu.TryGetValues("gpu", out values) ? GpuProcessAggregator.ByProcess(values) : null;
        }

        public ProcessSampler()
        {
            _logicalProcessors = Math.Max(1, Environment.ProcessorCount);
        }

        public IReadOnlyList<ProcessSample> Sample()
        {
            var result = new List<ProcessSample>(256);
            long now = Stopwatch.GetTimestamp();
            double elapsedSeconds = 0.0;
            bool hasDelta = _hasLastTimestamp && now > _lastTimestamp;
            if (hasDelta) elapsedSeconds = (double)(now - _lastTimestamp) / Stopwatch.Frequency;
            _lastTimestamp = now;
            _hasLastTimestamp = true;

            int[] pids = new int[2048];
            uint needed;
            if (!NativeMethods.EnumProcesses(pids, (uint)(pids.Length * sizeof(int)), out needed)) return result;
            if (needed >= (uint)(pids.Length * sizeof(int)))
            {
                pids = new int[8192];
                if (!NativeMethods.EnumProcesses(pids, (uint)(pids.Length * sizeof(int)), out needed)) return result;
            }
            int count = (int)Math.Min((uint)pids.Length, needed / (uint)sizeof(int));
            var nextStates = new Dictionary<ProcessKey, CpuState>(_states.Count + 16);

            for (int i = 0; i < count; i++)
            {
                int pid = pids[i];
                if (pid <= 0) continue;
                IntPtr handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation | NativeMethods.ProcessVmRead, false, pid);
                if (handle == IntPtr.Zero) continue;
                try
                {
                    NativeMethods.FILETIME creation, exit, kernel, user;
                    if (!NativeMethods.GetProcessTimes(handle, out creation, out exit, out kernel, out user)) continue;

                    var memory = new NativeMethods.PROCESS_MEMORY_COUNTERS();
                    memory.cb = (uint)Marshal.SizeOf(typeof(NativeMethods.PROCESS_MEMORY_COUNTERS));
                    if (!NativeMethods.GetProcessMemoryInfo(handle, ref memory, memory.cb)) continue;

                    var nameBuilder = new StringBuilder(1024);
                    uint nameLength = (uint)nameBuilder.Capacity;
                    if (!NativeMethods.QueryFullProcessImageName(handle, 0, nameBuilder, ref nameLength)) continue;
                    string name = Path.GetFileName(nameBuilder.ToString());
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    ulong cpuTime = kernel.ToUInt64() + user.ToUInt64();
                    var key = new ProcessKey { Pid = pid, Creation = unchecked((long)creation.ToUInt64()) };
                    double? cpuPercent = null;
                    CpuState previous;
                    if (hasDelta && _states.TryGetValue(key, out previous))
                    {
                        cpuPercent = ProcessCpuCalculator.Compute(previous.CpuTime100ns, cpuTime, elapsedSeconds, _logicalProcessors);
                    }
                    nextStates[key] = new CpuState { CpuTime100ns = cpuTime };
                    result.Add(new ProcessSample
                    {
                        Pid = pid,
                        Name = name,
                        CpuPercent = cpuPercent,
                        WorkingSetBytes = memory.WorkingSetSize.ToUInt64(),
                        PrivateBytes = memory.PagefileUsage.ToUInt64()
                    });
                }
                catch
                {
                    // Processus terminé ou accès refusé : ignoré pour ce cycle.
                }
                finally
                {
                    NativeMethods.CloseHandle(handle);
                }
            }

            Dictionary<int, double> gpu = SampleGpu();
            if (gpu != null)
                foreach (ProcessSample p in result) { double value; p.GpuPercent = gpu.TryGetValue(p.Pid, out value) ? value : 0.0; }

            _states.Clear();
            foreach (var pair in nextStates) _states[pair.Key] = pair.Value;
            return result;
        }
    }
}
