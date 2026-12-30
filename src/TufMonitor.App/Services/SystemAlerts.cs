using System;
using System.Collections.Generic;
using System.Linq;
using TufMonitor.Models;
using TufMonitor.Monitoring;

namespace TufMonitor.Services
{
    /// <summary>Alertes à seuil réglable : au franchissement, puis au plus une fois par demi-heure et par type.</summary>
    public sealed class SystemAlerts
    {
        public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(30);
        private readonly Dictionary<string, bool> _active = new Dictionary<string, bool>();
        private readonly Dictionary<string, DateTime> _last = new Dictionary<string, DateTime>();

        public static bool? IsReached(AlertConfig a, SystemSnapshot s, BatteryState b)
        {
            switch (a.Kind)
            {
                case "BatteryLow": return b.Percent.HasValue && b.OnAc.HasValue ? (bool?)(b.OnAc == false && b.Percent <= a.Threshold) : null;
                case "BatteryHigh": return b.Percent.HasValue && b.OnAc.HasValue ? (bool?)(b.OnAc == true && b.Percent >= a.Threshold) : null;
                case "RamHigh": return s.Memory.IsAvailable ? (bool?)(s.Memory.UsagePercent >= a.Threshold) : null;
                case "DiskFull": return s.Disk.Volumes.Count > 0 ? (bool?)s.Disk.Volumes.Any(v => v.UsedPercent >= a.Threshold) : null;
                default: return null;
            }
        }

        public List<AlertConfig> Evaluate(IEnumerable<AlertConfig> alerts, SystemSnapshot s, BatteryState b)
        {
            var due = new List<AlertConfig>();
            foreach (AlertConfig a in alerts.Where(a => a.Enabled))
            {
                bool? reached = IsReached(a, s, b);
                if (!reached.HasValue) continue;
                bool before;
                _active.TryGetValue(a.Kind, out before);
                _active[a.Kind] = reached.Value;
                DateTime last;
                if (!reached.Value || before || (_last.TryGetValue(a.Kind, out last) && s.Timestamp - last < Cooldown)) continue;
                _last[a.Kind] = s.Timestamp;
                due.Add(a);
            }
            return due;
        }

        public static string Title(string kind)
        {
            switch (kind)
            {
                case "BatteryLow": return "Batterie faible";
                case "BatteryHigh": return "Batterie suffisamment chargée";
                case "RamHigh": return "Mémoire presque pleine";
                default: return "Disque presque plein";
            }
        }

        public static string DefaultMessage(string kind)
        {
            switch (kind)
            {
                case "BatteryLow": return "Branchez le chargeur.";
                case "BatteryHigh": return "Débrancher le chargeur ralentit l'usure.";
                case "RamHigh": return "Fermez une application inutilisée.";
                default: return "Libérez de l'espace sur le disque.";
            }
        }
    }

    /// <summary>Lancement avec Windows : clé Run de l'utilisateur, visible et modifiable dans le Gestionnaire des tâches.</summary>
    public static class AutoStart
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "TUF Monitor";
        public const string Argument = "--tray";

        public static bool Enabled
        {
            get
            {
                var entry = Diagnostics.StartupManager.Read().FirstOrDefault(e => e.Name == ValueName && e.CanChange);
                return entry != null && entry.Enabled;
            }
        }

        public static void Set(bool enabled, string executable)
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Run))
            {
                if (enabled) key.SetValue(ValueName, "\"" + executable + "\" " + Argument);
                else key.DeleteValue(ValueName, false);
            }
            if (!enabled) return;
            var entry = Diagnostics.StartupManager.Read().FirstOrDefault(e => e.Name == ValueName && e.CanChange);
            if (entry != null && !entry.Enabled) Diagnostics.StartupManager.SetEnabled(entry, true);
        }
    }
}
