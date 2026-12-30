using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TufMonitor.Automation;
using TufMonitor.Gaming;

namespace TufMonitor.Services
{
    /// <summary>Configuration complète, enregistrée dans config.json. Les valeurs hors limites sont ramenées à une valeur sûre.</summary>
    public sealed class AppConfig
    {
        public GamingConfig Gaming { get; set; }
        public RemoteConfig Remote { get; set; }
        public AutomationConfig Automation { get; set; }
        public AppearanceConfig Appearance { get; set; }
        public NotificationConfig Notifications { get; set; }

        public AppConfig()
        {
            Gaming = new GamingConfig();
            Remote = new RemoteConfig();
            Automation = new AutomationConfig();
            Appearance = new AppearanceConfig();
            Notifications = new NotificationConfig();
        }

        public AppConfig Normalize()
        {
            Gaming = (Gaming ?? new GamingConfig()).Normalize();
            Remote = (Remote ?? new RemoteConfig()).Normalize();
            Automation = (Automation ?? new AutomationConfig()).Normalize();
            Appearance = (Appearance ?? new AppearanceConfig()).Normalize();
            Notifications = (Notifications ?? new NotificationConfig()).Normalize();
            return this;
        }
    }

    public sealed class RemoteApp { public string Id { get; set; } public string Name { get; set; } public string Path { get; set; } }

    /// <summary>Contrôle distant : désactivé par défaut. Les clés des téléphones sont stockées à part, dans devices.json.</summary>
    public sealed class RemoteConfig
    {
        public const int DefaultPort = 8765;
        public bool Enabled { get; set; }
        public int Port { get; set; }
        public bool AllowPower { get; set; }
        public List<RemoteApp> Apps { get; set; }

        public RemoteConfig() { Port = DefaultPort; AllowPower = true; Apps = new List<RemoteApp>(); }

        public RemoteConfig Normalize()
        {
            if (Port < 1024 || Port > 65535) Port = DefaultPort;
            Apps = Apps ?? new List<RemoteApp>();
            Apps.RemoveAll(a => a == null || string.IsNullOrWhiteSpace(a.Name) || string.IsNullOrWhiteSpace(a.Path));
            return this;
        }
    }

    public sealed class GamingConfig
    {
        public bool DetectGames { get; set; }
        public bool ShowOverlay { get; set; }
        public string OverlayCorner { get; set; }
        public int OverlayOpacity { get; set; }
        public bool AlertsEnabled { get; set; }
        public int CpuAlertC { get; set; }
        public int GpuAlertC { get; set; }
        public List<GameEntry> Games { get; set; }

        public GamingConfig()
        {
            DetectGames = true;
            ShowOverlay = true;
            OverlayCorner = "TopLeft";
            OverlayOpacity = 88;
            AlertsEnabled = true;
            CpuAlertC = 92;
            GpuAlertC = 85;
            Games = new List<GameEntry>();
        }

