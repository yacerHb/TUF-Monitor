using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Gaming
{
    public sealed class GamingState
    {
        public GameEntry Game;
        public DateTime? Since;
        public FrameSnapshot Frames = new FrameSnapshot();
        public string FpsSource;
    }

    /// <summary>
    /// Détection, mesure et profils de jeu, cadencés par la boucle de surveillance existante (aucun minuteur supplémentaire).
    /// Un jeu est reconnu lorsqu'il passe au premier plan ; seul son PID est ensuite suivi.
    /// </summary>
    public sealed class GamingService : IDisposable
    {
        private readonly AppServices _services;
        private readonly PresentRouter _router = new PresentRouter();
        private readonly ThermalAlert _cpuAlert = new ThermalAlert(), _gpuAlert = new ThermalAlert();
        private readonly ProfileSwitcher _profiles = new ProfileSwitcher();
        private readonly object _gate = new object();
        private SessionRecorder _recorder;
        private Process _process;
        private Task _profileQueue = Task.FromResult(0);

        public PresentFeed Feed { get; private set; }
        public SessionStore Sessions { get; private set; }
        public GamingState State { get; private set; }
        public event Action<GameEntry> GameStarted;
        public event Action<GameEntry> GameStopped;

        public GamingService(AppServices services)
        {
            _services = services;
            Feed = new PresentFeed(_router.Add);
            Sessions = new SessionStore();
            State = new GamingState();
        }

        private GamingConfig Config { get { return _services.Config.Value.Gaming; } }

        public void OnSnapshot(SystemSnapshot snapshot)
        {
            lock (_gate)
            {
                try
                {
                    if (_process != null && _process.HasExited) StopSession();
                    if (_process == null && Config.DetectGames) Detect(snapshot);
                    if (_recorder != null)
                    {
                        _recorder.Add(snapshot);
                        string source;
                        FrameSnapshot frames = _router.Read(DateTime.UtcNow.ToFileTimeUtc(), out source);
                        _recorder.SetFrames(frames, source);
                        State = new GamingState { Game = State.Game, Since = State.Since, Frames = frames, FpsSource = source };
                    }
                    if (Config.AlertsEnabled) CheckTemperatures(snapshot);
                }
                catch (Exception ex) { AppLog.Error("Gaming", ex); }
            }
        }

        private void CheckTemperatures(SystemSnapshot s)
        {
            if (_cpuAlert.Evaluate(s.CpuTemperatureC, Config.CpuAlertC, s.Timestamp))
                _services.Notify(L.T("Température CPU élevée"), Formatting.Temperature(s.CpuTemperatureC) + " (seuil " + Config.CpuAlertC + " °C)", "alert");
            if (_gpuAlert.Evaluate(s.Gpu.TemperatureC, Config.GpuAlertC, s.Timestamp))
                _services.Notify(L.T("Température GPU élevée"), Formatting.Temperature(s.Gpu.TemperatureC) + " (seuil " + Config.GpuAlertC + " °C)", "alert");
        }

        private void Detect(SystemSnapshot snapshot)
        {
            if (Config.Games.Count == 0) return;
            int pid = ForegroundProcess.Id();
            if (pid == 0) return;
            GameEntry game = GameLibrary.Match(Config.Games.ToArray(), ForegroundProcess.PathOf(pid));
            if (game == null) return;
            try { _process = Process.GetProcessById(pid); bool exited = _process.HasExited; }
            catch (ArgumentException) { _process = null; return; }
            catch (Win32Exception) { _process = null; return; } // processus protégé : aucune insistance
            _router.Follow(pid);
            Feed.TryStart();
            _recorder = new SessionRecorder(game, snapshot.Timestamp);
            State = new GamingState { Game = game, Since = snapshot.Timestamp };
            AppLog.Info("Jeu détecté : " + game.Name);
            if (game.Profile.HasValue) QueueProfile(() => _profiles.Enter(game.Profile.Value, ReadProfile, ApplyProfile));
            Action<GameEntry> handler = GameStarted;
            if (handler != null) handler(game);
        }

        private int? ReadProfile() { return _services.Asus.Read().Profile; }
        private bool ApplyProfile(int mode)
        {
            return _services.Asus.SetProfile(mode, BatteryReader.ReadQuick().OnAc == true) == AsusChangeResult.Confirmed;
        }

        private void QueueProfile(Func<string> work)
        {
            // En file : la restauration ne peut pas doubler l'application du profil.
            _profileQueue = _profileQueue.ContinueWith(t =>
            {
                try
                {
                    string message = work();
                    if (message != null) _services.Notify(L.T("Profil de jeu"), message, "info");
                }
                catch (Exception ex) { AppLog.Error("Profil de jeu", ex); }
            });
        }

        private void StopSession()
        {
            GameEntry game = State.Game;
            _process.Dispose();
            _process = null;
            _router.Follow(0);
            Feed.Pause();
            if (_recorder != null && _recorder.Session.Minutes >= 1)
            {
                try { Sessions.Add(_recorder.Session); } catch (Exception ex) { AppLog.Error("Session non enregistrée", ex); }
            }
            _recorder = null;
            State = new GamingState();
            QueueProfile(() => _profiles.Leave(ReadProfile, ApplyProfile));
            Action<GameEntry> handler = GameStopped;
            if (handler != null) handler(game);
        }

        public static void Launch(GameEntry game)
        {
            if (!string.IsNullOrEmpty(game.ExePath))
            {
                if (!System.IO.File.Exists(game.ExePath)) throw new System.IO.FileNotFoundException(L.T("Exécutable introuvable."), game.ExePath);
                using (Process.Start(new ProcessStartInfo(game.ExePath) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(game.ExePath) })) { }
                return;
            }
            string uri = game.LaunchUri ?? string.Empty;
            // Seuls les lanceurs connus sont acceptés : config.json ne doit pas permettre d'exécuter une commande arbitraire.
            if (!uri.StartsWith("steam://rungameid/", StringComparison.Ordinal) && !uri.StartsWith("com.epicgames.launcher://apps/", StringComparison.Ordinal))
                throw new InvalidOperationException(L.T("Méthode de lancement inconnue."));
            using (Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_process != null) StopSession();
                Feed.Dispose();
            }
            try { _profileQueue.Wait(3000); } catch { }
        }
    }

    internal static class ForegroundProcess
    {
        public static int Id()
        {
            uint pid;
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return 0;
            GetWindowThreadProcessId(window, out pid);
            return (int)pid;
        }

        public static string PathOf(int pid)
        {
            IntPtr handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var name = new StringBuilder(1024);
                uint length = (uint)name.Capacity;
                return NativeMethods.QueryFullProcessImageName(handle, 0, name, ref length) ? name.ToString() : null;
            }
            finally { NativeMethods.CloseHandle(handle); }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    }
}
