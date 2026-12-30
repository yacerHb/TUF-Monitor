using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using TufMonitor.Gaming;

namespace TufMonitor.Tests
{
    /// <summary>Rend une vraie swap chain Direct3D 11 (WARP) à cadence connue et compare avec la mesure ETW.</summary>
    public sealed class PresentIntegrationTests
    {
        [Test]
        public void Etw_MeasuresRealDirect3DPresents()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            var router = new PresentRouter();
            router.Follow(Process.GetCurrentProcess().Id);
            PresentTracer tracer;
            try { tracer = PresentTracer.Start(router.Add); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == PresentTracer.AccessDenied) { throw new SkipException("Droits ETW absents."); }

            using (tracer)
            using (var chain = SwapChain.Create())
            {
                Thread.Sleep(500);
                var watch = Stopwatch.StartNew();
                const int frames = 300;
                for (int i = 0; i < frames; i++) { chain.Present(); Thread.Sleep(8); }
                double real = frames / watch.Elapsed.TotalSeconds;
                Thread.Sleep(2500); // livraison groupée des événements
                string source;
                FrameSnapshot s = router.Read(DateTime.UtcNow.ToFileTimeUtc(), out source);
                Console.WriteLine("  MESURE  réel " + real.ToString("F1") + " FPS · ETW " + (s.AverageFps ?? 0).ToString("F1") + " FPS · " + s.Frames + "/" + frames + " images · " + source);
                Assert.Equal("DXGI", source);
                Assert.InRange(s.Frames, frames - 3, frames + 3);
                Assert.InRange(s.AverageFps.Value, real * 0.95, real * 1.05);
            }
        }

        [Test]
        public void HelperProcess_StreamsPresentsOverPipeAndStops()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            string name = "TUFMonitor-" + Guid.NewGuid().ToString("N");
            int self = Process.GetCurrentProcess().Id, received = 0;
            using (var pipe = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.In, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous))
            using (Process helper = Process.Start(new ProcessStartInfo(typeof(PresentFeed).Assembly.Location, PresentFeed.HelperArgument + " " + name + " " + self) { UseShellExecute = false }))
            {
                IAsyncResult wait = pipe.BeginWaitForConnection(null, null);
                if (!wait.AsyncWaitHandle.WaitOne(15000)) { try { helper.Kill(); } catch { } throw new Exception("Le module ne s'est pas connecté."); }
                pipe.EndWaitForConnection(wait);
                var reader = new Thread(() =>
                {
                    try { using (var r = new System.IO.BinaryReader(pipe)) while (true) if (PresentFeed.ReadRecord(r).Pid == self) Interlocked.Increment(ref received); }
                    catch { }
                }) { IsBackground = true };
                reader.Start();
                Thread.Sleep(1000);
                if (helper.HasExited) throw new SkipException("Droits ETW absents.");
                using (var chain = SwapChain.Create()) for (int i = 0; i < 100; i++) { chain.Present(); Thread.Sleep(10); }
                Thread.Sleep(2500);
                Console.WriteLine("  MESURE  module auxiliaire : " + received + " événements reçus pour 100 images");
                Assert.True(received >= 98, "Événements reçus : " + received);
                pipe.Dispose(); // l'application se ferme : le module doit s'arrêter seul
                Assert.True(helper.WaitForExit(8000), "Le module auxiliaire ne s'arrête pas.");
            }
        }

        private sealed class SwapChain : IDisposable
        {
            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int PresentCall(IntPtr self, uint interval, uint flags);
            private IntPtr _chain, _device, _context, _window;
            private PresentCall _present;

            public static SwapChain Create()
            {
                var s = new SwapChain { _window = CreateWindowEx(0, "STATIC", "tuf", 0, 0, 0, 64, 64, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) };
                IntPtr d = Marshal.AllocHGlobal(72);
                for (int i = 0; i < 72; i += 4) Marshal.WriteInt32(d, i, 0);
                Marshal.WriteInt32(d, 0, 64); Marshal.WriteInt32(d, 4, 64); Marshal.WriteInt32(d, 16, 28);
                Marshal.WriteInt32(d, 28, 1); Marshal.WriteInt32(d, 36, 0x20); Marshal.WriteInt32(d, 40, 1);
                Marshal.WriteIntPtr(d, 48, s._window); Marshal.WriteInt32(d, 56, 1);
                int level, hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 5, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, d, out s._chain, out s._device, out level, out s._context);
                Marshal.FreeHGlobal(d);
                if (hr != 0) throw new SkipException("Direct3D 11 WARP indisponible (0x" + hr.ToString("X8") + ").");
                IntPtr table = Marshal.ReadIntPtr(s._chain);
                s._present = (PresentCall)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, 8 * IntPtr.Size), typeof(PresentCall));
                return s;
            }

            public void Present() { Marshal.ThrowExceptionForHR(_present(_chain, 0, 0)); }

            public void Dispose()
            {
                foreach (IntPtr p in new[] { _chain, _context, _device }) if (p != IntPtr.Zero) Marshal.Release(p);
                DestroyWindow(_window);
            }

            [DllImport("d3d11.dll")]
            private static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, uint levelCount, uint sdk, IntPtr desc, out IntPtr chain, out IntPtr device, out int level, out IntPtr context);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
            [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        }
    }
}