        public GamingConfig Normalize()
        {
            if (Array.IndexOf(new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }, OverlayCorner) < 0) OverlayCorner = "TopLeft";
            OverlayOpacity = Math.Max(30, Math.Min(100, OverlayOpacity));
            CpuAlertC = Math.Max(60, Math.Min(105, CpuAlertC));
            GpuAlertC = Math.Max(60, Math.Min(100, GpuAlertC));
            Games = Games ?? new List<GameEntry>();
            Games.RemoveAll(g => g == null || string.IsNullOrWhiteSpace(g.Name));
            return this;
        }
    }

    public sealed class WidgetConfig { public string Kind { get; set; } public double Left { get; set; } public double Top { get; set; } }

    public sealed class AppearanceConfig
    {
        public static readonly string[] AllCards = { "cpu", "ram", "gpu", "disk", "battery" };
        public static readonly string[] WidgetKinds = { "cpu", "gpu", "ram", "battery", "fps" };
        public string Theme { get; set; }
        /// <summary>Couleur « #RRGGBB », ou vide pour celle du thème.</summary>
        public string Accent { get; set; }
        public string Language { get; set; }
        public List<string> Cards { get; set; }
        public bool ShowCharts { get; set; }
        public bool TrayIcon { get; set; }
        public bool CloseToTray { get; set; }
        public bool CompactTopmost { get; set; }
        public bool WeeklyUpdateCheck { get; set; }
        public DateTime LastUpdateCheck { get; set; }
        public List<WidgetConfig> Widgets { get; set; }

        public AppearanceConfig() { Theme = "dark"; Language = "fr"; Cards = new List<string> { "cpu", "ram", "gpu", "disk" }; ShowCharts = true; TrayIcon = true; CompactTopmost = true; Widgets = new List<WidgetConfig>(); }

        public AppearanceConfig Normalize()
        {
            int rgb;
            if (Array.IndexOf(ThemePalette.Themes, Theme) < 0) Theme = "dark";
            if (!ThemePalette.TryParse(Accent, out rgb)) Accent = null;
            if (Language != "en") Language = "fr";
            Cards = (Cards ?? new List<string>()).Where(c => Array.IndexOf(AllCards, c) >= 0).Distinct().ToList();
            if (Cards.Count == 0) Cards.Add("cpu");
            Widgets = (Widgets ?? new List<WidgetConfig>()).Where(w => w != null && Array.IndexOf(WidgetKinds, w.Kind) >= 0).GroupBy(w => w.Kind).Select(g => g.First()).ToList();
            return this;
        }
    }

    public sealed class AlertConfig
    {
        /// <summary>BatteryLow, BatteryHigh, RamHigh ou DiskFull.</summary>
        public string Kind { get; set; }
        public bool Enabled { get; set; }
        public int Threshold { get; set; }
        public string Message { get; set; }
    }

    public sealed class NotificationConfig
    {
        public bool Enabled { get; set; }
        /// <summary>Pendant une partie, seules les alertes de température passent.</summary>
        public bool QuietInGame { get; set; }
        public int Seconds { get; set; }
        public List<AlertConfig> Alerts { get; set; }

        public NotificationConfig() { Enabled = true; QuietInGame = true; Seconds = 6; Alerts = new List<AlertConfig>(); }

        public static List<AlertConfig> Defaults()
        {
            return new List<AlertConfig>
            {
                new AlertConfig { Kind = "BatteryLow", Enabled = true, Threshold = 20 }, new AlertConfig { Kind = "BatteryHigh", Threshold = 80 },
                new AlertConfig { Kind = "RamHigh", Threshold = 92 }, new AlertConfig { Kind = "DiskFull", Enabled = true, Threshold = 95 }
            };
        }

        public NotificationConfig Normalize()
        {
            Seconds = Math.Max(3, Math.Min(20, Seconds));
            Alerts = Alerts ?? new List<AlertConfig>();
            foreach (AlertConfig d in Defaults()) if (Alerts.All(a => a == null || a.Kind != d.Kind)) Alerts.Add(d);
            Alerts.RemoveAll(a => a == null || Defaults().All(d => d.Kind != a.Kind));
            foreach (AlertConfig a in Alerts) { a.Threshold = Math.Max(1, Math.Min(100, a.Threshold)); if (a.Message != null && a.Message.Length > 120) a.Message = a.Message.Substring(0, 120); }
            return this;
        }
    }

    public sealed class ConfigStore
    {
        /// <summary>
        /// Lit un export. Le contrôle distant est toujours désactivé après import et les appareils associés ne sont jamais exportés.
        /// Retourne le nombre de programmes que le fichier permettrait de lancer, pour confirmation.
        /// </summary>
        public static AppConfig ReadImport(string json, out int programs)
        {
            AppConfig config = JsonStore.Deserialize<AppConfig>(json);
            if (config == null) throw new InvalidDataException("Fichier vide.");
            config.Normalize();
            config.Remote.Enabled = false;
            programs = config.Remote.Apps.Count + config.Gaming.Games.Count(g => !string.IsNullOrEmpty(g.ExePath));
            return config;
        }

        public void Replace(AppConfig config) { Value = config; Save(); }

        private readonly object _gate = new object();
        private readonly string _path;
        public AppConfig Value { get; private set; }
        public event Action Changed;

        /// <summary>Dossier des données : %LOCALAPPDATA%\TUFMonitor.</summary>
        public static string DataFolder { get { return Folder.Value; } }
        public static bool Portable { get { return File.Exists(Marker(ProgramFolder)); } }
        private static readonly Lazy<string> Folder = new Lazy<string>(() => ResolveFolder(ProgramFolder));
        private static string ProgramFolder { get { return Path.GetDirectoryName(typeof(ConfigStore).Assembly.Location); } }
        private static string Marker(string program) { return Path.Combine(program, "portable.txt"); }

        /// <summary>Un fichier portable.txt à côté de l'exécutable place les données dans son sous-dossier « data ».</summary>
        public static string ResolveFolder(string program)
        {
            if (File.Exists(Marker(program)))
            {
                string data = Path.Combine(program, "data");
                try { Directory.CreateDirectory(data); return data; } catch { /* support protégé en écriture : dossier habituel */ }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsStore.DefaultFolderName);
        }

        public ConfigStore(string path = null)
        {
            _path = path ?? Path.Combine(DataFolder, "config.json");
            Value = JsonStore.Load<AppConfig>(_path).Normalize();
        }

        public void Save()
        {
            lock (_gate)
            {
                Value.Normalize();
                try { JsonStore.Save(_path, Value); }
                catch (Exception ex) { AppLog.Error("Configuration non enregistrée", ex); }
            }
            Action handler = Changed;
            if (handler != null) handler();
        }
    }
}
