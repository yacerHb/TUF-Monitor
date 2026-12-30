using System;
using System.Runtime.InteropServices;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    /// <summary>Mémoire physique via GlobalMemoryStatusEx.</summary>
    public sealed class MemorySampler
    {
        public MemoryMetrics Sample()
        {
            var status = new NativeMethods.MEMORYSTATUSEX();
            status.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            if (!NativeMethods.GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
            {
                return new MemoryMetrics { IsAvailable = false };
            }
            ulong total = status.ullTotalPhys;
            ulong available = Math.Min(status.ullAvailPhys, total);
            ulong used = total - available;
            return new MemoryMetrics
            {
                IsAvailable = true,
                TotalBytes = total,
                AvailableBytes = available,
                UsedBytes = used,
                UsagePercent = (double)used * 100.0 / total
            };
        }

        public static ulong GetTotalPhysicalMemory()
        {
            var status = new NativeMethods.MEMORYSTATUSEX();
            status.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            if (!NativeMethods.GlobalMemoryStatusEx(ref status)) return 0;
            return status.ullTotalPhys;
        }
    }
}
