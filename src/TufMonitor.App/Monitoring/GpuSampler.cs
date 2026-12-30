using System;
using System.Collections.Generic;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    /// <summary>Choisit NVML en priorité, puis un repli PDH (GPU Engine), sinon déclare le capteur indisponible.</summary>
    public sealed class GpuSampler : IDisposable
    {
        private readonly NvmlGpuSampler _nvml;
        private PdhQuery _fallbackQuery;
        private bool _fallbackAvailable;
        private readonly string _fallbackName;
        private readonly string _initializationNote;

        public bool IsAvailable { get { return _nvml != null || _fallbackAvailable; } }
        public string SourceDescription { get { return _nvml != null ? "NVML" : (_fallbackAvailable ? "PDH GPU Engine" : "Aucune"); } }
        public string DeviceName { get { return _nvml != null ? _nvml.Name : _fallbackName; } }
        public string InitializationNote { get { return _initializationNote; } }
        public string DriverVersion { get { return _nvml != null ? _nvml.DriverVersion : null; } }

        public GpuSampler()
        {
            string reason;
            _nvml = NvmlGpuSampler.TryCreate(out reason);
            if (_nvml != null) return;

            _fallbackName = HardwareInfoProvider.TryReadPrimaryGpuName() ?? "GPU";
            try
            {
                _fallbackQuery = PdhQuery.TryOpen();
                if (_fallbackQuery != null && _fallbackQuery.TryAddCounter("gpu", "\\GPU Engine(*)\\Utilization Percentage"))
                {
                    _fallbackQuery.Collect();
                    _fallbackAvailable = true;
                }
            }
            catch
            {
                _fallbackAvailable = false;
            }

            if (_fallbackAvailable)
            {
                _initializationNote = "PDH GPU Engine (repli : " + (reason ?? "NVML indisponible") + ")";
            }
            else
            {
                if (_fallbackQuery != null) _fallbackQuery.Dispose();
                _fallbackQuery = null;
                _initializationNote = reason ?? "Capteur GPU indisponible";
            }
        }

        public GpuMetrics Sample()
        {
            if (_nvml != null) return _nvml.Sample();
            if (_fallbackAvailable)
            {
                var metrics = new GpuMetrics
                {
                    IsAvailable = true,
                    Name = _fallbackName,
                    Source = "PDH GPU Engine"
                };
                try
                {
                    if (_fallbackQuery.Collect())
                    {
                        List<KeyValuePair<string, double>> values;
                        if (_fallbackQuery.TryGetValues("gpu", out values))
                        {
                            metrics.UsagePercent = GpuEngineAggregator.ComputeOverall(values);
                        }
                    }
                }
                catch
                {
                }
                return metrics;
            }
            return GpuMetrics.Unavailable(_initializationNote);
        }

        public void Dispose()
        {
            if (_nvml != null) _nvml.Dispose();
            if (_fallbackQuery != null)
            {
                _fallbackQuery.Dispose();
                _fallbackQuery = null;
            }
        }
    }
}
