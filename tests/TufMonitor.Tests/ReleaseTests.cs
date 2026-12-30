using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class ReleaseTests
    {
        private static readonly Version Current = new Version(2, 0, 0, 0);

        [Test]
        public void Update_ComparesVersionsAndOnlyOpensProjectPages()
        {
            UpdateInfo newer = UpdateChecker.Parse("{\"tag_name\":\"v2.1.0\",\"html_url\":\"https://github.com/yacerHb/TUF-Monitor/releases/tag/v2.1.0\"}", Current);
            Assert.True(newer.IsNewer);
            Assert.False(UpdateChecker.Parse("{\"tag_name\":\"v2.0\",\"html_url\":\"x\"}", Current).IsNewer);
            Assert.False(UpdateChecker.Parse("{\"tag_name\":\"1.9.9\"}", Current).IsNewer);
            Assert.Null(UpdateChecker.Parse("{\"tag_name\":\"v3.0.0\",\"prerelease\":true}", Current));
            Assert.Null(UpdateChecker.Parse("{\"tag_name\":\"nightly\"}", Current));
            Assert.Equal(UpdateChecker.Project + "releases", UpdateChecker.Parse("{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://malveillant.example/\"}", Current).Url);
        }

        [Test]
        public void PortableMarker_MovesDataNextToProgram()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Assert.True(ConfigStore.ResolveFolder(dir).EndsWith("TUFMonitor", StringComparison.Ordinal));
                File.WriteAllText(Path.Combine(dir, "portable.txt"), "");
                Assert.Equal(Path.Combine(dir, "data"), ConfigStore.ResolveFolder(dir));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void Capabilities_ListOnlyExposedFunctions()
        {
            Assert.Empty(new AsusState().Capabilities());
            var rog = new AsusState { ProfileRaw = 0x10000, CpuFanRaw = 0x10016, MidFanRaw = 0x10020, ChargeRaw = 0x10050 };
            Assert.SequenceEqual(new[] { "Profils", "Ventilateur CPU", "Ventilateur central", "Limite de charge" }, rog.Capabilities());
        }

        /// <summary>Lance le véritable exécutable, vérifie l'instance unique et mesure son empreinte.</summary>
        [Test]
        public void RealExecutable_StartsOnceAndStaysLight()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            if (Process.GetProcessesByName("TUF-Monitor").Length > 0) throw new SkipException("TUF Monitor est déjà ouvert.");
            string exe = typeof(ConfigStore).Assembly.Location;
            using (Process app = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }))
            {
                try
                {
                    Thread.Sleep(12000);
                    Assert.False(app.HasExited, "L'application s'est arrêtée au démarrage.");
                    using (Process second = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }))
                        Assert.True(second.WaitForExit(10000), "Une seconde instance reste ouverte.");
                    app.Refresh();
                    TimeSpan before = app.TotalProcessorTime;
                    var watch = Stopwatch.StartNew();
                    Thread.Sleep(20000);
                    app.Refresh();
                    double cpu = (app.TotalProcessorTime - before).TotalMilliseconds / watch.ElapsedMilliseconds / Environment.ProcessorCount * 100;
                    double memory = app.PrivateMemorySize64 / 1048576.0;
                    Console.WriteLine("  MESURE  empreinte fenêtre ouverte : " + cpu.ToString("F2") + " % CPU (total machine, " + Environment.ProcessorCount + " threads), " + memory.ToString("F0") + " Mo privés, " + (app.WorkingSet64 / 1048576.0).ToString("F0") + " Mo résidents");
                    Assert.InRange(cpu, 0, 6);
                    Assert.InRange(memory, 0, 260);
                    Assert.True(app.CloseMainWindow());
                    Assert.True(app.WaitForExit(10000), "L'application ne se ferme pas.");
                    Assert.Equal(0, app.ExitCode);
                }
                finally { if (!app.HasExited) app.Kill(); }
            }
            using (Process tray = Process.Start(new ProcessStartInfo(exe, AutoStart.Argument) { UseShellExecute = false }))
            {
                Thread.Sleep(10000);
                try
                {
                    tray.Refresh();
                    Assert.False(tray.HasExited, "Le démarrage réduit échoue.");
                    Assert.Equal(IntPtr.Zero, tray.MainWindowHandle, "Aucune fenêtre ne doit être visible.");
                    TimeSpan before = tray.TotalProcessorTime;
                    Thread.Sleep(15000);
                    tray.Refresh();
                    Console.WriteLine("  MESURE  empreinte réduite : " + ((tray.TotalProcessorTime - before).TotalMilliseconds / 15000 / Environment.ProcessorCount * 100).ToString("F2") + " % CPU, " + (tray.PrivateMemorySize64 / 1048576.0).ToString("F0") + " Mo privés");
                }
                finally { tray.Kill(); }
            }
        }
    }
}
