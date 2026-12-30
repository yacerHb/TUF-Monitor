using System;
using System.Collections.Generic;
using System.IO;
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

        public AppConfig()
        {
            Gaming = new GamingConfig();
            Remote = new RemoteConfig();
            Automation = new AutomationConfig();
        }

        public AppConfig Normalize()
        {
            Gaming = (Gaming ?? new GamingConfig()).Normalize();
            Remote = (Remote ?? new RemoteConfig()).Normalize();
            Automation = (Automation ?? new AutomationConfig()).Normalize();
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

    public sealed class ConfigStore
    {
        private readonly object _gate = new object();
        private readonly string _path;
        public AppConfig Value { get; private set; }
        public event Action Changed;

        /// <summary>Dossier des données : %LOCALAPPDATA%\TUFMonitor.</summary>
        public static string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsStore.DefaultFolderName); }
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
