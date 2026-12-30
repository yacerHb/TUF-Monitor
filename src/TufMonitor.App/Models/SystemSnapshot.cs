using System;
using System.Collections.Generic;

namespace TufMonitor.Models
{
    /// <summary>Instantané immuable des mesures système à un instant donné.</summary>
    public sealed class SystemSnapshot
    {
        public DateTime Timestamp { get; set; }
        public CpuMetrics Cpu { get; set; }
        public MemoryMetrics Memory { get; set; }
        public GpuMetrics Gpu { get; set; }
        public DiskMetrics Disk { get; set; }
        public double? CpuTemperatureC { get; set; }
        public string CpuTemperatureSource { get; set; }

        public SystemSnapshot()
        {
            Cpu = new CpuMetrics();
            Memory = new MemoryMetrics();
            Gpu = GpuMetrics.Unavailable("Capteur GPU non initialisé");
            Disk = new DiskMetrics();
            CpuTemperatureSource = null;
        }
    }

    public sealed class CpuMetrics
    {
        public double? UsagePercent { get; set; }
        public double? FrequencyMhz { get; set; }
        public int LogicalProcessors { get; set; }
        /// <summary>Plafond imposé par Windows ou le firmware ; 100 = aucune limite.</summary>
        public double? PerformanceLimitPercent { get; set; }
    }

    public sealed class MemoryMetrics
    {
        public ulong TotalBytes { get; set; }
        public ulong AvailableBytes { get; set; }
        public ulong UsedBytes { get; set; }
        public double UsagePercent { get; set; }
        public bool IsAvailable { get; set; }
    }

    public sealed class GpuMetrics
    {
        public bool IsAvailable { get; set; }
        public string UnavailableReason { get; set; }
        public string Name { get; set; }
        public string Source { get; set; }
        public string DriverVersion { get; set; }
        public string UsageSource { get; set; }
        public double? UsagePercent { get; set; }
        public ulong? MemoryUsedBytes { get; set; }
        public ulong? MemoryTotalBytes { get; set; }
        public double? TemperatureC { get; set; }
        public double? PowerWatts { get; set; }
        /// <summary>Masque NVML des motifs de limitation, ou null si le pilote ne le fournit pas.</summary>
        public ulong? ThrottleReasons { get; set; }

        public static GpuMetrics Unavailable(string reason)
        {
            return new GpuMetrics
            {
                IsAvailable = false,
                UnavailableReason = string.IsNullOrWhiteSpace(reason) ? "Capteur GPU indisponible" : reason,
                Source = "Aucune"
            };
        }
    }

    public sealed class DiskMetrics
    {
        public double? ActivePercent { get; set; }
        public double? ReadBytesPerSec { get; set; }
        public double? WriteBytesPerSec { get; set; }
        public List<VolumeMetrics> Volumes { get; set; }

        public DiskMetrics()
        {
            Volumes = new List<VolumeMetrics>();
        }
    }

    public sealed class VolumeMetrics
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public string Format { get; set; }
        public ulong TotalBytes { get; set; }
        public ulong FreeBytes { get; set; }
        public ulong UsedBytes { get; set; }
        public double UsedPercent { get; set; }
    }

    public sealed class ThermalReading
    {
        public double? TemperatureC { get; set; }
        public string Source { get; set; }
    }
}
