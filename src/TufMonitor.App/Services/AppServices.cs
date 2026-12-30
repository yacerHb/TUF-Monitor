using System;
using System.Collections.Generic;
using TufMonitor.Automation;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Remote;

namespace TufMonitor.Services
{
    /// <summary>Services partagés de l'application. Créés à la première utilisation ; aucune écriture matérielle au démarrage.</summary>
    public sealed class AppServices : IDisposable
    {
        private static readonly Lazy<AppServices> Instance = new Lazy<AppServices>(() => new AppServices());
        public static AppServices Current { get { return Instance.Value; } }

        public AsusFirmware Firmware { get; private set; }
        public AsusHardware Asus { get; private set; }
        public ConfigStore Config { get; private set; }
        public GamingService Gaming { get; private set; }
        public IWindowsControlService Windows { get; private set; }
        public RemoteService Remote { get; private set; }
        public AutomationService Automation { get; private set; }
        public SystemSnapshot Latest { get; private set; }

        private readonly SystemAlerts _alerts = new SystemAlerts();
        private readonly Queue<SystemSnapshot> _recent = new Queue<SystemSnapshot>();
        /// <summary>Les 120 dernières mesures, dans l'ordre chronologique.</summary>
        public SystemSnapshot[] Recent() { lock (_recent) return _recent.ToArray(); }

        /// <summary>Titre, texte, catégorie. Levé depuis n'importe quel fil d'exécution.</summary>
        public event Action<string, string, string> Notification;
        public event Action<SystemSnapshot> SnapshotTaken;

        private AppServices()
        {
            Config = new ConfigStore();
            Firmware = new AsusFirmware();
            Asus = new AsusHardware(Firmware);
            Windows = new WindowsControlService();
            Gaming = new GamingService(this);
            Remote = new RemoteService(this);
            Automation = new AutomationService(this);
        }

        /// <summary>Appelé par la boucle de mesure, hors du fil d'interface.</summary>
        public void Publish(SystemSnapshot snapshot)
        {
            Latest = snapshot;
            lock (_recent)
            {
                _recent.Enqueue(snapshot);
                while (_recent.Count > 120) _recent.Dequeue();
            }
            Gaming.OnSnapshot(snapshot);
            try { Automation.OnSnapshot(snapshot); } catch (Exception ex) { AppLog.Error("Automatisation", ex); }
            try { foreach (AlertConfig a in _alerts.Evaluate(Config.Value.Notifications.Alerts.ToArray(), snapshot, BatteryReader.ReadQuick())) Notify(L.T(SystemAlerts.Title(a.Kind)), a.Message ?? L.T(SystemAlerts.DefaultMessage(a.Kind)), "system"); }
            catch (Exception ex) { AppLog.Error("Alertes", ex); }
            Action<SystemSnapshot> handler = SnapshotTaken;
            if (handler != null) handler(snapshot);
        }

        public void Notify(string title, string text, string category)
        {
            AppLog.Info("Notification — " + title + " : " + text);
            NotificationConfig config = Config.Value.Notifications;
            if (!config.Enabled || (config.QuietInGame && category != "alert" && Gaming.State.Game != null)) return;
            Action<string, string, string> handler = Notification;
            if (handler != null) handler(title, text, category);
        }

        public void Dispose()
        {
            Remote.Dispose();
            Gaming.Dispose();
            Firmware.Dispose();
        }
    }
}
