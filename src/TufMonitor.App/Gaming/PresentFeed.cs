using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using TufMonitor.Services;

namespace TufMonitor.Gaming
{
    public enum FeedState { Stopped, Running, NeedsElevation, WaitingForHelper, Failed }

    /// <summary>
    /// Fournit les événements Present. Essaie d'abord dans l'application ; si Windows refuse, un processus auxiliaire élevé
    /// (le même exécutable, lancé sur demande de l'utilisateur) transmet les horodatages par un canal nommé.
    /// L'auxiliaire n'accepte aucune commande et s'arrête avec l'application.
    /// </summary>
    public sealed class PresentFeed : IDisposable
    {
        public const string HelperArgument = "--present-helper";
        private const int RecordSize = 21;
        private readonly Action<PresentEvent> _sink;
        private readonly object _gate = new object();
        private PresentTracer _tracer;
        private NamedPipeServerStream _pipe;
        public FeedState State { get; private set; }
        public string Message { get; private set; }

        public PresentFeed(Action<PresentEvent> sink) { _sink = sink; Message = L.T("Mesure des FPS arrêtée."); }

        private void Set(FeedState state, string message) { State = state; Message = message; }

        public void TryStart()
        {
            lock (_gate)
            {
                if (State == FeedState.Running || State == FeedState.WaitingForHelper) return;
                try
                {
                    _tracer = PresentTracer.Start(_sink);
                    Set(FeedState.Running, L.T("Mesure des FPS active (ETW, sans injection)."));
                }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode == PresentTracer.AccessDenied)
                        Set(FeedState.NeedsElevation, L.T("Windows réserve la mesure des FPS aux administrateurs. Une autorisation est nécessaire."));
                    else { Set(FeedState.Failed, "Mesure des FPS indisponible : " + ex.Message); AppLog.Error("ETW", ex); }
                }
                catch (Exception ex) { Set(FeedState.Failed, "Mesure des FPS indisponible : " + ex.Message); AppLog.Error("ETW", ex); }
            }
        }

        /// <summary>Demande l'élévation Windows (UAC). À n'appeler que sur action explicite de l'utilisateur.</summary>
        public void StartElevated()
        {
            lock (_gate)
            {
                if (State == FeedState.Running || State == FeedState.WaitingForHelper) return;
                string name = "TUFMonitor-" + Guid.NewGuid().ToString("N");
                _pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                try
                {
                    string exe = typeof(PresentFeed).Assembly.Location;
                    Process.Start(new ProcessStartInfo(exe, HelperArgument + " " + name + " " + Process.GetCurrentProcess().Id) { UseShellExecute = true, Verb = "runas" });
                    Set(FeedState.WaitingForHelper, L.T("Connexion au module de mesure…"));
                    NamedPipeServerStream pipe = _pipe;
                    new Thread(() => ReadPipe(pipe)) { IsBackground = true, Name = "FPS pipe" }.Start();
                }
                catch (Exception ex)
                {
                    _pipe.Dispose();
                    _pipe = null;
                    Set(FeedState.NeedsElevation, ex is Win32Exception ? L.T("Autorisation refusée : les FPS restent indisponibles.") : ex.Message);
                }
            }
        }

        private void ReadPipe(NamedPipeServerStream pipe)
        {
            try
            {
                IAsyncResult wait = pipe.BeginWaitForConnection(null, null);
                if (!wait.AsyncWaitHandle.WaitOne(20000)) throw new TimeoutException(L.T("le module de mesure ne répond pas"));
                pipe.EndWaitForConnection(wait);
                Set(FeedState.Running, L.T("Mesure des FPS active (module autorisé, sans injection)."));
                using (var reader = new BinaryReader(pipe))
                    while (true) _sink(ReadRecord(reader));
            }
            catch (Exception ex)
            {
                if (State != FeedState.Stopped) Set(FeedState.NeedsElevation, ex is EndOfStreamException ? L.T("Module de mesure arrêté.") : L.T("Mesure des FPS interrompue : ") + ex.Message);
            }
            finally { pipe.Dispose(); }
        }

        public static void WriteRecord(BinaryWriter writer, PresentEvent e)
        {
            writer.Write(e.Pid); writer.Write(e.Timestamp); writer.Write((byte)e.Source); writer.Write(e.SwapChain);
        }

        public static PresentEvent ReadRecord(BinaryReader reader)
        {
            return new PresentEvent { Pid = reader.ReadInt32(), Timestamp = reader.ReadInt64(), Source = (PresentSource)reader.ReadByte(), SwapChain = reader.ReadUInt64() };
        }

        /// <summary>Point d'entrée du processus auxiliaire élevé.</summary>
        public static int RunHelper(string pipeName, int parentPid)
        {
            if (!pipeName.StartsWith("TUFMonitor-", StringComparison.Ordinal)) return 2;
            using (Process parent = Process.GetProcessById(parentPid))
            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out))
            using (var stop = new ManualResetEvent(false))
            {
                pipe.Connect(10000);
                var writer = new BinaryWriter(new BufferedStream(pipe, RecordSize * 64));
                object gate = new object();
                using (PresentTracer.Start(e =>
                {
                    try { lock (gate) WriteRecord(writer, e); }
                    catch { stop.Set(); }
                }))
                {
                    while (!stop.WaitOne(250))
                    {
                        if (parent.HasExited) break;
                        try { lock (gate) writer.Flush(); } catch { break; }
                    }
                }
            }
            return 0;
        }

        /// <summary>Fin de partie : arrête la session locale, mais garde l'auxiliaire pour ne pas redemander l'autorisation.</summary>
        public void Pause()
        {
            if (_tracer != null) Stop();
        }

        public void Stop()
        {
            lock (_gate)
            {
                Set(FeedState.Stopped, L.T("Mesure des FPS arrêtée."));
                if (_tracer != null) { _tracer.Dispose(); _tracer = null; }
                if (_pipe != null) { _pipe.Dispose(); _pipe = null; }
            }
        }

        public void Dispose() { Stop(); }
    }
}
