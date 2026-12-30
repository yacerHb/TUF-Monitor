using System;
using System.Runtime.InteropServices;

namespace TufMonitor.Monitoring
{
    /// <summary>Charge CPU globale par différence de temps noyau/utilisateur (GetSystemTimes).</summary>
    public sealed class CpuSampler
    {
        private CpuTimes _previous;
        private bool _hasPrevious;

        /// <summary>Vrai si le dernier appel à GetSystemTimes a réussi (permet de distinguer « en attente » de « indisponible »).</summary>
        public bool LastCallSucceeded { get; private set; }

        public double? Sample()
        {
            NativeMethods.FILETIME idle, kernel, user;
            if (!NativeMethods.GetSystemTimes(out idle, out kernel, out user))
            {
                LastCallSucceeded = false;
                return null;
            }
            LastCallSucceeded = true;
            var current = new CpuTimes(idle.ToUInt64(), kernel.ToUInt64(), user.ToUInt64());
            double? result = null;
            if (_hasPrevious) result = CpuUsageCalculator.Compute(_previous, current);
            _previous = current;
            _hasPrevious = true;
            return result;
        }

        /// <summary>Fréquence moyenne courante en MHz (CallNtPowerInformation), ou null si indisponible.</summary>
        public static double? SampleFrequencyMhz()
        {
            try
            {
                int count = Environment.ProcessorCount;
                if (count <= 0) return null;
                int size = Marshal.SizeOf(typeof(NativeMethods.PROCESSOR_POWER_INFORMATION));
                int totalBytes = size * count;
                IntPtr buffer = Marshal.AllocHGlobal(totalBytes);
                try
                {
                    // InformationLevel 11 = ProcessorInformation
                    uint status = NativeMethods.CallNtPowerInformation(11, IntPtr.Zero, 0, buffer, (uint)totalBytes);
                    if (status != 0) return null;
                    double sum = 0;
                    int valid = 0;
                    for (int i = 0; i < count; i++)
                    {
                        var info = (NativeMethods.PROCESSOR_POWER_INFORMATION)Marshal.PtrToStructure(
                            new IntPtr(buffer.ToInt64() + i * size), typeof(NativeMethods.PROCESSOR_POWER_INFORMATION));
                        if (info.CurrentMhz > 0 && info.CurrentMhz < 10000)
                        {
                            sum += info.CurrentMhz;
                            valid++;
                        }
                    }
                    return valid > 0 ? (double?)(sum / valid) : null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
