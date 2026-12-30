using System;
using System.Collections.Generic;
using System.Globalization;

namespace TufMonitor.Monitoring
{
    public struct CpuTimes
    {
        public ulong Idle;
        public ulong Kernel;
        public ulong User;

        public CpuTimes(ulong idle, ulong kernel, ulong user)
        {
            Idle = idle;
            Kernel = kernel;
            User = user;
        }
    }

    /// <summary>Calculs purs, testables sans API Windows.</summary>
    public static class CpuUsageCalculator
    {
        public static double? Compute(CpuTimes previous, CpuTimes current)
        {
            if (current.Idle < previous.Idle || current.Kernel < previous.Kernel || current.User < previous.User) return null;
            ulong idleDelta = current.Idle - previous.Idle;
            ulong kernelDelta = current.Kernel - previous.Kernel;
            ulong userDelta = current.User - previous.User;
            ulong total = kernelDelta + userDelta;
            if (total == 0) return null;
            ulong idle = Math.Min(idleDelta, total);
            double busy = (double)(total - idle) * 100.0 / total;
            return Clamp(busy, 0.0, 100.0);
        }

        public static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public static class ProcessCpuCalculator
    {
        /// <summary>CPU du processus en % de la capacité totale de la machine (0–100), comme le Gestionnaire des tâches.</summary>
        public static double? Compute(ulong previousCpu100ns, ulong currentCpu100ns, double elapsedSeconds, int logicalProcessors)
        {
            if (elapsedSeconds <= 0 || logicalProcessors <= 0) return null;
            if (currentCpu100ns < previousCpu100ns) return null;
            double cpuSeconds = (currentCpu100ns - previousCpu100ns) / 10000000.0;
            double percent = cpuSeconds / elapsedSeconds / logicalProcessors * 100.0;
            if (double.IsNaN(percent) || double.IsInfinity(percent)) return null;
            return CpuUsageCalculator.Clamp(percent, 0.0, 100.0);
        }
    }

    public static class GpuEngineAggregator
    {
        /// <summary>Additionne les instances par type de moteur (3D, Copy…) puis retient le moteur le plus chargé.</summary>
        public static double? ComputeOverall(IEnumerable<KeyValuePair<string, double>> instances)
        {
            if (instances == null) return null;
            var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in instances)
            {
                if (string.IsNullOrEmpty(item.Key)) continue;
                if (double.IsNaN(item.Value) || double.IsInfinity(item.Value) || item.Value < 0) continue;
                if (item.Key.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase) < 0) continue;
                // Exemple d’instance : pid_1234_luid_0x00000000_0x0000E631_phys_0_eng_0_engtype_3D
                // On retire le PID pour additionner tous les processus d’un même moteur, puis on retient
                // le moteur (adaptateur + type) le plus sollicité.
                string key = item.Key;
                if (key.StartsWith("pid_", StringComparison.OrdinalIgnoreCase))
                {
                    int luid = key.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                    if (luid > 0) key = key.Substring(luid + 1);
                }
                double current;
                totals.TryGetValue(key, out current);
                totals[key] = current + item.Value;
            }
            if (totals.Count == 0) return null;
            double max = 0.0;
            foreach (double value in totals.Values) if (value > max) max = value;
            return CpuUsageCalculator.Clamp(max, 0.0, 100.0);
        }
    }

    public static class GpuProcessAggregator
    {
        /// <summary>Charge GPU par PID : maximum des moteurs de chaque processus, et non leur somme.</summary>
        public static Dictionary<int, double> ByProcess(IEnumerable<KeyValuePair<string, double>> instances)
        {
            var result = new Dictionary<int, double>();
            foreach (var item in instances)
            {
                if (item.Key == null || !item.Key.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) || double.IsNaN(item.Value) || item.Value < 0) continue;
                int end = item.Key.IndexOf('_', 4), pid;
                if (end < 0 || !int.TryParse(item.Key.Substring(4, end - 4), NumberStyles.None, CultureInfo.InvariantCulture, out pid)) continue;
                double current;
                result.TryGetValue(pid, out current);
                result[pid] = Math.Min(100.0, Math.Max(current, item.Value));
            }
            return result;
        }
    }

    public static class SensorMath
    {
        public static double? FromDeciKelvin(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return null;
            return FromCelsius(value / 10.0 - 273.15);
        }

        public static double? FromKelvin(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return null;
            return FromCelsius(value - 273.15);
        }

        private static double? FromCelsius(double celsius)
        {
            if (double.IsNaN(celsius) || double.IsInfinity(celsius)) return null;
            if (celsius < -20.0 || celsius > 150.0) return null;
            return celsius;
        }

        public static double? ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return null;
            return CpuUsageCalculator.Clamp(value, 0.0, 100.0);
        }
    }
}
