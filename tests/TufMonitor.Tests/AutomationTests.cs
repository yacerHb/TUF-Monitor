using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TufMonitor.Automation;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class RuleEngineTests
    {
        private static readonly DateTime T = new DateTime(2026, 12, 30, 20, 0, 0);
        private static Rule On(string trigger, string parameter = null) { return new Rule { Name = trigger, Enabled = true, Trigger = trigger, Parameter = parameter }; }
        private static int Fire(RuleEngine e, Rule r, AutomationContext c, bool paused = false) { return e.Evaluate(new[] { r }, c, paused).Count; }

        [Test]
        public void StartupNeverFires_ThenEdgesDo()
        {
            var e = new RuleEngine();
            Rule r = On(Triggers.AcDisconnected);
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T, OnAc = false }), "Le démarrage sur batterie ne doit rien déclencher.");
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T.AddSeconds(1), OnAc = true }));
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T.AddSeconds(2), OnAc = null }), "Un état inconnu ne déclenche rien.");
            Assert.Equal(1, Fire(e, r, new AutomationContext { Now = T.AddSeconds(3), OnAc = false }));
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T.AddSeconds(4), OnAc = false }));
        }

        [Test]
        public void GameAndApplicationTransitions()
        {
            var e = new RuleEngine();
            var rules = new[] { On(Triggers.GameStarted), On(Triggers.GameStopped), On(Triggers.AppStarted, "Code.exe"), On(Triggers.AppStopped, "code") };
            Func<int, string, string[], string[]> step = (s, game, p) => e.Evaluate(rules, new AutomationContext { Now = T.AddSeconds(s), Game = game, Processes = new HashSet<string>(p, StringComparer.OrdinalIgnoreCase) }, false).Select(r => r.Trigger).ToArray();
            Assert.Empty(step(0, null, new string[0]));
            Assert.SequenceEqual(new[] { Triggers.GameStarted, Triggers.AppStarted }, step(20, "Jeu", new[] { "code" }));
            Assert.SequenceEqual(new[] { Triggers.GameStopped, Triggers.AppStopped }, step(40, null, new string[0]));
        }

        [Test]
        public void Temperature_HasHysteresisAndMinimumInterval()
        {
            var e = new RuleEngine();
            Rule r = On(Triggers.CpuAbove, "90");
            Func<int, double?, int> at = (s, t) => Fire(e, r, new AutomationContext { Now = T.AddSeconds(s), CpuTemperature = t });
            Assert.Equal(0, at(0, 60)); Assert.Equal(1, at(20, 91)); Assert.Equal(0, at(40, 88));
            Assert.Equal(0, at(60, 91), "88 °C reste dans l'hystérésis.");
            Assert.Equal(0, at(80, 80)); Assert.Equal(1, at(100, 92));
            Assert.Equal(0, at(103, 70)); Assert.Equal(0, at(105, 95), "Dix secondes minimum entre deux déclenchements.");
        }

        [Test]
        public void TimeOfDay_FiresOnceAcrossMidnightAndNotAfterSleep()
        {
            var e = new RuleEngine();
            Rule r = On(Triggers.Time, "0:00");
            DateTime midnight = T.Date.AddDays(1);
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = midnight.AddSeconds(-2) }));
            Assert.Equal(1, Fire(e, r, new AutomationContext { Now = midnight.AddSeconds(1) }));
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = midnight.AddSeconds(20) }));
            var late = new RuleEngine();
            Rule bed = On(Triggers.Time, "23:00");
            Fire(late, bed, new AutomationContext { Now = T });
            Assert.Equal(0, Fire(late, bed, new AutomationContext { Now = T.AddHours(5) }), "Une heure passée pendant la veille n'est pas rattrapée.");
        }

        [Test]
        public void WindowPauseAndDisabledRules_DoNotFire()
        {
            Assert.True(RuleEngine.InWindow(new Rule { From = "22:00", To = "6:00" }, T.Date.AddHours(23)));
            Assert.True(RuleEngine.InWindow(new Rule { From = "22:00", To = "6:00" }, T.Date.AddHours(3)));
            Assert.False(RuleEngine.InWindow(new Rule { From = "22:00", To = "6:00" }, T.Date.AddHours(12)));
            Assert.True(RuleEngine.InWindow(new Rule { From = "", To = null }, T));
            var e = new RuleEngine();
            Rule r = On(Triggers.AcConnected);
            Fire(e, r, new AutomationContext { Now = T, OnAc = false });
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T.AddSeconds(20), OnAc = true }, true));
            Fire(e, r, new AutomationContext { Now = T.AddSeconds(40), OnAc = false });
            r.Enabled = false;
            Assert.Equal(0, Fire(e, r, new AutomationContext { Now = T.AddSeconds(60), OnAc = true }));
        }

        [Test]
        public void BatteryAndIdle_RequireValidData()
        {
            var e = new RuleEngine();
            Rule low = On(Triggers.BatteryBelow, "20"), bad = On(Triggers.BatteryBelow, "abc"), idle = On(Triggers.Idle, "10");
            Func<int, int?, bool?, double, int> at = (s, b, ac, i) => e.Evaluate(new[] { low, bad, idle }, new AutomationContext { Now = T.AddSeconds(s), Battery = b, OnAc = ac, IdleMinutes = i }, false).Count;
            Assert.Equal(0, at(0, 30, false, 0)); Assert.Equal(0, at(20, 15, true, 0)); Assert.Equal(1, at(40, 15, false, 0)); Assert.Equal(1, at(60, 15, false, 11));
        }

        [Test]
        public void Hotkeys_ParseAndRejectUnsafeCombinations()
        {
            uint m, k;
            Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F1", out m, out k));
            Assert.Equal(3u, m); Assert.Equal(0x70u, k);
            Assert.True(HotkeyParser.TryParse("Ctrl + Maj + Haut", out m, out k));
            foreach (string bad in new[] { "A", "Maj+A", "Ctrl", "Ctrl+Alt", "Ctrl+A+B", "Ctrl+F12", "Ctrl+é", "", null }) Assert.False(HotkeyParser.TryParse(bad, out m, out k), bad);
        }
    }

    public sealed class ActionRunnerTests
    {
        private sealed class Target : IActionTarget
        {
            public int? Profile = 2, Brightness = 80, Volume = 50;
            public bool? Muted = false;
            public readonly List<string> Log = new List<string>();
            public readonly List<Scene> Scenes = AutomationConfig.DefaultScenes();
            public int? ReadProfile() { return Profile; }
            public string SetProfile(int v) { if (!Profile.HasValue) return "Profil non exposé par le firmware"; Profile = v; return null; }
            public int? ReadBrightness() { return Brightness; }
            public void SetBrightness(int p) { Brightness = p; }
            public int? ReadVolume() { return Volume; }
            public void SetVolume(int p) { Volume = p; }
            public bool? ReadMuted() { return Muted; }
            public void SetMuted(bool m) { Muted = m; }
            public string SetKeyboard(int l) { Log.Add("clavier" + l); return null; }
            public void Media(string k) { Log.Add(k); }
            public string SetPowerPlan(string p) { Log.Add(p); return null; }
            public void Notify(string t) { Log.Add(t); }
            public void Lock() { throw new InvalidOperationException("refus"); }
            public void ToggleOverlay() { }
            public bool TogglePause() { return true; }
            public Scene FindScene(string id) { return Scenes.FirstOrDefault(s => s.Id == id); }
        }
        private static RuleAction A(string t, string v = null) { return new RuleAction(t, v); }

        [Test]
        public void Previous_RestoresOnceAndOnlyIfKnown()
        {
            var t = new Target(); var r = new ActionRunner(t);
            Assert.Contains("aucun état précédent", r.Run(new[] { A(Actions.Profile, "previous") }));
            r.Run(new[] { A(Actions.Profile, "0"), A(Actions.Brightness, "20") });
            Assert.Equal<int?>(0, t.Profile);
            r.Run(new[] { A(Actions.Profile, "previous"), A(Actions.Brightness, "previous") });
            Assert.Equal<int?>(2, t.Profile); Assert.Equal<int?>(80, t.Brightness);
        }

        [Test]
        public void SceneRunsWithoutNestingAndReportsFailures()
        {
            var t = new Target { Profile = null }; var r = new ActionRunner(t);
            string result = r.Run(new[] { A(Actions.Scene, "night"), A(Actions.Lock), A(Actions.Volume, "500"), A("Format", "C:") });
            Assert.Contains("Profil non exposé", result); Assert.Contains("Luminosité 25 %", result);
            Assert.Contains("échec (refus)", result); Assert.Contains("valeur invalide", result); Assert.Contains("inconnue", result);
            Assert.Equal<int?>(15, t.Volume);
            t.Scenes[0].Actions = new List<RuleAction> { A(Actions.Scene, "study") };
            Assert.Contains("imbriqué", r.Run(new[] { A(Actions.Scene, "study") }));
        }

        [Test]
        public void Steps_AreBounded()
        {
            var t = new Target { Volume = 98, Brightness = 8 }; var r = new ActionRunner(t);
            r.Run(new[] { A(Actions.VolumeStep, "5"), A(Actions.BrightnessStep, "-10"), A(Actions.Mute) });
            Assert.Equal<int?>(100, t.Volume); Assert.Equal<int?>(5, t.Brightness); Assert.Equal<bool?>(true, t.Muted);
        }

        [Test]
        public void DefaultsAreDisabledAndExcludePowerActions()
        {
            AutomationConfig c = new AutomationConfig().Normalize();
            Assert.Equal(9, c.Rules.Count);
            Assert.True(c.Rules.All(x => !x.Enabled));
            Assert.Equal(4, c.Scenes.Count);
            c.Rules[0].Actions.Add(A("Shutdown", "1"));
            c.Normalize();
            Assert.False(c.Rules[0].Actions.Any(a => a.Type == "Shutdown"), "Une action critique ajoutée à la main doit être retirée.");
            c.Rules.Clear();
            Assert.Equal(0, JsonStore.Deserialize<AppConfig>(JsonStore.Serialize(new AppConfig { Automation = c })).Normalize().Automation.Rules.Count, "Des règles supprimées ne reviennent pas.");
        }

        [Test]
        public void Journal_PersistsNewestFirstAndIsBounded()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(dir, "j.json");
                var j = new Journal(path);
                for (int i = 0; i < Journal.Maximum + 5; i++) j.Add("Règle " + i, "ok", new DateTime(2026, 1, 1).AddMinutes(i));
                JournalEntry[] read = new Journal(path).Read();
                Assert.Equal(Journal.Maximum, read.Length);
                Assert.Equal("Règle " + (Journal.Maximum + 4), read[0].Rule);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
