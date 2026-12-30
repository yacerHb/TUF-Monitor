using System;
using System.Globalization;
using System.Text;

namespace TufMonitor.Services
{
    /// <summary>Formatage français destiné à l’interface. Une valeur absente devient « — », jamais zéro.</summary>
    public static class Formatting
    {
        private static CultureInfo Fr { get { return L.Culture; } }
        public const string Missing = "—";
        private static readonly string[] FrenchUnits = { "o", "Ko", "Mo", "Go", "To" }, EnglishUnits = { "B", "KB", "MB", "GB", "TB" };
        private static string[] Units { get { return L.English ? EnglishUnits : FrenchUnits; } }

        public static bool IsFinite(double? value)
        {
            return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
        }

        public static string Percent(double? value, int decimals = 0)
        {
            if (!IsFinite(value)) return Missing;
            return Number(value, decimals) + (L.English ? "%" : " %");
        }

        public static string Number(double? value, int decimals = 0)
        {
            if (!IsFinite(value)) return Missing;
            double rounded = Math.Round(value.Value, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0) rounded = 0;
            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), Fr);
        }

        public static string Bytes(double? bytes, int decimals = 1)
        {
            if (!IsFinite(bytes) || bytes.Value < 0) return Missing;
            double value = bytes.Value;
            int unit = 0;
            while (value >= 1024.0 && unit < Units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }
            if (unit == 0) decimals = 0;
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0) rounded = 0;
            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), Fr) + " " + Units[unit];
        }

        /// <summary>Format compact pour les listes : « 245 Mo », « 1,2 Go ».</summary>
        public static string MemoryCompact(double? bytes)
        {
            if (!IsFinite(bytes) || bytes.Value < 0) return Missing;
            double mo = bytes.Value / 1048576.0;
            if (mo >= 1024.0) return (mo / 1024.0).ToString("F1", Fr) + " " + Units[3];
            return Math.Round(mo, 0, MidpointRounding.AwayFromZero).ToString("F0", Fr) + " " + Units[2];
        }

        public static string Temperature(double? celsius)
        {
            if (!IsFinite(celsius)) return Missing;
            return Number(celsius, 0) + " °C";
        }

        public static string Frequency(double? mhz)
        {
            if (!IsFinite(mhz) || mhz.Value <= 0) return Missing;
            if (mhz.Value >= 1000.0) return (mhz.Value / 1000.0).ToString("F2", Fr) + " GHz";
            return Number(mhz, 0) + " MHz";
        }

        public static string DiskRate(double? bytesPerSec)
        {
            if (!IsFinite(bytesPerSec) || bytesPerSec.Value < 0) return Missing;
            double mo = bytesPerSec.Value / 1048576.0;
            if (mo >= 100.0) return mo.ToString("F0", Fr) + " " + Units[2] + "/s";
            if (mo >= 1.0) return mo.ToString("F1", Fr) + " " + Units[2] + "/s";
            double ko = bytesPerSec.Value / 1024.0;
            return ko.ToString("F0", Fr) + " " + Units[1] + "/s";
        }

        public static string Uptime(TimeSpan value)
        {
            if (value < TimeSpan.Zero) value = TimeSpan.Zero;
            var sb = new StringBuilder();
            if (value.Days > 0) sb.Append(value.Days).Append(L.English ? " d " : " j ");
            if (value.Hours > 0) sb.Append(value.Hours).Append(" h ");
            if (value.Minutes > 0 || sb.Length == 0) sb.Append(value.Minutes).Append(" min");
            return sb.ToString().Trim();
        }

        public static string DateTimeFr(DateTime value)
        {
            return value.ToString("dd/MM/yyyy HH:mm", Fr);
        }

        public static string TimeFr(DateTime value)
        {
            return value.ToString("HH:mm:ss", Fr);
        }
    }
}
