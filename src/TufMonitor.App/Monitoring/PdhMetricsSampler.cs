using System;
using System.Collections.Generic;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    public sealed class PdhSample
    {
        public double? DiskActivePercent { get; set; }
        public double? DiskReadBytesPerSec { get; set; }
        public double? DiskWriteBytesPerSec { get; set; }
        public ThermalReading Thermal { get; set; }
        /// <summary>Performance effective en % de la fréquence nominale (dépasse 100 en Turbo Boost).</summary>
        public double? ProcessorPerformancePercent { get; set; }
        public double? PerformanceLimitPercent { get; set; }

        public PdhSample()
        {
            Thermal = new ThermalReading();
        }
    }

    /// <summary>Compteurs PDH : activité/débits des disques physiques et température de la zone thermique ACPI.</summary>
    public sealed class PdhMetricsSampler : IDisposable
    {
        private readonly PdhQuery _query;
        private readonly bool _hasDiskActive;
        private readonly bool _hasDiskRead;
        private readonly bool _hasDiskWrite;
        private readonly bool _hasThermalHighPrecision;
        private readonly bool _hasThermalKelvin;
        private readonly bool _hasPerformance;
        private readonly bool _hasLimit;

        public bool DiskCountersConfigured { get { return _hasDiskActive || _hasDiskRead || _hasDiskWrite; } }
        public bool ThermalCounterConfigured { get { return _hasThermalHighPrecision || _hasThermalKelvin; } }
        public bool QueryAvailable { get { return _query != null; } }

        public PdhMetricsSampler()
        {
            _query = PdhQuery.TryOpen();
            if (_query == null) return;
            _hasDiskActive = _query.TryAddCounter("disk.active", "\\PhysicalDisk(_Total)\\% Disk Time");
            _hasDiskRead = _query.TryAddCounter("disk.read", "\\PhysicalDisk(_Total)\\Disk Read Bytes/sec");
            _hasDiskWrite = _query.TryAddCounter("disk.write", "\\PhysicalDisk(_Total)\\Disk Write Bytes/sec");
            _hasThermalHighPrecision = _query.TryAddCounter("thermal.hp", "\\Thermal Zone Information(*)\\High Precision Temperature");
            _hasThermalKelvin = _query.TryAddCounter("thermal.k", "\\Thermal Zone Information(*)\\Temperature");
            _hasPerformance = _query.TryAddCounter("cpu.perf", "\\Processor Information(_Total)\\% Processor Performance");
            _hasLimit = _query.TryAddCounter("cpu.limit", "\\Processor Information(_Total)\\% Performance Limit");
            _query.Collect(); // première base pour les compteurs de débit
        }

        public PdhSample Sample()
        {
            var sample = new PdhSample();
            if (_query == null) return sample;
            if (!_query.Collect()) return sample;

            List<KeyValuePair<string, double>> values;
            if (_hasDiskActive && _query.TryGetValues("disk.active", out values))
            {
                double v = values[0].Value;
                sample.DiskActivePercent = v >= 0 ? SensorMath.ClampPercent(v) : null;
            }
            if (_hasDiskRead && _query.TryGetValues("disk.read", out values))
            {
                double v = values[0].Value;
                sample.DiskReadBytesPerSec = v >= 0 ? (double?)v : null;
            }
            if (_hasDiskWrite && _query.TryGetValues("disk.write", out values))
            {
                double v = values[0].Value;
                sample.DiskWriteBytesPerSec = v >= 0 ? (double?)v : null;
            }

            if (_hasPerformance && _query.TryGetValues("cpu.perf", out values, true) && values[0].Value > 0 && values[0].Value < 1000)
                sample.ProcessorPerformancePercent = values[0].Value;
            if (_hasLimit && _query.TryGetValues("cpu.limit", out values) && values[0].Value > 0) sample.PerformanceLimitPercent = SensorMath.ClampPercent(values[0].Value);

            string zone;
            double? temperature;
            if (TryPickTemperature("thermal.hp", true, out temperature, out zone))
            {
                sample.Thermal.TemperatureC = temperature;
                sample.Thermal.Source = "ACPI " + zone;
            }
            else if (TryPickTemperature("thermal.k", false, out temperature, out zone))
            {
                sample.Thermal.TemperatureC = temperature;
                sample.Thermal.Source = "ACPI " + zone;
            }
            return sample;
        }

        private bool TryPickTemperature(string key, bool deciKelvin, out double? temperature, out string zone)
        {
            temperature = null;
            zone = null;
            List<KeyValuePair<string, double>> values;
            if (!_query.TryGetValues(key, out values)) return false;
            foreach (var item in values)
            {
                double? celsius = deciKelvin ? SensorMath.FromDeciKelvin(item.Value) : SensorMath.FromKelvin(item.Value);
                if (!celsius.HasValue) continue;
                temperature = celsius;
                zone = string.IsNullOrWhiteSpace(item.Key) ? "zone thermique" : item.Key.TrimStart('\\');
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            if (_query != null) _query.Dispose();
        }
    }
}
