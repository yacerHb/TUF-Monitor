using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Diagnostics
{
    public enum Severity { Good, Info, Warning, Critical }

    public sealed class Finding
    {
        public Severity Level;
        public string Title, Detail;
        public Finding(Severity level, string title, string detail) { Level = level; Title = title; Detail = detail; }
    }

    public static class Throttling
    {
        /// <summary>Motifs NVML documentés. Null : pilote muet. Vide : aucune limitation.</summary>
        public static List<string> Gpu(ulong? reasons)
        {
            if (!reasons.HasValue) return null;
            var list = new List<string>();
            if ((reasons & 0x60) != 0) list.Add(L.T("température"));
            if ((reasons & 0x4) != 0) list.Add(L.T("limite de puissance"));
            if ((reasons & 0x80) != 0) list.Add("alimentation");
            if ((reasons & 0x8) != 0 && (reasons & 0xC0) == 0) list.Add(L.T("ralentissement matériel"));
            return list;
        }

        /// <summary>
        /// Analyse des mesures récentes. Le CPU est jugé limité si Windows annonce un plafond, ou probablement limité
        /// si, sous forte charge et à plus de 90 °C, sa fréquence passe sous la fréquence de base.
        /// </summary>
        public static string Cpu(IEnumerable<SystemSnapshot> recent, double? baseMhz)
        {
            SystemSnapshot[] all = recent.ToArray();
            int measured = all.Count(s => s.Cpu.PerformanceLimitPercent.HasValue);
            int limited = all.Count(s => s.Cpu.PerformanceLimitPercent < 99);
            if (limited >= 5) return L.T("Windows a plafonné le processeur pendant ") + limited + " des " + all.Length + L.T(" dernières mesures.");
            int hot = all.Count(s => s.Cpu.UsagePercent > 60 && s.CpuTemperatureC >= 90 && baseMhz.HasValue && s.Cpu.FrequencyMhz < baseMhz * 0.98);
            if (hot >= 5) return L.T("Ralentissement thermique probable : sous la fréquence de base à plus de 90 °C pendant ") + hot + L.T(" mesures.");
            return measured == 0 && all.All(s => !s.CpuTemperatureC.HasValue) ? null : string.Empty;
        }
    }

    public sealed class DiagnosticData
    {
        public SystemSnapshot[] Recent = new SystemSnapshot[0];
        public double? BaseMhz;
        public BatteryState Battery;
        public List<DriveHealth> Drives = new List<DriveHealth>();
        public List<StartupEntry> Startup = new List<StartupEntry>();
        public List<ServiceEntry> Services = new List<ServiceEntry>();
        public List<InterfaceInfo> Interfaces = new List<InterfaceInfo>();
        public List<ProcessSample> Processes = new List<ProcessSample>();
        public List<BatteryPoint> BatteryHistory = new List<BatteryPoint>();
    }

    public static class DiagnosticAnalyzer
    {
        public static List<Finding> Analyze(DiagnosticData d)
        {
            var f = new List<Finding>();
            SystemSnapshot last = d.Recent.LastOrDefault();

            foreach (DriveHealth drive in d.Drives)
            {
                string name = string.IsNullOrWhiteSpace(drive.Model) ? L.T("Disque ") + drive.Index : drive.Model;
                if (drive.CriticalWarning > 0 || drive.WindowsStatus == "Défaillant") f.Add(new Finding(Severity.Critical, L.T("SSD en alerte"), name + " signale un problème. Sauvegardez vos données."));
                else if (drive.MediaErrors > 0) f.Add(new Finding(Severity.Warning, L.T("Erreurs de support"), name + " : " + drive.MediaErrors + L.T(" erreur(s) enregistrée(s).")));
                else if (drive.RemainingLife <= 10) f.Add(new Finding(Severity.Warning, L.T("SSD très usé"), name + " : " + drive.RemainingLife + L.T(" % de vie estimée.")));
                if (drive.TemperatureC >= 70) f.Add(new Finding(Severity.Warning, L.T("SSD chaud"), name + " : " + drive.TemperatureC + " °C."));
            }
            if (last != null)
            {
                foreach (VolumeMetrics v in last.Disk.Volumes.Where(v => v.UsedPercent >= 90))
                    f.Add(new Finding(v.UsedPercent >= 96 ? Severity.Critical : Severity.Warning, L.T("Espace disque faible"), v.Name + L.T(" occupé à ") + Formatting.Percent(v.UsedPercent) + ", reste " + Formatting.Bytes(v.FreeBytes, 0) + "."));
                double[] ram = d.Recent.Where(s => s.Memory.IsAvailable).Select(s => s.Memory.UsagePercent).ToArray();
                if (ram.Length >= 5 && ram.Average() >= 88) f.Add(new Finding(Severity.Warning, L.T("Mémoire presque pleine"), L.T("Occupation moyenne de ") + Formatting.Percent(ram.Average()) + L.T(" sur les dernières mesures.")));
                double? hottest = d.Recent.Max(s => s.CpuTemperatureC);
                if (hottest >= 95) f.Add(new Finding(Severity.Warning, L.T("Processeur très chaud"), L.T("Jusqu'à ") + Formatting.Temperature(hottest) + L.T(" récemment. Vérifiez les aérations et le profil actif.")));
            }
            string cpu = Throttling.Cpu(d.Recent, d.BaseMhz);
            if (!string.IsNullOrEmpty(cpu)) f.Add(new Finding(Severity.Warning, L.T("Processeur limité"), cpu));
            int gpuThermal = d.Recent.Count(s => (s.Gpu.ThrottleReasons & 0x60) > 0);
            if (gpuThermal >= 5) f.Add(new Finding(Severity.Warning, L.T("Carte graphique limitée par la température"), gpuThermal + " des " + d.Recent.Length + L.T(" dernières mesures.")));

            if (d.Battery != null && d.Battery.HealthPercent < 60) f.Add(new Finding(Severity.Warning, L.T("Batterie usée"), L.T("Santé estimée : ") + Formatting.Percent(d.Battery.HealthPercent) + "."));
            else if (d.Battery != null && d.Battery.HealthPercent < 80) f.Add(new Finding(Severity.Info, L.T("Batterie vieillissante"), L.T("Santé estimée : ") + Formatting.Percent(d.Battery.HealthPercent) + L.T(". Une limite de charge à 60 ou 80 % ralentit l'usure.")));

            foreach (ProcessSample p in d.Processes.Where(p => p.CpuPercent >= 25).Take(3)) f.Add(new Finding(Severity.Info, L.T("Processus gourmand"), p.Name + " utilise " + Formatting.Percent(p.CpuPercent) + L.T(" du processeur.")));
            foreach (ProcessSample p in d.Processes.Where(p => p.WorkingSetBytes >= 3UL << 30).Take(3)) f.Add(new Finding(Severity.Info, L.T("Processus gourmand"), p.Name + " occupe " + Formatting.MemoryCompact(p.WorkingSetBytes) + L.T(" de mémoire.")));
            int startup = d.Startup.Count(e => e.Enabled);
            if (startup >= 8) f.Add(new Finding(Severity.Info, L.T("Démarrage chargé"), startup + L.T(" programmes se lancent à l'ouverture de session.")));
            int asus = d.Services.Count(s => s.IsAsus && s.Running);
            if (asus >= 4) f.Add(new Finding(Severity.Info, L.T("Services ASUS actifs"), asus + L.T(" services ASUS tournent en arrière-plan. Leur rôle est décrit dans l'onglet Services.")));

            if (f.Count == 0) f.Add(new Finding(Severity.Good, L.T("Rien à signaler"), L.T("Aucun problème détecté dans les données accessibles.")));
            return f.OrderByDescending(x => x.Level).ToList();
        }
    }

    public sealed class BatteryPoint { public DateTime Date { get; set; } public double FullWh { get; set; } public double DesignWh { get; set; } public int? Cycles { get; set; } }

    /// <summary>Un relevé de capacité par jour, pour suivre l'usure réelle de la batterie.</summary>
    public sealed class BatteryLog
    {
        public sealed class LogFile { public List<BatteryPoint> Points { get; set; } }
        private readonly string _path;
        public BatteryLog(string path = null) { _path = path ?? Path.Combine(ConfigStore.DataFolder, "battery.json"); }
        public List<BatteryPoint> Load() { return JsonStore.Load<LogFile>(_path).Points ?? new List<BatteryPoint>(); }

        public bool Record(BatteryState b, DateTime now)
        {
            if (b == null || !b.FullMwh.HasValue || !b.DesignMwh.HasValue) return false;
            List<BatteryPoint> all = Load();
            if (all.Any(p => p.Date.Date == now.Date)) return false;
            all.Add(new BatteryPoint { Date = now.Date, FullWh = b.FullMwh.Value / 1000.0, DesignWh = b.DesignMwh.Value / 1000.0, Cycles = (int?)b.CycleCount });
            if (all.Count > 730) all.RemoveRange(0, all.Count - 730);
            JsonStore.Save(_path, new LogFile { Points = all });
            return true;
        }
    }

    public static class DiagnosticReport
    {
        private static string E(string s) { return WebUtility.HtmlEncode(s ?? "—"); }

        /// <summary>Rapport autonome. Le nom de l'utilisateur, l'adresse IP et les numéros de série n'y figurent pas.</summary>
        public static string Html(DiagnosticData d, List<Finding> findings, HardwareInfo hw, DateTime now)
        {
            var s = new StringBuilder("<!DOCTYPE html><html lang=\"fr\"><meta charset=\"utf-8\"><title>Diagnostic TUF Monitor</title><style>body{font:15px/1.5 'Segoe UI',sans-serif;max-width:900px;margin:32px auto;padding:0 20px;color:#1b2430}h1{font-size:24px}h2{font-size:17px;margin-top:30px;border-bottom:1px solid #d5dce4;padding-bottom:4px}table{border-collapse:collapse;width:100%}td,th{text-align:left;padding:5px 10px 5px 0;border-bottom:1px solid #edf0f4;vertical-align:top}.Critical{color:#b3261e}.Warning{color:#95600a}.Good{color:#1a7a4c}</style>");
            s.Append("<h1>Diagnostic TUF Monitor</h1><p>").Append(E(Formatting.DateTimeFr(now)));
            if (hw != null) s.Append(" · ").Append(E(hw.ProductName)).Append(" · ").Append(E(hw.CpuName)).Append(" · BIOS ").Append(E(hw.BiosVersion)).Append(" · ").Append(E(hw.OsProductName + " " + hw.OsBuild));
            s.Append("</p><h2>Constats</h2><table>");
            foreach (Finding f in findings) s.Append("<tr><td class=\"").Append(f.Level).Append("\"><b>").Append(E(f.Title)).Append("</b></td><td>").Append(E(f.Detail)).Append("</td></tr>");
            s.Append("</table>");
            SystemSnapshot last = d.Recent.LastOrDefault();
            if (last != null)
            {
                Row head = Table(s, L.T("Mesures"), L.T("Mesure"), L.T("Actuelle"), L.T("Moyenne"), L.T("Maximum"));
                Metric(head, L.T("Processeur"), d.Recent.Select(x => x.Cpu.UsagePercent), " %");
                Metric(head, L.T("Température CPU"), d.Recent.Select(x => x.CpuTemperatureC), " °C");
                Metric(head, L.T("Carte graphique"), d.Recent.Select(x => x.Gpu.UsagePercent), " %");
                Metric(head, L.T("Température GPU"), d.Recent.Select(x => x.Gpu.TemperatureC), " °C");
                Metric(head, L.T("Puissance GPU"), d.Recent.Select(x => x.Gpu.PowerWatts), " W");
                Metric(head, L.T("Mémoire"), d.Recent.Select(x => x.Memory.IsAvailable ? (double?)x.Memory.UsagePercent : null), " %");
                s.Append("</table>");
            }
            Row drives = Table(s, L.T("Stockage"), L.T("Disque"), L.T("État Windows"), L.T("Température"), L.T("Vie estimée"), L.T("Écrit"), L.T("Heures"));
            foreach (DriveHealth x in d.Drives) drives(x.Model + " (" + x.Bus + ")", L.T(x.WindowsStatus), Formatting.Temperature(x.TemperatureC), Formatting.Percent(x.RemainingLife), x.WrittenTb.HasValue ? Formatting.Number(x.WrittenTb, 1) + " To" : "—", x.PowerOnHours.HasValue ? x.PowerOnHours.ToString() : "—");
            s.Append("</table>");
            if (d.Battery != null)
            {
                Row battery = Table(s, L.T("Batterie"), L.T("Charge"), L.T("Santé"), L.T("Capacité"), L.T("Cycles"));
                battery(Formatting.Percent(d.Battery.Percent), Formatting.Percent(d.Battery.HealthPercent), d.Battery.FullMwh.HasValue && d.Battery.DesignMwh.HasValue ? Formatting.Number(d.Battery.FullMwh / 1000.0, 1) + " / " + Formatting.Number(d.Battery.DesignMwh / 1000.0, 1) + " Wh" : "—", d.Battery.CycleCount.HasValue ? d.Battery.CycleCount.ToString() : "—");
                s.Append("</table>");
            }
            Row processes = Table(s, L.T("Processus les plus actifs"), L.T("Nom"), "CPU", L.T("Mémoire"), L.T("GPU"));
            foreach (ProcessSample p in ProcessListFilter.Apply(d.Processes, "", 15)) processes(p.Name, Formatting.Percent(p.CpuPercent, 1), Formatting.MemoryCompact(p.WorkingSetBytes), Formatting.Percent(p.GpuPercent, 1));
            s.Append("</table>");
            Row startup = Table(s, L.T("Démarrage"), L.T("Programme"), L.T("Emplacement"), L.T("État"));
            foreach (StartupEntry x in d.Startup) startup(x.Name, x.Location, x.Enabled ? L.T("Activé") : L.T("Désactivé"));
            s.Append("</table>");
            Row services = Table(s, L.T("Services ASUS et connus"), L.T("Service"), L.T("État"), L.T("Démarrage"), L.T("Rôle"));
            foreach (ServiceEntry x in d.Services.Where(x => x.Role != "—")) services(x.DisplayName, x.Status, x.StartMode, x.Role);
            s.Append(L.T("</table><p>« — » : donnée non exposée par le matériel ou inaccessible sans droits administrateur.</p></html>"));
            return s.ToString();
        }

        private delegate void Row(params string[] cells);
        private static Row Table(StringBuilder s, string title, params string[] headers)
        {
            s.Append("<h2>").Append(E(title)).Append("</h2><table><tr>").Append(string.Concat(headers.Select(h => "<th>" + E(h) + "</th>"))).Append("</tr>");
            return cells => s.Append("<tr>").Append(string.Concat(cells.Select(c => "<td>" + E(c) + "</td>"))).Append("</tr>");
        }

        private static void Metric(Row row, string name, IEnumerable<double?> values, string unit)
        {
            double?[] all = values.ToArray();
            Func<double?, string> text = v => v.HasValue ? Formatting.Number(v, 0) + unit : "—";
            row(name, text(all.LastOrDefault()), text(all.Average()), text(all.Max()));
        }
    }
}
