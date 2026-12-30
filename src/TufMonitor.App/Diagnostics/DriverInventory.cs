using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace TufMonitor.Diagnostics
{
    public sealed class DriverEntry
    {
        public string Device { get; set; }
        public string Provider { get; set; }
        public string Version { get; set; }
        public string Date { get; set; }
    }

    /// <summary>Pilotes installés, hors pilotes génériques Microsoft. Lecture lente (plusieurs secondes) : uniquement à la demande.</summary>
    public static class DriverInventory
    {
        public static List<DriverEntry> Read()
        {
            var list = new List<DriverEntry>();
            using (var search = new ManagementObjectSearcher(@"root\cimv2", "SELECT DeviceName, DriverProviderName, DriverVersion, DriverDate FROM Win32_PnPSignedDriver", new EnumerationOptions { Timeout = TimeSpan.FromSeconds(40) }))
            using (ManagementObjectCollection items = search.Get())
                foreach (ManagementObject item in items)
                    using (item)
                    {
                        string device = item["DeviceName"] as string, provider = item["DriverProviderName"] as string;
                        if (string.IsNullOrWhiteSpace(device) || string.IsNullOrWhiteSpace(provider) || provider == "Microsoft") continue;
                        string raw = item["DriverDate"] as string, date = "—";
                        try { if (!string.IsNullOrEmpty(raw)) date = ManagementDateTimeConverter.ToDateTime(raw).ToString("dd/MM/yyyy"); } catch { }
                        list.Add(new DriverEntry { Device = device, Provider = provider, Version = item["DriverVersion"] as string ?? "—", Date = date });
                    }
            return list.GroupBy(d => d.Device + d.Version).Select(g => g.First()).OrderBy(d => d.Provider).ThenBy(d => d.Device).ToList();
        }
    }
}
