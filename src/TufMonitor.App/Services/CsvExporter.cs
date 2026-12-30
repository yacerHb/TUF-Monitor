using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TufMonitor.Models;

namespace TufMonitor.Services
{
    /// <summary>Export CSV lisible par Excel français : UTF-8 avec BOM, séparateur point-virgule, virgule décimale.</summary>
    public static class CsvExporter
    {
        public const char Delimiter = ';';

        public static readonly string[] Headers =
        {
            "Horodatage",
            "CPU (%)",
            "Fréquence CPU (MHz)",
            "Température CPU (°C)",
            "RAM utilisée (Mo)",
            "RAM totale (Mo)",
            "RAM (%)",
            "GPU (%)",
            "VRAM utilisée (Mo)",
            "VRAM totale (Mo)",
            "Température GPU (°C)",
            "Puissance GPU (W)",
            "Activité stockage (%)",
            "Lecture disque (Mo/s)",
            "Écriture disque (Mo/s)",
            "Source charge GPU"
        };

        public static string Escape(string value)
        {
            if (value == null) return string.Empty;
            bool needsQuotes = value.IndexOf(Delimiter) >= 0 || value.IndexOf('"') >= 0 || value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0;
            if (!needsQuotes) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Nombre au format CSV français ; une valeur absente devient une cellule vide.</summary>
        public static string Number(double? value, int decimals)
        {
            if (!Formatting.IsFinite(value)) return string.Empty;
            double rounded = Math.Round(value.Value, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0) rounded = 0;
            string text = rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return text.Replace('.', ',');
        }

        private static string BytesToMo(ulong? bytes)
        {
            if (!bytes.HasValue) return string.Empty;
            return Number(bytes.Value / 1048576.0, 1);
        }

        public static string ToCsv(IEnumerable<SystemSnapshot> snapshots)
        {
            if (snapshots == null) throw new ArgumentNullException("snapshots");
            var sb = new StringBuilder();
            sb.Append(string.Join(Delimiter.ToString(), Headers)).Append("\r\n");
            foreach (SystemSnapshot s in snapshots)
            {
                if (s == null) continue;
                CpuMetrics cpu = s.Cpu ?? new CpuMetrics();
                MemoryMetrics mem = s.Memory ?? new MemoryMetrics();
                GpuMetrics gpu = s.Gpu ?? GpuMetrics.Unavailable("Absent");
                DiskMetrics disk = s.Disk ?? new DiskMetrics();

                string timestamp = s.Timestamp.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
                var fields = new List<string>(Headers.Length)
                {
                    Escape(timestamp),
                    Number(cpu.UsagePercent, 1),
                    Number(cpu.FrequencyMhz, 0),
                    Number(s.CpuTemperatureC, 1),
                    Number(mem.IsAvailable ? (double?)mem.UsedBytes / 1048576.0 : null, 1),
                    Number(mem.IsAvailable ? (double?)mem.TotalBytes / 1048576.0 : null, 1),
                    Number(mem.IsAvailable ? (double?)mem.UsagePercent : null, 1),
                    Number(gpu.IsAvailable ? gpu.UsagePercent : null, 1),
                    gpu.IsAvailable ? BytesToMo(gpu.MemoryUsedBytes) : string.Empty,
                    gpu.IsAvailable ? BytesToMo(gpu.MemoryTotalBytes) : string.Empty,
                    Number(gpu.IsAvailable ? gpu.TemperatureC : null, 1),
                    Number(gpu.IsAvailable ? gpu.PowerWatts : null, 1),
                    Number(disk.ActivePercent, 1),
                    Number(disk.ReadBytesPerSec.HasValue ? (double?)disk.ReadBytesPerSec.Value / 1048576.0 : null, 2),
                    Number(disk.WriteBytesPerSec.HasValue ? (double?)disk.WriteBytesPerSec.Value / 1048576.0 : null, 2),
                    gpu.IsAvailable && gpu.UsagePercent.HasValue ? Escape(gpu.UsageSource ?? gpu.Source) : string.Empty
                };
                sb.Append(string.Join(Delimiter.ToString(), fields)).Append("\r\n");
            }
            return sb.ToString();
        }

        public static void WriteFile(string path, IEnumerable<SystemSnapshot> snapshots)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Chemin d’export vide.", "path");
            string csv = ToCsv(snapshots);
            File.WriteAllText(path, csv, new UTF8Encoding(true));
        }
    }
}
