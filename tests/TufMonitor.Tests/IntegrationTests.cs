using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TufMonitor.Models;
using TufMonitor.Monitoring;

namespace TufMonitor.Tests
{
    /// <summary>Tests d’intégration sur les capteurs réels. Ils n’inventent aucun résultat : un capteur absent est ignoré (SKIP).</summary>
    public sealed class NativeSamplerIntegrationTests
    {
        [Test]
        public void CpuSampler_FirstCallIsBaselineThenNextValueIsInRange()
        {
            var cpu = new CpuSampler();
            Assert.Null(cpu.Sample(), "Le premier appel sert uniquement de référence.");
            Assert.True(cpu.LastCallSucceeded, "GetSystemTimes doit réussir.");
            Thread.Sleep(300);
            double? usage = cpu.Sample();
            Assert.NotNull(usage);
            Assert.InRange(usage.Value, 0.0, 100.0);
            double? frequency = CpuSampler.SampleFrequencyMhz();
            if (frequency.HasValue) Assert.InRange(frequency.Value, 100.0, 10000.0);
        }

        [Test]
        public void MemorySampler_ReportsCoherentPhysicalMemory()
        {
            MemoryMetrics memory = new MemorySampler().Sample();
            Assert.True(memory.IsAvailable);
            Assert.True(memory.TotalBytes > 1024UL * 1024 * 1024, "La mémoire totale doit dépasser 1 Go.");
            Assert.True(memory.UsedBytes + memory.AvailableBytes == memory.TotalBytes, "Utilisée + disponible doit égaler le total.");
            Assert.True(memory.UsedBytes > 0);
            Assert.InRange(memory.UsagePercent, 0.0, 100.0);
        }

        [Test]
        public void ProcessSampler_ReturnsAccessibleProcessesAndCpuDeltas()
        {
            var sampler = new ProcessSampler();
            var first = sampler.Sample();
            Assert.True(first.Count >= 5, "Au moins cinq processus accessibles attendus.");
            Assert.True(first.All(p => !string.IsNullOrWhiteSpace(p.Name)), "Chaque processus doit avoir un nom.");
            Thread.Sleep(400);
            var second = sampler.Sample();
            Assert.True(second.Count >= 5);
            Assert.True(second.Any(p => p.CpuPercent.HasValue), "Un delta CPU doit être calculé au second cycle.");
            Assert.True(second.All(p => p.WorkingSetBytes > 0), "La mémoire de travail doit être positive.");
            Assert.True(second.All(p => !p.CpuPercent.HasValue || (p.CpuPercent.Value >= 0.0 && p.CpuPercent.Value <= 100.0)), "CPU processus borné à 0–100 %.");
            int selfPid = Process.GetCurrentProcess().Id;
            ProcessSample self = second.FirstOrDefault(p => p.Pid == selfPid);
            Assert.NotNull(self, "Le processus de test doit apparaître dans la liste.");
            Assert.True(self.WorkingSetBytes > 1024UL * 1024);
        }

        [Test]
        public void GpuSampler_UsesRealSensorOrReportsUnavailableReason()
        {
            using (var gpu = new GpuSampler())
            {
                if (!gpu.IsAvailable)
                {
                    GpuMetrics unavailable = gpu.Sample();
                    Assert.False(unavailable.IsAvailable);
                    Assert.Null(unavailable.UsagePercent);
                    Assert.Null(unavailable.TemperatureC);
                    Assert.False(string.IsNullOrWhiteSpace(unavailable.UnavailableReason));
                    throw new SkipException("Aucun capteur GPU exploitable : " + gpu.InitializationNote);
                }
                GpuMetrics metrics = gpu.Sample();
                Assert.True(metrics.IsAvailable);
                Assert.False(string.IsNullOrWhiteSpace(metrics.Name));
                Assert.False(string.IsNullOrWhiteSpace(metrics.Source));
                Assert.True(metrics.UsagePercent.HasValue || metrics.TemperatureC.HasValue || metrics.MemoryTotalBytes.HasValue, "Au moins une mesure GPU réelle attendue.");
                if (metrics.UsagePercent.HasValue) Assert.InRange(metrics.UsagePercent.Value, 0.0, 100.0);
                if (metrics.TemperatureC.HasValue) Assert.InRange(metrics.TemperatureC.Value, -20.0, 150.0);
                if (metrics.MemoryTotalBytes.HasValue)
                {
                    Assert.True(metrics.MemoryTotalBytes.Value > 0);
                    if (metrics.MemoryUsedBytes.HasValue) Assert.True(metrics.MemoryUsedBytes.Value <= metrics.MemoryTotalBytes.Value);
                }
                if (metrics.PowerWatts.HasValue) Assert.InRange(metrics.PowerWatts.Value, 0.0, 2000.0);
                if (metrics.Source == "NVML") Assert.False(string.IsNullOrWhiteSpace(metrics.DriverVersion));
            }
        }

