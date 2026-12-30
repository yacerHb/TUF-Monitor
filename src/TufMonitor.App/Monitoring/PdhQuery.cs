using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TufMonitor.Monitoring
{
    /// <summary>Petit wrapper PDH (compteurs de performance Windows), sans dépendance managée.</summary>
    internal sealed class PdhQuery : IDisposable
    {
        private const uint PdhFmtDouble = 0x00000200;
        private const uint PdhFmtNoCap100 = 0x00008000;
        private const uint PdhMoreData = 0x800007D2;
        private const int ItemStrideX64 = 24;      // PDH_FMT_COUNTERVALUE_ITEM_W sur x64
        private const int ValueOffsetX64 = 16;     // CStatus (4) + padding (4) + double (8)

        private IntPtr _query = IntPtr.Zero;
        private readonly Dictionary<string, IntPtr> _counters = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        private bool _disposed;

        private PdhQuery(IntPtr query)
        {
            _query = query;
        }

        public static PdhQuery TryOpen()
        {
            if (IntPtr.Size != 8) return null; // TUF Monitor est compilé en x64
            try
            {
                IntPtr query;
                uint status = PdhOpenQueryW(null, IntPtr.Zero, out query);
                if (status != 0 || query == IntPtr.Zero) return null;
                return new PdhQuery(query);
            }
            catch
            {
                return null;
            }
        }

        public bool TryAddCounter(string key, string path)
        {
            if (_disposed || _query == IntPtr.Zero) return false;
            try
            {
                IntPtr counter;
                uint status = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out counter);
                if (status != 0 || counter == IntPtr.Zero) return false;
                _counters[key] = counter;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool Collect()
        {
            if (_disposed || _query == IntPtr.Zero) return false;
            try { return PdhCollectQueryData(_query) == 0; }
            catch { return false; }
        }

        /// <summary>Lit toutes les instances valides d’un compteur (sélection vide si erreur ou absence de données).</summary>
        public bool TryGetValues(string key, out List<KeyValuePair<string, double>> values, bool allowAbove100 = false)
        {
            values = new List<KeyValuePair<string, double>>();
            if (_disposed) return false;
            IntPtr counter;
            if (!_counters.TryGetValue(key, out counter)) return false;
            uint format = allowAbove100 ? PdhFmtDouble | PdhFmtNoCap100 : PdhFmtDouble;
            try
            {
                uint size = 0;
                uint count = 0;
                uint status = PdhGetFormattedCounterArrayW(counter, format, ref size, ref count, IntPtr.Zero);
                if (status != PdhMoreData || size == 0) return false;
                IntPtr buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    status = PdhGetFormattedCounterArrayW(counter, format, ref size, ref count, buffer);
                    if (status != 0) return false;
                    for (uint i = 0; i < count; i++)
                    {
                        IntPtr item = new IntPtr(buffer.ToInt64() + (long)i * ItemStrideX64);
                        int cstatus = Marshal.ReadInt32(item, IntPtr.Size);
                        if (cstatus != 0 && cstatus != 1) continue; // VALID_DATA ou NEW_DATA uniquement
                        IntPtr namePtr = Marshal.ReadIntPtr(item);
                        string name = namePtr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUni(namePtr) ?? string.Empty);
                        long bits = Marshal.ReadInt64(item, ValueOffsetX64);
                        double value = BitConverter.Int64BitsToDouble(bits);
                        if (double.IsNaN(value) || double.IsInfinity(value)) continue;
                        values.Add(new KeyValuePair<string, double>(name, value));
                    }
                    return values.Count > 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _counters.Clear();
            if (_query != IntPtr.Zero)
            {
                try { PdhCloseQuery(_query); } catch { }
                _query = IntPtr.Zero;
            }
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);
    }
}
