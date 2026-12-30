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
        private bool _fallbackAttempted;
        public const string GlobalUsageSource = "PDH (tous GPU)";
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
            _fallbackName = "GPU (tous adaptateurs)";
            if (_nvml == null) InitializeFallback();
            _initializationNote = _nvml != null ? "NVML ; repli PDH si la charge manque" : (_fallbackAvailable ? GlobalUsageSource : reason ?? "Capteur GPU indisponible");
        }

        private void InitializeFallback()
        {
            if (_fallbackAttempted) return;
            _fallbackAttempted = true;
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

            if (!_fallbackAvailable && _fallbackQuery != null)
            {
                _fallbackQuery.Dispose();
                _fallbackQuery = null;
            }
        }

        public GpuMetrics Sample()
        {
            GpuMetrics metrics = _nvml == null ? null : _nvml.Sample();
            if (metrics != null && metrics.IsAvailable && metrics.UsagePercent.HasValue)
            {
                metrics.UsageSource = "NVML";
                return metrics;
            }
            InitializeFallback();
            if (_fallbackAvailable)
            {
                double? usage = null;
                try
                {
                    List<KeyValuePair<string, double>> values;
                    if (_fallbackQuery.Collect() && _fallbackQuery.TryGetValues("gpu", out values))
                        usage = GpuEngineAggregator.ComputeOverall(values);
                }
                catch { }
                return WithFallback(metrics, usage);
            }
            return metrics ?? GpuMetrics.Unavailable(_initializationNote);
        }

        // PDH aggregates physical adapters; never label this charge as NVIDIA-only.
        public static GpuMetrics WithFallback(GpuMetrics primary, double? globalUsage)
        {
            if (primary != null && primary.IsAvailable && primary.UsagePercent.HasValue)
            {
                primary.UsageSource = "NVML";
                return primary;
            }
            var result = primary != null && primary.IsAvailable ? primary : new GpuMetrics
            {
                IsAvailable = true, Name = "GPU (tous adaptateurs)", Source = "PDH GPU Engine"
            };
            if (globalUsage.HasValue)
            {
                result.UsagePercent = globalUsage;
                result.UsageSource = GlobalUsageSource;
            }
            return result;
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
