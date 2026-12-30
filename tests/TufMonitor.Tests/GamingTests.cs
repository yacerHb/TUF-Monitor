using System;
using System.Collections.Generic;
using System.IO;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class FrameStatsTests
    {
        private const long Ms = 10000, Second = 10000000;

        [Test]
        public void SteadySixtyFps_IsMeasured()
        {
            var stats = new FrameStats();
            long t = 100 * Second;
            for (int i = 0; i <= 600; i++) stats.Add(t + i * Second / 60);
            FrameSnapshot s = stats.Read(t + 10 * Second);
            Assert.Close(60, s.Fps, 0.2);
            Assert.Close(16.67, s.FrametimeMs, 0.1);
            Assert.Close(60, s.AverageFps, 0.2);
            Assert.Close(60, s.OnePercentLowFps, 0.5);
            Assert.Close(60, s.MinimumFps, 1);
        }

        [Test]
        public void Stutters_LowerOnePercentLowMoreThanAverage()
        {
            var stats = new FrameStats();
            long t = Second;
            for (int i = 0; i < 1000; i++) { t += i % 50 == 0 ? 50 * Ms : 10 * Ms; stats.Add(t); }
            FrameSnapshot s = stats.Read(t);
            Assert.InRange(s.AverageFps.Value, 90, 95);
            Assert.Close(20, s.OnePercentLowFps, 0.5);
        }

        [Test]
        public void Interruptions_AreExcludedAndStaleValueDisappears()
        {
            var stats = new FrameStats();
            long t = Second;
            for (int i = 0; i < 200; i++) stats.Add(t += 10 * Ms);
            t += 30 * Second; // écran de chargement
            for (int i = 0; i < 200; i++) stats.Add(t += 10 * Ms);
            Assert.Close(100, stats.Read(t).AverageFps, 0.5);
            Assert.Null(stats.Read(t + 4 * Second).Fps);
            Assert.Null(new FrameStats().Read(t).Fps);
        }

        [Test]
        public void Router_FollowsOnePidAndPrefersGraphicsApiOverKernel()
        {
            var router = new PresentRouter();
            router.Follow(42);
            long t = Second;
            for (int i = 0; i < 300; i++)
            {
                t += 10 * Ms;
                router.Add(new PresentEvent { Pid = 42, Timestamp = t, Source = PresentSource.Dxgi, SwapChain = 1 });
                router.Add(new PresentEvent { Pid = 42, Timestamp = t, Source = PresentSource.Kernel });
                router.Add(new PresentEvent { Pid = 42, Timestamp = t + 1, Source = PresentSource.Kernel });
                router.Add(new PresentEvent { Pid = 7, Timestamp = t, Source = PresentSource.Dxgi, SwapChain = 2 });
            }
            string source;
            Assert.Close(100, router.Read(t, out source).Fps, 1);
            Assert.Equal("DXGI", source);
            router.Follow(0);
            Assert.Null(router.Read(t, out source).Fps);
            Assert.Null(source);
        }

        [Test]
        public void PipeRecord_RoundTrips()
        {
            var memory = new MemoryStream();
            var e = new PresentEvent { Pid = 1234, Timestamp = 987654321, Source = PresentSource.D3D9, SwapChain = ulong.MaxValue - 3 };
            PresentFeed.WriteRecord(new BinaryWriter(memory), e);
            Assert.Equal(21L, memory.Length);
            memory.Position = 0;
            Assert.Equal(e, PresentFeed.ReadRecord(new BinaryReader(memory)));
        }
    }

    public sealed class GameLibraryTests
    {
        [Test]
        public void SteamManifest_IsParsedAndToolsAreIgnored()
        {
            const string acf = "\"AppState\"\n{\n\t\"appid\"\t\t\"1174180\"\n\t\"name\"\t\t\"Red Dead Redemption 2\"\n\t\"installdir\"\t\t\"Red Dead Redemption 2\"\n}";
            GameEntry g = GameLibrary.ParseSteamManifest(acf, "D:\\SteamLibrary");
            Assert.Equal("steam:1174180", g.Id);
            Assert.Equal("steam://rungameid/1174180", g.LaunchUri);
            Assert.Null(GameLibrary.ParseSteamManifest(acf.Replace("1174180", "228980"), "D:\\"));
            Assert.Null(GameLibrary.ParseSteamManifest(acf.Replace("1174180", "1&calc"), "D:\\"));
            Assert.SequenceEqual(new[] { "C:\\Steam", "D:\\Jeux" }, GameLibrary.VdfValues("\"path\" \"C:\\\\Steam\"\n\"path\"\t\"D:\\\\Jeux\"", "path"));
        }

        [Test]
        public void EpicManifest_IsParsed()
        {
            GameEntry g = GameLibrary.ParseEpicManifest("{\"FormatVersion\":0,\"DisplayName\":\"Jeu\",\"InstallLocation\":\"C:\\\\Epic\\\\Jeu\",\"AppName\":\"abc\"}");
            Assert.Equal("Jeu", g.Name);
            Assert.Contains("apps/abc?", g.LaunchUri);
        }

        [Test]
        public void Match_UsesFolderBoundaryAndSkipsLaunchers()
        {
            var games = new List<GameEntry>
            {
                new GameEntry { Id = "a", Name = "A", InstallDir = "D:\\Jeux\\Alpha" },
                new GameEntry { Id = "b", Name = "B", ExePath = "D:\\Jeux\\Alpha\\special.exe" }
            };
            Assert.Equal("A", GameLibrary.Match(games, "d:\\jeux\\alpha\\bin\\Alpha.exe").Name);
            Assert.Equal("B", GameLibrary.Match(games, "D:\\Jeux\\Alpha\\special.exe").Name);
            Assert.Null(GameLibrary.Match(games, "D:\\Jeux\\Alpha2\\jeu.exe"));
            Assert.Null(GameLibrary.Match(games, "D:\\Jeux\\Alpha\\UnityCrashHandler64.exe"));
            Assert.Null(GameLibrary.Match(games, null));
        }

        [Test]
        public void Merge_KeepsUserProfile()
        {
            var current = new List<GameEntry> { new GameEntry { Id = "steam:1", Name = "Ancien", Profile = 1 } };
            int added = GameLibrary.Merge(current, new[] { new GameEntry { Id = "steam:1", Name = "Nouveau", InstallDir = "E:\\x" }, new GameEntry { Id = "steam:2", Name = "Autre" } });
            Assert.Equal(1, added);
            Assert.Equal("Nouveau", current[0].Name);
            Assert.Equal<int?>(1, current[0].Profile);
        }

        [Test]
        public void Launch_RejectsUnknownUri()
        {
            Assert.Throws<InvalidOperationException>(() => GamingService.Launch(new GameEntry { Name = "x", LaunchUri = "file:///C:/Windows/System32/calc.exe" }));
            Assert.Throws<FileNotFoundException>(() => GamingService.Launch(new GameEntry { Name = "x", ExePath = "Z:\\absent.exe" }));
        }
    }

    public sealed class GameSessionTests
    {
        private static SystemSnapshot Snap(DateTime t, double? cpu, double? temp)
        {
            var s = new SystemSnapshot { Timestamp = t, CpuTemperatureC = temp };
            s.Cpu.UsagePercent = cpu;
            return s;
        }

        [Test]
        public void Recorder_KeepsMissingSensorsMissing()
        {
            var start = new DateTime(2026, 12, 30, 20, 0, 0);
            var recorder = new SessionRecorder(new GameEntry { Id = "a", Name = "A" }, start);
            recorder.Add(Snap(start.AddMinutes(1), 40, 70));
            recorder.Add(Snap(start.AddMinutes(2), 60, null));
            Assert.Close(50, recorder.Session.AverageCpu);
            Assert.Close(70, recorder.Session.MaximumCpuTemperature);
            Assert.Null(recorder.Session.AverageGpu);
            Assert.Null(recorder.Session.MaximumVramGb);
            Assert.Null(recorder.Session.AverageFps);
            Assert.Close(2, recorder.Session.Minutes);
        }

        [Test]
        public void Store_RoundTripsLimitsAndCompares()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SessionStore(Path.Combine(dir, "sessions.json"));
                Assert.Empty(store.Load());
                var a = new GameSession { Game = "A", Start = new DateTime(2026, 1, 1, 10, 0, 0), End = new DateTime(2026, 1, 1, 11, 0, 0), AverageFps = 60 };
                var b = new GameSession { Game = "A", Start = new DateTime(2026, 1, 2, 10, 0, 0), End = new DateTime(2026, 1, 2, 11, 0, 0), AverageFps = 72.5 };
                store.Add(a); store.Add(b);
                List<GameSession> loaded = store.Load();
                Assert.Equal(2, loaded.Count);
                Assert.Equal(b.Start, loaded[0].Start);
                Assert.Null(loaded[0].OnePercentLowFps);
                Assert.Contains("FPS moyens +12,5", SessionStore.Compare(a, b));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Test]
        public void ThermalAlert_NeedsPersistenceAndRespectsCooldown()
        {
            var alert = new ThermalAlert();
            var t = new DateTime(2026, 1, 1);
            Assert.False(alert.Evaluate(95, 90, t));
            Assert.False(alert.Evaluate(95, 90, t));
            Assert.True(alert.Evaluate(95, 90, t));
            Assert.False(alert.Evaluate(95, 90, t.AddMinutes(1)));
            Assert.True(alert.Evaluate(95, 90, t.AddMinutes(6)));
            Assert.False(alert.Evaluate(null, 90, t.AddMinutes(20)));
        }

        [Test]
        public void ProfileSwitcher_RestoresUnlessUserChanged()
        {
            int? current = 2;
            Func<int?> read = () => current;
            Func<int, bool> apply = v => { current = v; return true; };
            var s = new ProfileSwitcher();
            Assert.Null(s.Enter(1, read, apply));
            Assert.Equal<int?>(1, current);
            Assert.Null(s.Leave(read, apply));
            Assert.Equal<int?>(2, current);
            s.Enter(1, read, apply);
            current = 0; // choix manuel pendant la partie
            Assert.Contains("conservé", s.Leave(read, apply));
            Assert.Equal<int?>(0, current);
            current = null;
            Assert.Contains("illisible", s.Enter(1, read, apply));
        }

        [Test]
        public void Config_ClampsAndSurvivesCorruption()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "config.json");
                var store = new ConfigStore(path);
                Assert.True(store.Value.Gaming.DetectGames);
                store.Value.Gaming.CpuAlertC = 500;
                store.Value.Gaming.Games.Add(new GameEntry { Id = "a", Name = "A", Profile = 1 });
                store.Save();
                var again = new ConfigStore(path);
                Assert.Equal(105, again.Value.Gaming.CpuAlertC);
                Assert.Equal<int?>(1, again.Value.Gaming.Games[0].Profile);
                File.WriteAllText(path, "{\"Gaming\":{\"ShowOverlay\":false}}");
                again = new ConfigStore(path);
                Assert.False(again.Value.Gaming.ShowOverlay);
                Assert.True(again.Value.Gaming.DetectGames, "Une clé absente doit garder sa valeur par défaut.");
                File.WriteAllText(path, "{ cassé");
                Assert.True(new ConfigStore(path).Value.Gaming.DetectGames);
                Assert.True(File.Exists(path + ".invalide"));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
