using System;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Monitoring;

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
        public SystemSnapshot Latest { get; private set; }

        /// <summary>Titre, texte, catégorie. Levé depuis n'importe quel fil d'exécution.</summary>
        public event Action<string, string, string> Notification;
        public event Action<SystemSnapshot> SnapshotTaken;

        private AppServices()
        {
            Config = new ConfigStore();
            Firmware = new AsusFirmware();
            Asus = new AsusHardware(Firmware);
            Gaming = new GamingService(this);
        }

        /// <summary>Appelé par la boucle de mesure, hors du fil d'interface.</summary>
        public void Publish(SystemSnapshot snapshot)
        {
            Latest = snapshot;
            Gaming.OnSnapshot(snapshot);
            Action<SystemSnapshot> handler = SnapshotTaken;
            if (handler != null) handler(snapshot);
        }

        public void Notify(string title, string text, string category)
        {
            AppLog.Info("Notification — " + title + " : " + text);
            Action<string, string, string> handler = Notification;
            if (handler != null) handler(title, text, category);
        }

        public void Dispose()
        {
            Gaming.Dispose();
            Firmware.Dispose();
        }
    }
}
