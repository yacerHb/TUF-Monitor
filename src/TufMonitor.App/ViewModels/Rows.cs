using System;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.ViewModels
{
    public sealed class ProcessRow
    {
        public string Name { get; private set; }
        public int Pid { get; private set; }
        public string PidText { get; private set; }
        public string CpuText { get; private set; }
        public string MemoryText { get; private set; }
        public string GpuText { get; private set; }

        public ProcessRow(ProcessSample sample)
        {
            Name = sample.Name;
            Pid = sample.Pid;
            PidText = sample.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
            CpuText = Formatting.Percent(sample.CpuPercent, 1);
            MemoryText = Formatting.MemoryCompact(sample.WorkingSetBytes);
            GpuText = Formatting.Percent(sample.GpuPercent, 1);
        }
    }

    public sealed class HistoryRow
    {
        public string TimeText { get; private set; }
        public string CpuText { get; private set; }
        public string CpuTempText { get; private set; }
        public string RamText { get; private set; }
        public string GpuText { get; private set; }
        public string VramText { get; private set; }
        public string GpuTempText { get; private set; }
        public string DiskText { get; private set; }
        public string ReadText { get; private set; }
        public string WriteText { get; private set; }

        public HistoryRow(SystemSnapshot s)
        {
            TimeText = Formatting.TimeFr(s.Timestamp);
            CpuText = Formatting.Percent(s.Cpu != null ? s.Cpu.UsagePercent : null, 0);
            CpuTempText = Formatting.Temperature(s.CpuTemperatureC);
            RamText = s.Memory != null && s.Memory.IsAvailable ? Formatting.MemoryCompact(s.Memory.UsedBytes) : Formatting.Missing;
            GpuText = s.Gpu != null && s.Gpu.IsAvailable ? Formatting.Percent(s.Gpu.UsagePercent, 0) : Formatting.Missing;
            if (s.Gpu != null && s.Gpu.UsagePercent.HasValue && s.Gpu.UsageSource == "PDH (tous GPU)") GpuText += " *";
            VramText = s.Gpu != null && s.Gpu.IsAvailable && s.Gpu.MemoryUsedBytes.HasValue && s.Gpu.MemoryTotalBytes.HasValue
                ? Formatting.MemoryCompact(s.Gpu.MemoryUsedBytes.Value) + " / " + Formatting.MemoryCompact(s.Gpu.MemoryTotalBytes.Value)
                : Formatting.Missing;
            GpuTempText = s.Gpu != null && s.Gpu.IsAvailable ? Formatting.Temperature(s.Gpu.TemperatureC) : Formatting.Missing;
            DiskText = s.Disk != null ? Formatting.Percent(s.Disk.ActivePercent, 0) : Formatting.Missing;
            ReadText = s.Disk != null ? Formatting.DiskRate(s.Disk.ReadBytesPerSec) : Formatting.Missing;
            WriteText = s.Disk != null ? Formatting.DiskRate(s.Disk.WriteBytesPerSec) : Formatting.Missing;
        }
    }

    public sealed class InfoItem
    {
        public string Label { get; private set; }
        public string Value { get; private set; }

        public InfoItem(string label, string value)
        {
            Label = label ?? string.Empty;
            Value = string.IsNullOrWhiteSpace(value) ? L.T("Non disponible") : value;
        }
    }

    public sealed class HardwareCard
    {
        public string Title { get; private set; }
        public System.Collections.Generic.List<InfoItem> Items { get; private set; }

        public HardwareCard(string title, System.Collections.Generic.IEnumerable<InfoItem> items)
        {
            Title = title;
            Items = new System.Collections.Generic.List<InfoItem>(items);
        }
    }
}
