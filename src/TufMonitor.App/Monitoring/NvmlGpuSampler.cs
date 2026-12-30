using System;
using TufMonitor.Services;
using System.Runtime.InteropServices;
using System.Text;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    internal static class NvmlNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct NvmlMemory
        {
            public ulong Total;
            public ulong Free;
            public ulong Used;
        }

        [DllImport("nvml.dll")] internal static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] internal static extern int nvmlShutdown();
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetCount_v2(out uint deviceCount);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temperature);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMilliwatts);
        [DllImport("nvml.dll")] internal static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);
        [DllImport("nvml.dll")] internal static extern int nvmlSystemGetDriverVersion(StringBuilder version, uint length);
    }

    /// <summary>Accès direct à NVML (bibliothèque du pilote NVIDIA). Aucune valeur n’est simulée en cas d’échec.</summary>
    public sealed class NvmlGpuSampler : IDisposable
    {
        private IntPtr _device;
        private bool _initialized;
        private bool _disposed;

        public string Name { get; private set; }
        public string DriverVersion { get; private set; }

        private NvmlGpuSampler(IntPtr device, string name, string driverVersion)
        {
            _device = device;
            Name = name;
            DriverVersion = driverVersion;
            _initialized = true;
        }

        public static NvmlGpuSampler TryCreate(out string reason)
        {
            reason = null;
            bool initialized = false;
            try
            {
                int rc = NvmlNative.nvmlInit_v2();
                if (rc != 0)
                {
                    reason = "NVML indisponible (code " + rc + ")";
                    return null;
                }
                initialized = true;
                uint count;
                rc = NvmlNative.nvmlDeviceGetCount_v2(out count);
                if (rc != 0 || count == 0)
                {
                    reason = L.T("Aucun GPU NVIDIA exposé par NVML");
                    NvmlNative.nvmlShutdown();
                    return null;
                }
                IntPtr device;
                rc = NvmlNative.nvmlDeviceGetHandleByIndex_v2(0, out device);
                if (rc != 0 || device == IntPtr.Zero)
                {
                    reason = L.T("GPU NVIDIA non accessible via NVML (code ") + rc + ")";
                    NvmlNative.nvmlShutdown();
                    return null;
                }
                var nameBuilder = new StringBuilder(96);
                string name = "GPU NVIDIA";
                if (NvmlNative.nvmlDeviceGetName(device, nameBuilder, (uint)nameBuilder.Capacity) == 0) name = nameBuilder.ToString().Trim();
                var driverBuilder = new StringBuilder(80);
                string driver = string.Empty;
                if (NvmlNative.nvmlSystemGetDriverVersion(driverBuilder, (uint)driverBuilder.Capacity) == 0) driver = driverBuilder.ToString().Trim();
                return new NvmlGpuSampler(device, name, driver);
            }
            catch (DllNotFoundException)
            {
                reason = L.T("NVML introuvable (pilote NVIDIA absent ?)");
            }
            catch (EntryPointNotFoundException)
            {
                reason = L.T("Version de NVML incompatible");
            }
            catch (Exception ex)
            {
                reason = L.T("NVML en échec : ") + ex.Message;
            }
            if (initialized)
            {
                try { NvmlNative.nvmlShutdown(); } catch { }
            }
            return null;
        }

        public GpuMetrics Sample()
        {
            var metrics = new GpuMetrics
            {
                IsAvailable = true,
                Name = Name,
                Source = "NVML",
                DriverVersion = DriverVersion
            };
            if (_disposed) return metrics;
            try
            {
                uint temperature;
                if (NvmlNative.nvmlDeviceGetTemperature(_device, 0, out temperature) == 0 && temperature > 0 && temperature <= 150)
                {
                    metrics.TemperatureC = temperature;
                }
                NvmlNative.NvmlUtilization utilization;
                if (NvmlNative.nvmlDeviceGetUtilizationRates(_device, out utilization) == 0)
                {
                    metrics.UsagePercent = SensorMath.ClampPercent(utilization.Gpu);
                }
                NvmlNative.NvmlMemory memory;
                if (NvmlNative.nvmlDeviceGetMemoryInfo(_device, out memory) == 0 && memory.Total > 0)
                {
                    metrics.MemoryTotalBytes = memory.Total;
                    metrics.MemoryUsedBytes = Math.Min(memory.Used, memory.Total);
                }
                uint power;
                if (NvmlNative.nvmlDeviceGetPowerUsage(_device, out power) == 0 && power > 0)
                {
                    metrics.PowerWatts = power / 1000.0;
                }
                ulong reasons;
                if (NvmlNative.nvmlDeviceGetCurrentClocksThrottleReasons(_device, out reasons) == 0) metrics.ThrottleReasons = reasons;
            }
            catch
            {
                // Une lecture NVML qui échoue laisse le champ à null : l’interface affichera « — ».
            }
            return metrics;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_initialized)
            {
                try { NvmlNative.nvmlShutdown(); } catch { }
                _initialized = false;
            }
        }
    }
}
