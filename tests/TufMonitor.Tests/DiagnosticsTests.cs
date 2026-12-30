using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TufMonitor.Diagnostics;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class DiagnosticsTests
    {
        private static SystemSnapshot Snap(double? cpu = 10, double? temp = 50, double? mhz = 4000, double? limit = 100, ulong? gpu = 0)
        {
            var s = new SystemSnapshot { Timestamp = DateTime.Now, CpuTemperatureC = temp, Gpu = new GpuMetrics { IsAvailable = true, ThrottleReasons = gpu } };
            s.Cpu.UsagePercent = cpu; s.Cpu.FrequencyMhz = mhz; s.Cpu.PerformanceLimitPercent = limit;
            s.Memory = new MemoryMetrics { IsAvailable = true, UsagePercent = 50, TotalBytes = 16UL << 30, UsedBytes = 8UL << 30 };
            return s;
        }

        [Test]
        public void StartupApproval_UsesTaskManagerFormat()
        {
            Assert.True(StartupManager.IsEnabled(null));
            Assert.True(StartupManager.IsEnabled(new byte[] { 2, 0, 0 }));
            Assert.True(StartupManager.IsEnabled(new byte[] { 6, 0, 0 }));
            Assert.False(StartupManager.IsEnabled(new byte[] { 3, 0, 0 }));
            byte[] off = StartupManager.ApprovedValue(false, DateTime.UtcNow);
            Assert.Equal(12, off.Length);
            Assert.False(StartupManager.IsEnabled(off));
            Assert.True(StartupManager.IsEnabled(StartupManager.ApprovedValue(true, DateTime.UtcNow)));
            Assert.Throws<InvalidOperationException>(() => StartupManager.SetEnabled(new StartupEntry { CanChange = false }, false));
        }

        [Test]
        public void NvmeLog_IsDecodedAndEmptyLogRejected()
        {
            var log = new byte[512];
            BitConverter.GetBytes((ushort)315).CopyTo(log, 1);
            log[3] = 100; log[4] = 10; log[5] = 7;
            BitConverter.GetBytes(20000000UL).CopyTo(log, 48);
            BitConverter.GetBytes(1234UL).CopyTo(log, 128);
            var d = new DriveHealth();
            StorageHealth.DecodeNvme(d, log);
            Assert.Equal<int?>(42, d.TemperatureC);
            Assert.Equal<int?>(93, d.RemainingLife);
            Assert.Close(10.24, d.WrittenTb, 0.001);
            Assert.Equal<ulong?>(1234, d.PowerOnHours);
            var empty = new DriveHealth();
            StorageHealth.DecodeNvme(empty, new byte[512]);
            Assert.False(empty.NvmeLogAvailable);
            Assert.Null(empty.RemainingLife);
        }

        [Test]
        public void Throttling_DistinguishesUnknownFromNone()
        {
            Assert.Null(Throttling.Gpu(null));
            Assert.Empty(Throttling.Gpu(1));
            Assert.SequenceEqual(new[] { "température", "limite de puissance" }, Throttling.Gpu(0x24));
            Assert.Equal(string.Empty, Throttling.Cpu(Enumerable.Repeat(Snap(), 20), 2500));
            Assert.Null(Throttling.Cpu(Enumerable.Repeat(Snap(temp: null, limit: null), 20), 2500));
            Assert.Contains("plafonné", Throttling.Cpu(Enumerable.Repeat(Snap(limit: 70), 6), 2500));
            Assert.Contains("probable", Throttling.Cpu(Enumerable.Repeat(Snap(cpu: 95, temp: 96, mhz: 2200), 6), 2500));
        }

        [Test]
        public void Analyzer_ReportsProblemsBySeverityAndStaysQuietOtherwise()
        {
            var data = new DiagnosticData { Recent = Enumerable.Repeat(Snap(), 10).ToArray(), BaseMhz = 2500 };
            Assert.Equal("Rien à signaler", DiagnosticAnalyzer.Analyze(data).Single().Title);
            data.Drives.Add(new DriveHealth { Model = "SSD", CriticalWarning = 1 });
            data.Battery = new BatteryState { DesignMwh = 48000, FullMwh = 24000 };
            data.Recent = Enumerable.Repeat(Snap(gpu: 0x40), 10).ToArray();
            List<Finding> f = DiagnosticAnalyzer.Analyze(data);
            Assert.Equal(Severity.Critical, f[0].Level);
            Assert.True(f.Any(x => x.Title == "Batterie usée"));
            Assert.True(f.Any(x => x.Title.Contains("graphique")));
        }

        [Test]
        public void Report_EscapesContentAndOmitsPersonalData()
        {
            var data = new DiagnosticData { Recent = new[] { Snap(temp: null) } };
            data.Startup.Add(new StartupEntry { Name = "<script>alert(1)</script>", Command = @"C:\Users\Secret\app.exe", Location = "Utilisateur", Enabled = true });
            data.Interfaces.Add(new InterfaceInfo { Address = "192.168.1.77" });
            string html = DiagnosticReport.Html(data, DiagnosticAnalyzer.Analyze(data), null, DateTime.Now);
            Assert.DoesNotContain("<script>", html);
            Assert.DoesNotContain("Secret", html);
            Assert.DoesNotContain("192.168.1.77", html);
            Assert.Contains("Rien &#224; signaler", html);
        }

        [Test]
        public void ProtectedProcesses_CannotBeClosed()
        {
            foreach (string name in new[] { "lsass.exe", "CSRSS", "svchost.exe", "TUF-Monitor.exe", "explorer.exe", "", null }) Assert.True(ProcessControl.IsProtectedName(name), name);
            Assert.False(ProcessControl.IsProtectedName("notepad.exe"));
            Assert.Throws<InvalidOperationException>(() => ProcessControl.Close(4, "System", true));
        }

        [Test]
        public void NetworkMath_HandlesLossAndCounterReset()
        {
            PingResult p = PingResult.From("x", new long?[] { 10, null, 20, 10 });
            Assert.Close(25, p.LossPercent); Assert.Close(13.333, p.AverageMs, 0.01); Assert.Close(10, p.JitterMs);
            Assert.Null(PingResult.From("x", new long?[] { null, null }).AverageMs);
            Assert.Close(500, NetworkProbe.Rate(1000, 2000, 2));
            Assert.Null(NetworkProbe.Rate(2000, 1000, 2));
        }

        [Test]
        public void ProcessSortAndGpuAttribution()
        {
            Dictionary<int, double> gpu = GpuProcessAggregator.ByProcess(new[]
            {
                new KeyValuePair<string, double>("pid_10_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 40), new KeyValuePair<string, double>("pid_10_luid_0x0_0x1_phys_0_eng_1_engtype_Copy", 15),
                new KeyValuePair<string, double>("bizarre", 99)
            });
            Assert.Equal(1, gpu.Count); Assert.Close(40, gpu[10]);
            var list = new[] { new ProcessSample { Name = "a", CpuPercent = 50, WorkingSetBytes = 1, GpuPercent = 0 }, new ProcessSample { Name = "b", CpuPercent = 1, WorkingSetBytes = 9, GpuPercent = 5 } };
            Assert.Equal("a", ProcessListFilter.Apply(list, "")[0].Name);
            Assert.Equal("b", ProcessListFilter.Apply(list, "", 10, "ram")[0].Name);
            Assert.Equal("b", ProcessListFilter.Apply(list, "", 10, "gpu")[0].Name);
        }

        [Test]
        public void BatteryLog_KeepsOnePointPerDay()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var log = new BatteryLog(Path.Combine(dir, "b.json"));
                var b = new BatteryState { DesignMwh = 48000, FullMwh = 41000, CycleCount = 300 };
                var day = new DateTime(2026, 12, 30, 8, 0, 0);
                Assert.True(log.Record(b, day)); Assert.False(log.Record(b, day.AddHours(9))); Assert.True(log.Record(b, day.AddDays(1)));
                Assert.False(log.Record(new BatteryState(), day.AddDays(2)));
                Assert.Equal(2, log.Load().Count);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Test]
        public void RealMachine_InventoriesAreReadable()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            List<ServiceEntry> services = ServiceInspector.Read();
            Assert.True(services.Any(s => s.Running), "Aucun service lu.");
            List<DriveHealth> drives = StorageHealth.Read();
            Assert.True(drives.Count > 0, "Aucun disque lu.");
            List<StartupEntry> startup = StartupManager.Read();
            var probe = new NetworkProbe();
            probe.Read();
            System.Threading.Thread.Sleep(300);
            List<InterfaceInfo> net = probe.Read();
            Assert.True(net.Count > 0 && net[0].DownBytesPerSecond.HasValue);
            Console.WriteLine("  MESURE  " + services.Count + " services · " + startup.Count + " démarrages · disque « " + drives[0].Model + " » " + drives[0].Bus + ", état " + (drives[0].WindowsStatus ?? "—") + ", journal NVMe " + (drives[0].NvmeLogAvailable ? "lu" : "non exposé") + " · " + NetworkProbe.Connections().Count + " applications connectées");
        }

        [Test]
        public void Startup_DisableIsReversible()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", name = "TUFMonitorTest";
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run)) key.SetValue(name, "notepad.exe");
            try
            {
                StartupEntry e = StartupManager.Read().Single(x => x.Name == name);
                Assert.True(e.Enabled && e.CanChange);
                StartupManager.SetEnabled(e, false);
                Assert.False(StartupManager.Read().Single(x => x.Name == name).Enabled);
                StartupManager.SetEnabled(e, true);
                Assert.True(StartupManager.Read().Single(x => x.Name == name).Enabled);
            }
            finally
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run)) key.DeleteValue(name, false);
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) key.DeleteValue(name, false);
            }
        }

        [Test]
        public void CloseProcess_KillsOnlyRequestedProcess()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                Assert.Contains("liste a changé", ProcessControl.Close(p.Id, "autre.exe", true));
                Assert.False(p.HasExited);
                Assert.Contains("arrêté", ProcessControl.Close(p.Id, "PING.EXE", true));
                Assert.True(p.WaitForExit(3000));
            }
        }
    }
}
