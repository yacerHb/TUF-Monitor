using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using Microsoft.Win32;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    public sealed class WmiEnrichment
    {
        public List<RamModuleInfo> RamModules { get; set; }
        public List<PhysicalDiskInfo> PhysicalDisks { get; set; }
        public bool RamDetailsAvailable { get; set; }
        public bool DiskDetailsAvailable { get; set; }

        public WmiEnrichment()
        {
            RamModules = new List<RamModuleInfo>();
            PhysicalDisks = new List<PhysicalDiskInfo>();
        }
    }

    /// <summary>Informations matérielles : registre + API natives (rapide), enrichissement WMI optionnel.</summary>
    public sealed class HardwareInfoProvider
    {
        private const string CpuKey = "HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0";
        private const string BiosKey = "HARDWARE\\DESCRIPTION\\System\\BIOS";
        private const string VersionKey = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";
        private const string GpuClassKey = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}";

        public HardwareInfo LoadBase()
        {
            var info = new HardwareInfo();
            info.CpuName = ReadString(CpuKey, "ProcessorNameString") ?? "Processeur inconnu";
            info.CpuVendor = ReadString(CpuKey, "VendorIdentifier");
            info.CpuIdentifier = ReadString(CpuKey, "Identifier");
            info.PhysicalCores = HardwareProbe.GetPhysicalCoreCount();
            info.LogicalProcessors = Environment.ProcessorCount;
            double? baseMhz = ReadDouble(CpuKey, "~MHz");
            if (baseMhz.HasValue && baseMhz.Value > 0) info.CpuBaseMhz = baseMhz;
            info.TotalMemoryBytes = MemorySampler.GetTotalPhysicalMemory();
            info.InstalledMemoryBytes = HardwareProbe.GetInstalledMemoryBytes();
            if (info.InstalledMemoryBytes == 0) info.InstalledMemoryBytes = info.TotalMemoryBytes;

            info.Manufacturer = ReadString(BiosKey, "SystemManufacturer");
            info.ProductName = ReadString(BiosKey, "SystemProductName");
            info.SystemVersion = ReadString(BiosKey, "SystemVersion");
            info.BiosVendor = ReadString(BiosKey, "BIOSVendor");
            info.BiosVersion = ReadString(BiosKey, "BIOSVersion");
            info.BiosReleaseDate = ReadString(BiosKey, "BIOSReleaseDate");
            info.BaseBoardManufacturer = ReadString(BiosKey, "BaseBoardManufacturer");
            info.BaseBoardProduct = ReadString(BiosKey, "BaseBoardProduct");

            info.OsProductName = ReadString(VersionKey, "ProductName") ?? "Windows";
            info.OsDisplayVersion = ReadString(VersionKey, "DisplayVersion");
            string build = ReadString(VersionKey, "CurrentBuild") ?? string.Empty;
            string ubr = ReadString(VersionKey, "UBR");
            info.OsBuild = build.Length > 0 && !string.IsNullOrEmpty(ubr) ? build + "." + ubr : (ubr ?? build);
            info.OsArchitecture = Environment.Is64BitOperatingSystem ? "64 bits (x64)" : "32 bits";
            info.MachineName = Environment.MachineName;
            try
            {
                ulong uptimeMs = NativeMethods.GetTickCount64();
                info.Uptime = TimeSpan.FromMilliseconds(uptimeMs);
                info.BootTime = DateTime.Now - info.Uptime;
            }
            catch
            {
                info.BootTime = DateTime.MinValue;
            }
            info.Gpus = ReadGpus();
            info.Volumes = VolumeReader.ReadVolumes();
            return info;
        }

        /// <summary>Enrichissement optionnel : peut échouer (WMI refusé) sans impact sur le reste.</summary>
        public WmiEnrichment LoadWmiEnrichment()
        {
            var result = new WmiEnrichment();
            var scope = new ManagementScope("\\\\.\\root\\cimv2");
            try
            {
                var options = new EnumerationOptions();
                options.Timeout = TimeSpan.FromSeconds(3);
                options.ReturnImmediately = true;
                options.Rewindable = false;
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, DeviceLocator FROM Win32_PhysicalMemory"), options))
                using (ManagementObjectCollection collection = searcher.Get())
                {
                    int index = 0;
                    foreach (ManagementBaseObject item in collection)
                    {
                        index++;
                        var module = new RamModuleInfo();
                        module.CapacityBytes = GetUlong(item, "Capacity");
                        uint speed = GetUint(item, "ConfiguredClockSpeed");
                        if (speed == 0) speed = GetUint(item, "Speed");
                        module.SpeedMhz = speed;
                        module.Manufacturer = GetString(item, "Manufacturer");
                        module.PartNumber = GetString(item, "PartNumber");
                        string locator = GetString(item, "DeviceLocator");
                        module.Locator = string.IsNullOrWhiteSpace(locator) ? "Module " + index.ToString(CultureInfo.InvariantCulture) : locator;
                        result.RamModules.Add(module);
                    }
                    result.RamDetailsAvailable = true;
                }
            }
            catch
            {
                result.RamModules.Clear();
                result.RamDetailsAvailable = false;
            }

            try
            {
                var options = new EnumerationOptions();
                options.Timeout = TimeSpan.FromSeconds(3);
                options.ReturnImmediately = true;
                options.Rewindable = false;
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Model, Size, InterfaceType FROM Win32_DiskDrive"), options))
                using (ManagementObjectCollection collection = searcher.Get())
                {
                    foreach (ManagementBaseObject item in collection)
                    {
                        ulong size = GetUlong(item, "Size");
                        if (size == 0) continue;
                        result.PhysicalDisks.Add(new PhysicalDiskInfo
                        {
                            Model = GetString(item, "Model"),
                            SizeBytes = size,
                            InterfaceType = GetString(item, "InterfaceType")
                        });
                    }
                    result.DiskDetailsAvailable = true;
                }
            }
            catch
            {
                result.PhysicalDisks.Clear();
                result.DiskDetailsAvailable = false;
            }
            return result;
        }

        public static string TryReadPrimaryGpuName()
        {
            List<GpuDeviceInfo> gpus = ReadGpus();
            foreach (GpuDeviceInfo gpu in gpus) if (gpu.IsNvidia) return gpu.Name;
            return gpus.Count > 0 ? gpus[0].Name : null;
        }

        private static List<GpuDeviceInfo> ReadGpus()
        {
            var result = new List<GpuDeviceInfo>();
            try
            {
                using (RegistryKey classKey = Registry.LocalMachine.OpenSubKey(GpuClassKey, false))
                {
                    if (classKey == null) return result;
                    foreach (string name in classKey.GetSubKeyNames())
                    {
                        if (name.Length != 4) continue;
                        int number;
                        if (!int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) continue;
                        try
                        {
                            using (RegistryKey sub = classKey.OpenSubKey(name, false))
                            {
                                if (sub == null) continue;
                                string desc = ReadString(sub, "DriverDesc");
                                if (string.IsNullOrWhiteSpace(desc)) continue;
                                ulong? mem = ReadUlong(sub, "HardwareInformation.qwMemorySize");
                                if (mem.HasValue && mem.Value == 0) mem = null;
                                result.Add(new GpuDeviceInfo
                                {
                                    Name = desc.Trim(),
                                    DriverVersion = ReadString(sub, "DriverVersion"),
                                    MemoryBytes = mem,
                                    IsNvidia = desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0
                                });
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
            return result;
        }

        private static string ReadString(RegistryKey key, string name)
        {
            try
            {
                object value = key.GetValue(name);
                if (value == null) return null;
                string text = Convert.ToString(value, CultureInfo.InvariantCulture);
                return text == null ? null : text.Trim();
            }
            catch
            {
                return null;
            }
        }

        private static string ReadString(string subKey, string name)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(subKey, false))
                {
                    return key == null ? null : ReadString(key, name);
                }
            }
            catch
            {
                return null;
            }
        }

        private static double? ReadDouble(string subKey, string name)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(subKey, false))
                {
                    if (key == null) return null;
                    object value = key.GetValue(name);
                    if (value == null) return null;
                    double parsed;
                    if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        private static ulong? ReadUlong(RegistryKey key, string name)
        {
            try
            {
                object value = key.GetValue(name);
                if (value == null) return null;
                byte[] bytes = value as byte[];
                if (bytes != null)
                {
                    if (bytes.Length >= 8) return BitConverter.ToUInt64(bytes, 0);
                    if (bytes.Length >= 4) return BitConverter.ToUInt32(bytes, 0);
                    return null;
                }
                return Convert.ToUInt64(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        private static string GetString(ManagementBaseObject item, string property)
        {
            try
            {
                object value = item[property];
                if (value == null) return string.Empty;
                return Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static ulong GetUlong(ManagementBaseObject item, string property)
        {
            try
            {
                object value = item[property];
                if (value == null) return 0;
                return Convert.ToUInt64(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }

        private static uint GetUint(ManagementBaseObject item, string property)
        {
            try
            {
                object value = item[property];
                if (value == null) return 0;
                return Convert.ToUInt32(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }
    }
}
