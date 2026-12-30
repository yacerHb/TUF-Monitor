using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace TufMonitor.Gaming
{
    /// <summary>
    /// Mesure des images par ETW (suivi d'événements Windows), le principe de PresentMon. Rien n'est injecté dans le jeu :
    /// Windows signale chaque appel Present. La session demande des droits administrateur
    /// ou l'appartenance au groupe « Utilisateurs du journal de performances ».
    /// </summary>
    public sealed class PresentTracer : IDisposable
    {
        public const int AccessDenied = 5;
        private const string SessionName = "TUFMonitor-Present";
        private static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        private static readonly Guid D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        private static readonly Guid DxgKrnl = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        private static readonly int DxgiKey = FirstInt(Dxgi), D3D9Key = FirstInt(D3D9), KernelKey = FirstInt(DxgKrnl);

        private readonly Action<PresentEvent> _sink;
        private readonly RecordCallback _callback; // référence conservée : le noyau l'appelle depuis ProcessTrace
        private ulong _session, _trace;
        private Thread _thread;
        private bool _disposed;

        private PresentTracer(Action<PresentEvent> sink) { _sink = sink; _callback = OnRecord; }

        private static int FirstInt(Guid g) { return BitConverter.ToInt32(g.ToByteArray(), 0); }

        /// <summary>Démarre la session ou lève Win32Exception (code 5 si les droits manquent).</summary>
        public static PresentTracer Start(Action<PresentEvent> sink)
        {
            var tracer = new PresentTracer(sink);
            try { tracer.Open(); return tracer; }
            catch { tracer.Dispose(); throw; }
        }

        private static IntPtr Properties()
        {
            const int size = 120;
            int total = size + 2 * 256;
            IntPtr p = Marshal.AllocHGlobal(total);
            for (int i = 0; i < total; i += 4) Marshal.WriteInt32(p, i, 0);
            Marshal.WriteInt32(p, 0, total);
            Marshal.WriteInt32(p, 40, 1);        // horloge QPC
            Marshal.WriteInt32(p, 44, 0x20000);  // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);       // tampons de 64 Ko
            Marshal.WriteInt32(p, 52, 4);
            Marshal.WriteInt32(p, 56, 24);
            Marshal.WriteInt32(p, 64, 0x100);    // temps réel, aucun fichier écrit
            Marshal.WriteInt32(p, 68, 1);        // vidage chaque seconde
            Marshal.WriteInt32(p, 116, size);    // position du nom
            return p;
        }

        private void Open()
        {
            IntPtr properties = Properties();
            try
            {
                int rc = StartTrace(out _session, SessionName, properties);
                if (rc == 183) // session restée ouverte après un arrêt brutal
                {
                    ControlTrace(0, SessionName, properties, 1);
                    Marshal.FreeHGlobal(properties);
                    properties = Properties();
                    rc = StartTrace(out _session, SessionName, properties);
                }
                if (rc != 0) { _session = 0; throw new Win32Exception(rc); }
            }
            finally { Marshal.FreeHGlobal(properties); }

            int enabled = 0;
            if (Enable(Dxgi, 0x2, 42, 55) == 0) enabled++;
            if (Enable(D3D9, 0x2, 1) == 0) enabled++;
            if (Enable(DxgKrnl, 0x8000000, 184) == 0) enabled++;
            if (enabled == 0) throw new Win32Exception(1, "Aucune source d'images n'a pu être activée.");

            IntPtr log = Marshal.AllocHGlobal(448), name = Marshal.StringToHGlobalUni(SessionName);
            try
            {
                for (int i = 0; i < 448; i += 4) Marshal.WriteInt32(log, i, 0);
                Marshal.WriteIntPtr(log, 8, name);
                Marshal.WriteInt32(log, 28, 0x10000100); // temps réel + EVENT_RECORD
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(_callback));
                _trace = OpenTrace(log);
                if (_trace == ulong.MaxValue) { _trace = 0; throw new Win32Exception(Marshal.GetLastWin32Error()); }
            }
            finally { Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(log); }

            _thread = new Thread(() => ProcessTrace(new[] { _trace }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "ETW Present" };
            _thread.Start();
        }

        private int Enable(Guid provider, ulong keyword, params ushort[] ids)
        {
            // Filtre par identifiant : seuls les événements Present traversent le noyau.
            IntPtr filter = Marshal.AllocHGlobal(4 + ids.Length * 2), descriptor = Marshal.AllocHGlobal(16), parameters = Marshal.AllocHGlobal(48);
            try
            {
                Marshal.WriteByte(filter, 0, 1);
                Marshal.WriteByte(filter, 1, 0);
                Marshal.WriteInt16(filter, 2, (short)ids.Length);
                for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(filter, 4 + i * 2, (short)ids[i]);
                Marshal.WriteInt64(descriptor, 0, filter.ToInt64());
                Marshal.WriteInt32(descriptor, 8, 4 + ids.Length * 2);
                Marshal.WriteInt32(descriptor, 12, unchecked((int)0x80000200));
                for (int i = 0; i < 48; i += 4) Marshal.WriteInt32(parameters, i, 0);
                Marshal.WriteInt32(parameters, 0, 2);
                Marshal.WriteIntPtr(parameters, 32, descriptor);
                Marshal.WriteInt32(parameters, 40, 1);
                return EnableTraceEx2(_session, ref provider, 1, 5, keyword, 0, 0, parameters);
            }
            finally { Marshal.FreeHGlobal(parameters); Marshal.FreeHGlobal(descriptor); Marshal.FreeHGlobal(filter); }
        }

        private void OnRecord(IntPtr record)
        {
            try
            {
                int provider = Marshal.ReadInt32(record, 24);
                var e = new PresentEvent { Pid = Marshal.ReadInt32(record, 12), Timestamp = Marshal.ReadInt64(record, 16) };
                if (provider == DxgiKey || provider == D3D9Key)
                {
                    e.Source = provider == DxgiKey ? PresentSource.Dxgi : PresentSource.D3D9;
                    int length = (ushort)Marshal.ReadInt16(record, 86);
                    IntPtr data = Marshal.ReadIntPtr(record, 96);
                    if (length >= 12 && data != IntPtr.Zero)
                    {
                        e.SwapChain = unchecked((ulong)Marshal.ReadInt64(data));
                        // DXGI_PRESENT_TEST ne produit aucune image.
                        if (provider == DxgiKey && (Marshal.ReadInt32(data, 8) & 1) != 0) return;
                    }
                }
                else if (provider == KernelKey) e.Source = PresentSource.Kernel;
                else return;
                _sink(e);
            }
            catch { /* une exception ne doit jamais remonter dans ProcessTrace */ }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_session != 0)
            {
                IntPtr properties = Properties();
                try { ControlTrace(_session, null, properties, 1); } finally { Marshal.FreeHGlobal(properties); }
                _session = 0;
            }
            if (_trace != 0) { CloseTrace(_trace); _trace = 0; }
            if (_thread != null && _thread != Thread.CurrentThread) _thread.Join(3000);
            GC.KeepAlive(_callback);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void RecordCallback(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW")]
        private static extern int StartTrace(out ulong handle, string name, IntPtr properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW")]
        private static extern int ControlTrace(ulong handle, string name, IntPtr properties, uint control);
        [DllImport("advapi32.dll")]
        private static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenTraceW")]
        private static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")]
        private static extern int ProcessTrace([In] ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")]
        private static extern int CloseTrace(ulong handle);
    }
}
