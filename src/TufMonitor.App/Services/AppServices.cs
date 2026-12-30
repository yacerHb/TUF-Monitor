using System;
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

        private AppServices()
        {
            Firmware = new AsusFirmware();
            Asus = new AsusHardware(Firmware);
        }

        public void Dispose() { Firmware.Dispose(); }
    }
}
