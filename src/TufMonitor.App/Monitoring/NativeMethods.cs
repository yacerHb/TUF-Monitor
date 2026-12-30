using System;
using System.Runtime.InteropServices;
using System.Text;

namespace TufMonitor.Monitoring
{
    /// <summary>Appels Win32 utilisés par les échantillonneurs. Aucun privilège administrateur requis.</summary>
    internal static class NativeMethods
    {
        internal const uint ProcessQueryLimitedInformation = 0x1000;
        internal const uint ProcessVmRead = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        internal struct FILETIME
        {
            public uint LowDateTime;
            public uint HighDateTime;

            public ulong ToUInt64()
            {
                return ((ulong)HighDateTime << 32) | LowDateTime;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PROCESS_MEMORY_COUNTERS
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PROCESSOR_POWER_INFORMATION
        {
            public uint Number;
            public uint MaxMhz;
            public uint CurrentMhz;
            public uint MhzLimit;
            public uint MaxIdleState;
            public uint CurrentIdleState;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GlobalMemoryStatusEx")]
        internal static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

        [DllImport("kernel32.dll")]
        internal static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);

        [DllImport("psapi.dll", SetLastError = true)]
        internal static extern bool EnumProcesses([Out] int[] processIds, uint arraySizeBytes, out uint bytesReturned);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetProcessTimes(IntPtr process, out FILETIME creationTime, out FILETIME exitTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref uint size);

        [DllImport("psapi.dll", SetLastError = true)]
        internal static extern bool GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS counters, uint cb);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CloseHandle(IntPtr handle);

        [DllImport("powrprof.dll")]
        internal static extern uint CallNtPowerInformation(int informationLevel, IntPtr inputBuffer, uint inputBufferLength, IntPtr outputBuffer, uint outputBufferLength);
    }

    internal static class HardwareProbe
    {
        /// <summary>Compte les cœurs physiques via GetLogicalProcessorInformationEx (sans WMI).</summary>
        public static int GetPhysicalCoreCount()
        {
            try
            {
                uint length = 0;
                NativeMethods.GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref length);
                if (length == 0) return 0;
                IntPtr buffer = Marshal.AllocHGlobal((int)length);
                try
                {
                    if (!NativeMethods.GetLogicalProcessorInformationEx(0, buffer, ref length)) return 0;
                    int cores = 0;
                    int offset = 0;
                    while (offset + 8 <= (long)length)
                    {
                        IntPtr entry = new IntPtr(buffer.ToInt64() + offset);
                        int relationship = Marshal.ReadInt32(entry);
                        int size = Marshal.ReadInt32(entry, 4);
                        if (size <= 0) break;
                        if (relationship == 0) cores++;
                        offset += size;
                    }
                    return cores;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                return 0;
            }
        }

        public static ulong GetInstalledMemoryBytes()
        {
            try
            {
                ulong kilobytes;
                if (NativeMethods.GetPhysicallyInstalledSystemMemory(out kilobytes)) return kilobytes * 1024UL;
            }
            catch
            {
            }
            return 0;
        }
    }
}
