using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TufMonitor.Monitoring
{
    public sealed class BatteryDetails
    {
        public uint? DesignMwh, FullMwh, RemainingMwh, CycleCount, VoltageMv;
        /// <summary>Puissance signée en mW : positive en charge, négative en décharge.</summary>
        public int? RateMw;
        public string Chemistry;
    }

    /// <summary>Lecture directe du pilote de batterie Windows (IOCTL_BATTERY_*), sans WMI ni élévation.</summary>
    public static class BatteryDevice
    {
        private static Guid _batteryClass = new Guid("72631E54-78A4-11D0-BCF7-00AA00B7B32A");
        private const uint QueryTag = 0x294040, QueryInformation = 0x294044, QueryStatus = 0x29404C;
        private const uint Unknown = 0xFFFFFFFF;
        private const uint RelativeCapacity = 0x40000000;

        public static BatteryDetails TryRead()
        {
            try
            {
                List<BatteryDetails> all = ReadAll();
                // Plusieurs batteries : ne pas additionner ni choisir au hasard.
                return all.Count == 1 ? all[0] : null;
            }
            catch { return null; }
        }

        /// <summary>Décode BATTERY_INFORMATION. Les capacités relatives (%) ne sont pas des mWh et sont refusées.</summary>
        public static BatteryDetails DecodeInformation(byte[] info)
        {
            var details = new BatteryDetails();
            if (info == null || info.Length < 36) return details;
            uint capabilities = BitConverter.ToUInt32(info, 0);
            details.Chemistry = System.Text.Encoding.ASCII.GetString(info, 8, 4).TrimEnd('\0', ' ');
            uint cycles = BitConverter.ToUInt32(info, 32);
            if (cycles > 0 && cycles < 100000) details.CycleCount = cycles;
            if ((capabilities & RelativeCapacity) != 0) return details;
            details.DesignMwh = Known(BitConverter.ToUInt32(info, 12));
            details.FullMwh = Known(BitConverter.ToUInt32(info, 16));
            return details;
        }

        public static void DecodeStatus(BatteryDetails details, byte[] status)
        {
            if (status == null || status.Length < 16) return;
            if (details.FullMwh.HasValue) details.RemainingMwh = Known(BitConverter.ToUInt32(status, 4));
            details.VoltageMv = Known(BitConverter.ToUInt32(status, 8));
            int rate = BitConverter.ToInt32(status, 12);
            if (rate != int.MinValue && Math.Abs((long)rate) < 500000) details.RateMw = rate;
        }

        private static uint? Known(uint value) { return value == 0 || value == Unknown ? (uint?)null : value; }

        private static List<BatteryDetails> ReadAll()
        {
            var result = new List<BatteryDetails>();
            IntPtr set = SetupDiGetClassDevs(ref _batteryClass, IntPtr.Zero, IntPtr.Zero, 0x12); // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1)) return result;
            try
            {
                for (uint index = 0; index < 8; index++)
                {
                    var data = new InterfaceData { Size = (uint)Marshal.SizeOf(typeof(InterfaceData)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref _batteryClass, index, ref data)) break;
                    string path = GetPath(set, ref data);
                    BatteryDetails details = path == null ? null : ReadOne(path);
                    if (details != null) result.Add(details);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return result;
        }

        private static string GetPath(IntPtr set, ref InterfaceData data)
        {
            uint required;
            SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
            if (required == 0 || required > 4096) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                Marshal.WriteInt32(buffer, 8); // cbSize de SP_DEVICE_INTERFACE_DETAIL_DATA_W en x64
                return SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, required, out required, IntPtr.Zero)
                    ? Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + 4)) : null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static BatteryDetails ReadOne(string path)
        {
            using (SafeFileHandle handle = CreateFile(path, 0xC0000000u, 3u, IntPtr.Zero, 3u, 0x80u, IntPtr.Zero))
            {
                if (handle.IsInvalid) return null;
                var tag = new byte[4];
                uint returned;
                if (!DeviceIoControl(handle, QueryTag, new byte[4], 4, tag, 4, out returned, IntPtr.Zero) || BitConverter.ToUInt32(tag, 0) == 0) return null;
                var query = new byte[12]; // étiquette, niveau 0 = BatteryInformation, débit
                tag.CopyTo(query, 0);
                var info = new byte[36];
                if (!DeviceIoControl(handle, QueryInformation, query, 12, info, 36, out returned, IntPtr.Zero)) return null;
                BatteryDetails details = DecodeInformation(info);
                var wait = new byte[20];
                tag.CopyTo(wait, 0);
                var status = new byte[16];
                if (DeviceIoControl(handle, QueryStatus, wait, 20, status, 16, out returned, IntPtr.Zero)) DecodeStatus(details, status);
                return details;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData { public uint Size; public Guid Class; public uint Flags; public IntPtr Reserved; }

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref InterfaceData data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, uint size, out uint required, IntPtr info);
        [DllImport("setupapi.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);
    }
}
