using System;
using TufMonitor.Services;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TufMonitor.Monitoring
{
    /// <summary>
    /// Accès au périphérique \\.\ATKACPI créé par le pilote ASUS System Control Interface.
    /// Même interface que Armoury Crate et G-Helper ; ne demande pas de droits administrateur.
    /// Seules les méthodes DSTS (lecture) et DEVS (écriture) sont utilisées.
    /// </summary>
    public sealed class AsusAcpi : IAsusFirmware, IDisposable
    {
        private const string DevicePath = @"\\.\ATKACPI";
        private const uint ControlCode = 0x0022240C;
        private const uint MethodRead = 0x53545344;   // "DSTS"
        private const uint MethodWrite = 0x53564544;  // "DEVS"
        private readonly SafeFileHandle _handle;

        private AsusAcpi(SafeFileHandle handle) { _handle = handle; }

        public static AsusAcpi TryOpen(out string reason)
        {
            reason = null;
            try
            {
                SafeFileHandle handle = CreateFile(DevicePath, 0xC0000000u, 3u, IntPtr.Zero, 3u, 0x80u, IntPtr.Zero);
                if (!handle.IsInvalid) return new AsusAcpi(handle);
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                reason = error == 2 ? L.T("pilote ASUS System Control Interface absent") : new Win32Exception(error).Message;
            }
            catch (Exception ex) { reason = ex.Message; }
            return null;
        }

        /// <summary>En-tête (méthode, longueur des arguments) suivi des arguments (identifiant, valeur).</summary>
        public static byte[] BuildRequest(uint method, uint device, uint value)
        {
            var buffer = new byte[16];
            BitConverter.GetBytes(method).CopyTo(buffer, 0);
            BitConverter.GetBytes(8u).CopyTo(buffer, 4);
            BitConverter.GetBytes(device).CopyTo(buffer, 8);
            BitConverter.GetBytes(value).CopyTo(buffer, 12);
            return buffer;
        }

        private uint? Call(uint method, uint device, uint value)
        {
            if (_handle.IsInvalid || _handle.IsClosed) return null;
            byte[] input = BuildRequest(method, device, value);
            var output = new byte[16];
            uint returned;
            if (!DeviceIoControl(_handle, ControlCode, input, (uint)input.Length, output, (uint)output.Length, out returned, IntPtr.Zero)) return null;
            return returned >= 4 ? (uint?)BitConverter.ToUInt32(output, 0) : null;
        }

        public uint? Read(uint device) { return Call(MethodRead, device, 0); }
        public bool Write(uint device, uint value) { return Call(MethodWrite, device, value) == 1u; }
        public void Dispose() { _handle.Dispose(); }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, uint inputSize, byte[] output, uint outputSize, out uint returned, IntPtr overlapped);
    }

    /// <summary>Choisit ATKACPI, puis WMI. Les appels sont sérialisés : le firmware ne doit pas être sollicité en parallèle.</summary>
    public sealed class AsusFirmware : IAsusFirmware, IDisposable
    {
        private readonly object _gate = new object();
        private readonly AsusAcpi _acpi;
        private readonly IAsusFirmware _inner;
        public string Transport { get; private set; }
        public bool IsNative { get { return _acpi != null; } }

        public AsusFirmware()
        {
            string reason;
            _acpi = AsusAcpi.TryOpen(out reason);
            _inner = _acpi ?? (IAsusFirmware)new AsusWmi();
            Transport = _acpi != null ? L.T("ATKACPI (pilote ASUS)") : "WMI (repli : " + reason + ")";
        }

        public uint? Read(uint device) { lock (_gate) return _inner.Read(device); }
        public bool Write(uint device, uint value) { lock (_gate) return _inner.Write(device, value); }
        public void Dispose() { lock (_gate) if (_acpi != null) _acpi.Dispose(); }
    }
}
