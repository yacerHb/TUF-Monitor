using System;
using System.Collections.Generic;

namespace TufMonitor.Models
{
    public sealed class HardwareInfo
    {
        public string CpuName { get; set; }
        public string CpuVendor { get; set; }
        public string CpuIdentifier { get; set; }
        public int PhysicalCores { get; set; }
        public int LogicalProcessors { get; set; }
        public double? CpuBaseMhz { get; set; }

        public ulong TotalMemoryBytes { get; set; }
        public ulong InstalledMemoryBytes { get; set; }

        public string Manufacturer { get; set; }
        public string ProductName { get; set; }
        public string SystemVersion { get; set; }
        public string BiosVendor { get; set; }
        public string BiosVersion { get; set; }
        public string BiosReleaseDate { get; set; }
        public string BaseBoardManufacturer { get; set; }
        public string BaseBoardProduct { get; set; }

        public string OsProductName { get; set; }
        public string OsDisplayVersion { get; set; }
        public string OsBuild { get; set; }
        public string OsArchitecture { get; set; }
        public string MachineName { get; set; }
        public DateTime BootTime { get; set; }
        public TimeSpan Uptime { get; set; }

        public List<GpuDeviceInfo> Gpus { get; set; }
        public List<VolumeMetrics> Volumes { get; set; }
        public List<RamModuleInfo> RamModules { get; set; }
        public List<PhysicalDiskInfo> PhysicalDisks { get; set; }
        public bool WmiAvailable { get; set; }

        public HardwareInfo()
        {
            Gpus = new List<GpuDeviceInfo>();
            Volumes = new List<VolumeMetrics>();
            RamModules = new List<RamModuleInfo>();
            PhysicalDisks = new List<PhysicalDiskInfo>();
        }
    }

    public sealed class GpuDeviceInfo
    {
        public string Name { get; set; }
        public string DriverVersion { get; set; }
        public ulong? MemoryBytes { get; set; }
        public bool IsNvidia { get; set; }
    }

    public sealed class RamModuleInfo
    {
        public string Locator { get; set; }
        public ulong CapacityBytes { get; set; }
        public uint SpeedMhz { get; set; }
        public string Manufacturer { get; set; }
        public string PartNumber { get; set; }
    }

    public sealed class PhysicalDiskInfo
    {
        public string Model { get; set; }
        public ulong SizeBytes { get; set; }
        public string InterfaceType { get; set; }
    }
}