        [Test]
        public void PdhMetricsSampler_ReadsDiskActivityAndThroughput()
        {
            using (var pdh = new PdhMetricsSampler())
            {
                if (!pdh.QueryAvailable) throw new SkipException("PDH indisponible sur ce système.");
                Assert.True(pdh.DiskCountersConfigured, "Les compteurs PhysicalDisk doivent être configurés.");
                Thread.Sleep(1200);
                PdhSample sample = pdh.Sample();
                if (!sample.DiskActivePercent.HasValue)
                {
                    Thread.Sleep(700);
                    sample = pdh.Sample();
                }
                Assert.True(sample.DiskActivePercent.HasValue, "Activité disque attendue après deux collectes.");
                Assert.InRange(sample.DiskActivePercent.Value, 0.0, 100.0);
                Assert.True(sample.DiskReadBytesPerSec.HasValue, "Débit de lecture attendu.");
                Assert.True(sample.DiskWriteBytesPerSec.HasValue, "Débit d’écriture attendu.");
                Assert.True(sample.DiskReadBytesPerSec.Value >= 0);
                Assert.True(sample.DiskWriteBytesPerSec.Value >= 0);
            }
        }

        [Test]
        public void PdhMetricsSampler_ReadsAcpiThermalZoneWhenExposed()
        {
            using (var pdh = new PdhMetricsSampler())
            {
                if (!pdh.QueryAvailable || !pdh.ThermalCounterConfigured) throw new SkipException("Compteur de zone thermique ACPI non exposé.");
                double? temperature = null;
                string source = null;
                for (int i = 0; i < 4 && !temperature.HasValue; i++)
                {
                    Thread.Sleep(700);
                    PdhSample sample = pdh.Sample();
                    temperature = sample.Thermal.TemperatureC;
                    source = sample.Thermal.Source;
                }
                if (!temperature.HasValue) throw new SkipException("Zone thermique ACPI exposée mais sans valeur exploitable sur cette machine.");
                Assert.InRange(temperature.Value, -20.0, 150.0);
                Assert.False(string.IsNullOrWhiteSpace(source));
                Assert.Contains("ACPI", source);
            }
        }
    }

    public sealed class HardwareInfoIntegrationTests
    {
        [Test]
        public void LoadBase_ReportsRealMachineCharacteristics()
        {
            HardwareInfo hw = new HardwareInfoProvider().LoadBase();
            Assert.False(string.IsNullOrWhiteSpace(hw.CpuName));
            Assert.True(hw.LogicalProcessors >= 1);
            Assert.True(hw.PhysicalCores >= 1, "Le nombre de cœurs physiques doit être lisible via GetLogicalProcessorInformationEx.");
            Assert.True(hw.PhysicalCores <= hw.LogicalProcessors, "Cœurs physiques <= processeurs logiques.");
            Assert.True(hw.TotalMemoryBytes > 1024UL * 1024 * 1024);
            Assert.True(hw.InstalledMemoryBytes >= hw.TotalMemoryBytes, "La mémoire installée ne peut pas être inférieure à la mémoire utilisable.");
            Assert.False(string.IsNullOrWhiteSpace(hw.OsProductName));
            Assert.False(string.IsNullOrWhiteSpace(hw.OsArchitecture));
            Assert.True(hw.Gpus.Count > 0, "Au moins une carte graphique attendue dans le registre.");
            Assert.True(hw.Volumes.Count > 0, "Au moins un volume fixe attendu.");
            Assert.True(hw.Volumes.All(v => v.TotalBytes > 0 && v.FreeBytes <= v.TotalBytes && v.UsedPercent >= 0.0 && v.UsedPercent <= 100.0));
            Assert.True(hw.BootTime <= DateTime.Now.AddSeconds(5));
            Assert.True(hw.BootTime > DateTime.Now.AddDays(-60), "La date de démarrage doit être plausible.");
        }

        [Test]
        public void WmiEnrichment_NeverInventsDataWhenUnavailable()
        {
            WmiEnrichment wmi = new HardwareInfoProvider().LoadWmiEnrichment();
            Assert.NotNull(wmi);
            if (!wmi.RamDetailsAvailable) Assert.Empty(wmi.RamModules, "WMI indisponible : aucune barrette ne doit être inventée.");
            if (!wmi.DiskDetailsAvailable) Assert.Empty(wmi.PhysicalDisks, "WMI indisponible : aucun disque physique ne doit être inventé.");
            foreach (RamModuleInfo module in wmi.RamModules)
            {
                Assert.True(module.CapacityBytes > 0);
                Assert.False(string.IsNullOrWhiteSpace(module.Locator));
            }
            foreach (PhysicalDiskInfo disk in wmi.PhysicalDisks)
            {
                Assert.True(disk.SizeBytes > 0);
                Assert.False(string.IsNullOrWhiteSpace(disk.Model));
            }
        }
    }
}
