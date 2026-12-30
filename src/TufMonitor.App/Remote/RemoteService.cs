using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Remote
{
    /// <summary>Relie l'API distante aux services de l'application. Mêmes règles que l'interface du PC.</summary>
    public sealed class AppRemoteBackend : IRemoteBackend
    {
        private readonly AppServices _services;
        private readonly object _gate = new object();
        private DateTime _slowAt = DateTime.MinValue;
        private AudioState _audio;
        private BrightnessState _brightness;
        private AsusState _asus;

        public AppRemoteBackend(AppServices services) { _services = services; }

        /// <summary>WMI et le firmware sont lents : lecture au plus toutes les 5 s, et seulement si un téléphone interroge le PC.</summary>
        private void RefreshSlow()
        {
            if (DateTime.UtcNow - _slowAt < TimeSpan.FromSeconds(5)) return;
            _audio = _services.Windows.ReadAudio();
            _brightness = _services.Windows.ReadBrightness();
            _asus = _services.Asus.Read();
            _slowAt = DateTime.UtcNow;
        }

        public RemoteStatus Status()
        {
            lock (_gate)
            {
                RefreshSlow();
                SystemSnapshot s = _services.Latest ?? new SystemSnapshot();
                BatteryState battery = BatteryReader.ReadQuick();
                GamingState gaming = _services.Gaming.State;
                RemoteConfig config = _services.Config.Value.Remote;
                VolumeMetrics volume = s.Disk.Volumes.FirstOrDefault();
                return new RemoteStatus
                {
                    pc = Environment.MachineName,
                    cpu = s.Cpu.UsagePercent, cpuTemp = s.CpuTemperatureC,
                    gpu = s.Gpu.UsagePercent, gpuTemp = s.Gpu.TemperatureC,
                    ram = s.Memory.IsAvailable ? (double?)s.Memory.UsagePercent : null,
                    ramUsed = s.Memory.IsAvailable ? (double?)s.Memory.UsedBytes / 1073741824.0 : null,
                    ramTotal = s.Memory.IsAvailable ? (double?)s.Memory.TotalBytes / 1073741824.0 : null,
                    disk = s.Disk.ActivePercent, diskUsed = volume == null ? (double?)null : volume.UsedPercent,
                    battery = battery.Percent, ac = battery.OnAc, charging = battery.Charging,
                    volume = _audio.Volume, muted = _audio.Muted, brightness = _brightness.Percent,
                    profile = _asus.Profile, keyboard = _asus.Keyboard,
                    game = gaming.Game == null ? null : gaming.Game.Name, fps = gaming.Frames.Fps,
                    power = config.AllowPower,
                    apps = BuiltIn().Concat(config.Apps.ToArray().Select(a => new RemoteItem { id = a.Id, name = a.Name })).ToList(),
                    games = _services.Config.Value.Gaming.Games.ToArray().OrderBy(g => g.Name).Select(g => new RemoteItem { id = g.Id, name = g.Name }).ToList(),
                    scenes = _services.Config.Value.Automation.Scenes.ToArray().Select(x => new RemoteItem { id = x.Id, name = L.T(x.Name) }).ToList()
                };
            }
        }

        private static IEnumerable<RemoteItem> BuiltIn()
        {
            yield return new RemoteItem { id = "builtin:Chrome", name = "Chrome" };
            yield return new RemoteItem { id = "builtin:Explorer", name = L.T("Explorateur") };
            yield return new RemoteItem { id = "builtin:Calculator", name = L.T("Calculatrice") };
            yield return new RemoteItem { id = "builtin:Notepad", name = L.T("Bloc-notes") };
        }

        public RemoteSeries History()
        {
            SystemSnapshot[] recent = _services.Recent();
            Func<double?, double?> round = v => v.HasValue ? (double?)Math.Round(v.Value, 1) : null;
            return new RemoteSeries
            {
                cpu = recent.Select(s => round(s.Cpu.UsagePercent)).ToList(),
                gpu = recent.Select(s => round(s.Gpu.UsagePercent)).ToList(),
                ram = recent.Select(s => s.Memory.IsAvailable ? round(s.Memory.UsagePercent) : null).ToList(),
                cpuTemp = recent.Select(s => round(s.CpuTemperatureC)).ToList(),
                gpuTemp = recent.Select(s => round(s.Gpu.TemperatureC)).ToList(),
                seconds = recent.Length < 2 ? 0 : (int)(recent[recent.Length - 1].Timestamp - recent[0].Timestamp).TotalSeconds
            };
        }

        public static int Number(string value, int minimum, int maximum)
        {
            int n;
            if (!int.TryParse(value, out n) || n < minimum || n > maximum) throw new ArgumentException(L.T("Valeur hors limites."));
            return n;
        }

        public string Execute(string action, string value)
        {
            lock (_gate)
            {
                _slowAt = DateTime.MinValue; // l'état affiché sur le téléphone sera relu
                switch (action)
                {
                    case "volume": _services.Windows.SetVolume(Number(value, 0, 100)); return "Volume : " + value + " %";
                    case "mute": _services.Windows.SetMute(Number(value, 0, 1) == 1); return value == "1" ? "Son coupé" : "Son rétabli";
                    case "brightness": _services.Windows.SetBrightness(Number(value, 5, 100)); return "Luminosité : " + value + " %";
                    case "media":
                        _services.Windows.SendMedia(value == "previous" ? MediaAction.Previous : value == "next" ? MediaAction.Next : MediaAction.PlayPause);
                        return L.T("Commande multimédia envoyée");
                    case "profile": return Asus(_services.Asus.SetProfile(Number(value, 0, 2), BatteryReader.ReadQuick().OnAc == true), "Profil appliqué", value == "1" ? "Turbo exige le secteur." : null);
                    case "keyboard": return Asus(_services.Asus.SetKeyboard(Number(value, 0, 3)), "Clavier réglé", null);
                    case "scene": return _services.Automation.RunScene(value).Result;
                    case "app": return LaunchApp(value);
                    case "game":
                        GameEntry game = _services.Config.Value.Gaming.Games.FirstOrDefault(g => g.Id == value);
                        if (game == null) throw new ArgumentException(L.T("Jeu inconnu."));
                        GamingService.Launch(game);
                        return L.T("Lancement : ") + game.Name;
                    case "power":
                        PowerAction power;
                        if (!Enum.TryParse(value, true, out power) || !Enum.IsDefined(typeof(PowerAction), power)) throw new ArgumentException(L.T("Action inconnue."));
                        if (!_services.Config.Value.Remote.AllowPower) throw new InvalidOperationException(L.T("Alimentation désactivée sur le PC."));
                        // Confirmation déjà vérifiée par RemoteApi (deux requêtes signées).
                        // Exécution différée : la réponse doit atteindre le téléphone avant la mise en veille.
                        System.Threading.Tasks.Task.Delay(800).ContinueWith(t =>
                        {
                            try { ControlPolicy.TryRequestPower(_services.Windows, power, true); }
                            catch (Exception ex) { AppLog.Error("Alimentation à distance", ex); _services.Notify(L.T("Alimentation"), ex.Message, "alert"); }
                        });
                        return L.T("Demande transmise : ") + value;
                    default: throw new ArgumentException(L.T("Commande inconnue."));
                }
            }
        }

        private static string Asus(AsusChangeResult result, string success, string refused)
        {
            if (result == AsusChangeResult.Confirmed) return success;
            throw new InvalidOperationException(result == AsusChangeResult.Unsupported ? L.T("Fonction non exposée par le firmware.")
                : result == AsusChangeResult.Refused ? refused ?? L.T("Refusé par le firmware.") : L.T("Envoyé, mais non confirmé par le firmware."));
        }

        private string LaunchApp(string id)
        {
            LocalApp builtIn;
            if (id != null && id.StartsWith("builtin:", StringComparison.Ordinal) && Enum.TryParse(id.Substring(8), out builtIn))
            {
                _services.Windows.Launch(builtIn);
                return L.T("Ouverture demandée");
            }
            // Le téléphone n'envoie qu'un identifiant : le chemin vient toujours de la configuration du PC.
            RemoteApp app = _services.Config.Value.Remote.Apps.FirstOrDefault(a => a.Id == id);
            if (app == null) throw new ArgumentException(L.T("Application inconnue."));
            if (!File.Exists(app.Path)) throw new FileNotFoundException(L.T("Application introuvable sur le PC."));
            using (Process.Start(new ProcessStartInfo(app.Path) { UseShellExecute = true })) { }
            return L.T("Ouverture : ") + app.Name;
        }
    }

    public sealed class RemoteService : IDisposable
    {
        private readonly AppServices _services;
        private readonly object _gate = new object();
        private readonly Queue<string> _activity = new Queue<string>();
        private HttpServer _server;
        public DeviceStore Devices { get; private set; }
        public RemoteSecurity Security { get; private set; }
        public string LastError { get; private set; }
        public event Action Updated;

        public RemoteService(AppServices services)
        {
            _services = services;
            Devices = new DeviceStore();
            Security = new RemoteSecurity(Devices);
        }

        public bool Running { get { return _server != null; } }
        public int Port { get { return _server == null ? 0 : _server.Port; } }
        public string[] Activity() { lock (_activity) return _activity.Reverse().ToArray(); }

        public static bool HostAllowed(string host, int port)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string suffix = ":" + port;
            string name = host.EndsWith(suffix, StringComparison.Ordinal) ? host.Substring(0, host.Length - suffix.Length) : host;
            IPAddress ip;
            if (IPAddress.TryParse(name, out ip)) return IPAddress.IsLoopback(ip) || LocalNetwork.Addresses().Contains(ip);
            string machine = Environment.MachineName;
            return name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name.Equals(machine, StringComparison.OrdinalIgnoreCase) || name.Equals(machine + ".local", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Aligne l'état du serveur sur la configuration.</summary>
        public void Apply()
        {
            lock (_gate)
            {
                RemoteConfig config = _services.Config.Value.Remote;
                if (_server != null && (!config.Enabled || _server.Port != config.Port)) { _server.Dispose(); _server = null; Security.CancelPairing(); }
                LastError = null;
                if (config.Enabled && _server == null)
                {
                    try
                    {
                        int port = config.Port;
                        var api = new RemoteApi(Security, new AppRemoteBackend(_services), host => HostAllowed(host, port));
                        api.Activity += Log;
                        _server = new HttpServer(IPAddress.Any, port, LocalNetwork.IsAllowedPeer, api.Handle);
                        Log("Serveur local démarré sur le port " + port);
                    }
                    catch (SocketException ex)
                    {
                        LastError = ex.SocketErrorCode == SocketError.AddressAlreadyInUse || ex.SocketErrorCode == SocketError.AccessDenied
                            ? L.T("Le port ") + config.Port + L.T(" est déjà utilisé. Choisissez-en un autre.") : ex.Message;
                        AppLog.Error("Serveur local", ex);
                    }
                }
            }
            Raise();
        }

        private void Log(string text)
        {
            lock (_activity)
            {
                _activity.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "  " + text);
                while (_activity.Count > 40) _activity.Dequeue();
            }
            Raise();
        }

        private void Raise() { Action handler = Updated; if (handler != null) handler(); }

        /// <summary>Adresses à ouvrir sur le téléphone : IP d'abord, puis nom .local, stable si l'IP change.</summary>
        public List<string> Urls()
        {
            var urls = LocalNetwork.Addresses().Select(a => "http://" + a + ":" + Port + "/").ToList();
            urls.Add("http://" + Environment.MachineName.ToLowerInvariant() + ".local:" + Port + "/");
            return urls;
        }

        public void Dispose() { lock (_gate) if (_server != null) { _server.Dispose(); _server = null; } }
    }
}
