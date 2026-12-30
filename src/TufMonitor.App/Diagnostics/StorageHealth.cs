using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TufMonitor.Diagnostics
{
    public sealed class DriveHealth
    {
        public int Index;
        public string Model, Bus, WindowsStatus;
        public bool NvmeLogAvailable;
        public int? TemperatureC, PercentageUsed, AvailableSpare, SpareThreshold;
        public byte? CriticalWarning;
        public double? WrittenTb, ReadTb;
        public ulong? PowerOnHours, PowerCycles, UnsafeShutdowns, MediaErrors;
        /// <summary>Durée de vie restante selon le constructeur ; peut atteindre 0 alors que le disque fonctionne encore.</summary>
        public int? RemainingLife { get { return PercentageUsed.HasValue ? (int?)Math.Max(0, 100 - PercentageUsed.Value) : null; } }
    }

    /// <summary>Lecture du journal SMART NVMe par IOCTL_STORAGE_QUERY_PROPERTY. Aucune écriture sur le disque.</summary>
    public static class StorageHealth
    {
        private const uint QueryProperty = 0x002D1400;

        public static void DecodeNvme(DriveHealth d, byte[] log)
        {
            if (log == null || log.Length < 192) return;
            int kelvin = log[1] | log[2] << 8;
            if (kelvin == 0 && log[3] == 0 && log[5] == 0) return; // journal vide : non exposé
            d.NvmeLogAvailable = true;
            d.CriticalWarning = log[0];
            if (kelvin > 253 && kelvin < 403) d.TemperatureC = kelvin - 273;
            d.AvailableSpare = log[3];
            d.SpareThreshold = log[4];
            d.PercentageUsed = log[5];
            d.ReadTb = BitConverter.ToUInt64(log, 32) * 512000.0 / 1e12;
            d.WrittenTb = BitConverter.ToUInt64(log, 48) * 512000.0 / 1e12;
            d.PowerCycles = BitConverter.ToUInt64(log, 112);
            d.PowerOnHours = BitConverter.ToUInt64(log, 128);
            d.UnsafeShutdowns = BitConverter.ToUInt64(log, 144);
            d.MediaErrors = BitConverter.ToUInt64(log, 160);
        }

        public static List<DriveHealth> Read()
        {
            var drives = new List<DriveHealth>();
            Dictionary<int, string> windows = WindowsStatus();
            for (int i = 0; i < 8; i++)
            {
                try
                {
                    // Accès 0 : interrogation seule, permise sans droits administrateur.
                    using (SafeFileHandle handle = CreateFile(@"\\.\PhysicalDrive" + i, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (handle.IsInvalid) continue;
                        var d = new DriveHealth { Index = i };
                        ReadDescriptor(handle, d);
                        ReadNvme(handle, d);
                        string status;
                        if (windows.TryGetValue(i, out status)) d.WindowsStatus = status;
                        drives.Add(d);
                    }
                }
                catch { }
            }
            return drives;
        }

        private static void ReadDescriptor(SafeFileHandle handle, DriveHealth d)
        {
            var output = new byte[1024];
            uint returned;
            if (!DeviceIoControl(handle, QueryProperty, new byte[12], 12, output, (uint)output.Length, out returned, IntPtr.Zero) || returned < 32) return;
            string vendor = Text(output, BitConverter.ToInt32(output, 12)), product = Text(output, BitConverter.ToInt32(output, 16));
            d.Model = (vendor + " " + product).Trim();
            int bus = BitConverter.ToInt32(output, 28);
            d.Bus = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 8 ? "RAID" : bus == 10 ? "SAS" : "Autre";
        }

        private static string Text(byte[] data, int offset)
        {
            if (offset <= 0 || offset >= data.Length) return string.Empty;
            int end = offset;
            while (end < data.Length && data[end] != 0) end++;
            return Encoding.ASCII.GetString(data, offset, end - offset).Trim();
        }

        private static void ReadNvme(SafeFileHandle handle, DriveHealth d)
        {
            const int header = 8, specific = 40, length = 512;
            var buffer = new byte[header + specific + length];
            // StorageDeviceProtocolSpecificProperty, protocole NVMe, page de journal 2 (santé)
            int[] fields = { 50, 0, 3, 2, 2, 0, specific, length };
            for (int i = 0; i < fields.Length; i++) BitConverter.GetBytes(fields[i]).CopyTo(buffer, i * 4);
            var output = new byte[buffer.Length];
            uint returned;
            if (!DeviceIoControl(handle, QueryProperty, buffer, (uint)buffer.Length, output, (uint)output.Length, out returned, IntPtr.Zero)) return;
            int offset = header + BitConverter.ToInt32(output, header + 16);
            if (offset < header + specific || offset + length > output.Length) return;
            var log = new byte[length];
            Array.Copy(output, offset, log, 0, length);
            DecodeNvme(d, log);
        }

        private static Dictionary<int, string> WindowsStatus()
        {
            var result = new Dictionary<int, string>();
            try
            {
                using (var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, HealthStatus FROM MSFT_PhysicalDisk", new EnumerationOptions { Timeout = TimeSpan.FromSeconds(5) }))
                using (ManagementObjectCollection items = search.Get())
                    foreach (ManagementObject item in items)
                        using (item)
                        {
                            int id;
                            if (!int.TryParse(Convert.ToString(item["DeviceId"]), out id) || item["HealthStatus"] == null) continue;
                            int health = Convert.ToInt32(item["HealthStatus"]);
                            result[id] = health == 0 ? "Sain" : health == 1 ? "Avertissement" : health == 2 ? "Défaillant" : "Inconnu";
                        }
            }
            catch { }
            return result;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);
    }
}
