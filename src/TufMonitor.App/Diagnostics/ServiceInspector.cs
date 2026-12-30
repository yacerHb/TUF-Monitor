using System;
using TufMonitor.Services;
using System.Collections.Generic;
using System.Linq;
using System.ServiceProcess;
using Microsoft.Win32;

namespace TufMonitor.Diagnostics
{
    public sealed class ServiceEntry
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Status { get; set; }
        public string StartMode { get; set; }
        public string Role { get; set; }
        public bool IsAsus { get; set; }
        public bool Running { get; set; }
    }

    /// <summary>Inventaire en lecture seule. TUF Monitor ne démarre, n'arrête et ne désactive aucun service.</summary>
    public static class ServiceInspector
    {
        private static readonly Dictionary<string, string> Roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ArmouryCrateService", L.T("Armoury Crate : profils, RVB, mises à jour ASUS. Inutile à TUF Monitor.") },
            { "ArmouryCrateControlInterface", L.T("Pont matériel d'Armoury Crate.") },
            { "ASUSOptimization", L.T("Touches Fn, profils et rétroéclairage. À conserver si vous utilisez Fn+F5.") },
            { "ASUSSoftwareManager", L.T("Mises à jour des logiciels ASUS.") },
            { "ASUSSystemAnalysis", L.T("Collecte de diagnostics ASUS.") },
            { "ASUSSystemDiagnosis", L.T("Diagnostic matériel MyASUS.") },
            { "ASUSSwitch", L.T("Migration de données ASUS.") },
            { "ASUSLinkNear", L.T("Liaison MyASUS avec le téléphone.") },
            { "ASUSLinkRemote", L.T("Accès distant MyASUS.") },
            { "AsusAppService", L.T("Service de MyASUS.") },
            { "asus", L.T("Mise à jour ASUS (ASUS Update).") },
            { "asusm", L.T("Mise à jour ASUS (ASUS Update).") },
            { "LightingService", L.T("Éclairage Aura Sync.") },
            { "ROG Live Service", L.T("Service de la gamme ROG.") },
            { "GameSDK Service", L.T("Intégration Aura dans les jeux.") },
            { "NVDisplay.ContainerLocalSystem", L.T("Pilote graphique NVIDIA. Nécessaire.") },
            { "WSearch", L.T("Index de recherche Windows. Peut solliciter le disque après de gros changements de fichiers.") },
            { "SysMain", L.T("Préchargement des applications fréquentes.") },
            { "DiagTrack", L.T("Télémétrie Windows.") },
            { "wuauserv", L.T("Windows Update. Nécessaire à la sécurité.") },
            { "WinDefend", L.T("Antivirus Microsoft Defender. Nécessaire à la sécurité.") },
            { "BITS", L.T("Transferts en arrière-plan, dont Windows Update.") },
            { "Spooler", "Impression." },
            { "Audiosrv", L.T("Son de Windows. Nécessaire.") },
            { "WlanSvc", L.T("Wi-Fi. Nécessaire.") },
            { "XblAuthManager", L.T("Connexion Xbox Live.") },
            { "XboxGipSvc", "Accessoires Xbox." },
            { "GamingServices", L.T("Jeux Microsoft Store et Game Pass.") }
        };

        public static bool LooksAsus(string name, string display)
        {
            string text = (name + " " + display).ToLowerInvariant();
            return text.Contains("asus") || text.Contains("armoury") || text.Contains("rog live") || text.Contains("aura ") || name == "LightingService" || name == "GameSDK Service";
        }

        public static string RoleOf(string name, string display)
        {
            string role;
            if (Roles.TryGetValue(name ?? string.Empty, out role)) return role;
            return LooksAsus(name, display) ? L.T("Composant ASUS non répertorié.") : null;
        }

        /// <summary>Services ASUS, puis services connus, puis autres services en cours.</summary>
        public static List<ServiceEntry> Read()
        {
            var result = new List<ServiceEntry>();
            foreach (ServiceController s in ServiceController.GetServices())
                using (s)
                {
                    try
                    {
                        string role = RoleOf(s.ServiceName, s.DisplayName);
                        bool running = s.Status == ServiceControllerStatus.Running;
                        if (role == null && !running) continue;
                        result.Add(new ServiceEntry
                        {
                            Name = s.ServiceName, DisplayName = s.DisplayName, Running = running, Role = role ?? "—", IsAsus = LooksAsus(s.ServiceName, s.DisplayName),
                            Status = running ? L.T("En cours") : s.Status == ServiceControllerStatus.Stopped ? L.T("Arrêté") : s.Status.ToString(), StartMode = StartMode(s.ServiceName)
                        });
                    }
                    catch { /* service supprimé pendant la lecture */ }
                }
            return result.OrderByDescending(s => s.IsAsus).ThenByDescending(s => s.Role != "—").ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static string StartMode(string name)
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name))
            {
                if (key == null) return "—";
                switch (Convert.ToInt32(key.GetValue("Start", -1)))
                {
                    case 2: return Convert.ToInt32(key.GetValue("DelayedAutostart", 0)) == 1 ? L.T("Automatique différé") : L.T("Automatique");
                    case 3: return L.T("Manuel");
                    case 4: return L.T("Désactivé");
                    default: return "—";
                }
            }
        }
    }
}
