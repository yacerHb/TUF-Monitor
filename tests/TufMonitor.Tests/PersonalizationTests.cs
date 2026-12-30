using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Remote;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class PersonalizationTests
    {
        [Test]
        public void EveryThemeAndAccent_StaysReadable()
        {
            foreach (string theme in ThemePalette.Themes)
                foreach (string accent in ThemePalette.Accents.Values.Concat(new[] { null, "#000000", "#FFFFFF", "#111923" }))
                {
                    Dictionary<string, int> p = ThemePalette.Build(theme, accent);
                    string context = theme + " " + accent;
                    Assert.True(ThemePalette.Contrast(p["TextPrimary"], p["Surface"]) >= 7, context);
                    Assert.True(ThemePalette.Contrast(p["TextSecondary"], p["Surface"]) >= 4.5, context);
                    Assert.True(ThemePalette.Contrast(p["AccentCyan"], p["Surface"]) >= 3, context + " : accent illisible");
                    Assert.True(ThemePalette.Contrast(p["OnAccent"], p["AccentCyan"]) >= 3, context + " : bouton illisible");
                }
            Assert.Equal(0x22D3EE, ThemePalette.Build("dark", null)["AccentCyan"], "Le thème d'origine doit garder son cyan.");
        }

        [Test]
        public void Localizer_TranslatesFragmentsAndKeepsUnknownText()
        {
            try
            {
                L.Use("en");
                Assert.Equal("Dashboard", L.T("Tableau de bord"));
                Assert.Equal(" Health ", L.T(" Santé "));
                Assert.Equal("texte inconnu", L.T("texte inconnu"));
                Assert.Equal("1.5 GB", Formatting.Bytes(1.5 * 1073741824.0, 1));
                Assert.Equal("12%", Formatting.Percent(12));
                foreach (var pair in L.LoadTable())
                {
                    Assert.True(pair.Value.Length > 0, "Traduction vide : " + pair.Key);
                    Assert.Equal(pair.Key.Count(c => c == '{'), pair.Value.Count(c => c == '{'), "Paramètres différents : " + pair.Key);
                }
            }
            finally { L.Use("fr"); }
            Assert.Equal("Tableau de bord", L.T("Tableau de bord"));
            Assert.Equal("1,5 Go", Formatting.Bytes(1.5 * 1073741824.0, 1));
        }

        [Test]
        public void RemotePage_IsFullyTranslated()
        {
            const string source = "<html lang=\"fr\"><b>Associer</b><script>setState('Connecté à '+pc);toast('Commande non transmise.');</script>";
            Assert.Equal(source, Encoding.UTF8.GetString(RemoteApi.Translate(Encoding.UTF8.GetBytes(source))));
            try
            {
                L.Use("en");
                string page = Encoding.UTF8.GetString(RemoteApi.Translate(Encoding.UTF8.GetBytes(source)));
                Assert.Equal("<html lang=\"en\"><b>Pair</b><script>setState('Connected to '+pc);toast('Command not sent.');</script>", page);
            }
            finally { L.Use("fr"); }
        }

        [Test]
        public void Appearance_IsNormalized()
        {
            var a = new AppearanceConfig { Theme = "arc-en-ciel", Accent = "rouge", Language = "de", Cards = new List<string> { "gpu", "gpu", "inconnu" }, Widgets = new List<WidgetConfig> { new WidgetConfig { Kind = "cpu" }, new WidgetConfig { Kind = "cpu" }, null } }.Normalize();
            Assert.Equal("dark", a.Theme); Assert.Null(a.Accent); Assert.Equal("fr", a.Language);
            Assert.SequenceEqual(new[] { "gpu" }, a.Cards);
            Assert.Equal(1, a.Widgets.Count);
        }

        [Test]
        public void ImportExport_KeepsSettingsAndDisablesRemote()
        {
            var config = new AppConfig().Normalize();
            config.Appearance.Theme = "purple";
            config.Remote.Enabled = true;
            config.Remote.Apps.Add(new RemoteApp { Id = "x", Name = "X", Path = "C:\\x.exe" });
            config.Notifications.Alerts.First(x => x.Kind == "BatteryHigh").Message = "Débranche-moi";
            int programs;
            AppConfig read = ConfigStore.ReadImport(JsonStore.Serialize(config), out programs);
            Assert.Equal("purple", read.Appearance.Theme);
            Assert.False(read.Remote.Enabled, "Un import ne doit jamais ouvrir le serveur.");
            Assert.Equal(1, programs);
            Assert.Equal("Débranche-moi", read.Notifications.Alerts.First(x => x.Kind == "BatteryHigh").Message);
            Assert.Throws<System.Runtime.Serialization.SerializationException>(() => ConfigStore.ReadImport("pas du json", out programs));
        }

        [Test]
        public void SystemAlerts_FireOnceThenWait()
        {
            var alerts = new SystemAlerts();
            var low = new[] { new AlertConfig { Kind = "BatteryLow", Enabled = true, Threshold = 20 } };
            var t = new DateTime(2026, 1, 1);
            Func<int, int?, bool, int> at = (minutes, percent, ac) => alerts.Evaluate(low, new SystemSnapshot { Timestamp = t.AddMinutes(minutes) }, new BatteryState { Percent = percent, OnAc = ac }).Count;
            Assert.Equal(1, at(0, 18, false)); Assert.Equal(0, at(1, 17, false)); Assert.Equal(0, at(2, 17, true));
            Assert.Equal(0, at(3, 17, false), "Pas de répétition avant trente minutes.");
            at(4, 17, true);
            Assert.Equal(1, at(40, 15, false)); Assert.Equal(0, at(41, null, false));
        }

        [Test]
        public void AutoStart_CanBeSetAndRemoved()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new SkipException("Windows requis.");
            if (AutoStart.Enabled) throw new SkipException("Déjà configuré sur ce PC : non modifié.");
            AutoStart.Set(true, @"C:\Test\TUF-Monitor.exe");
            try { Assert.True(AutoStart.Enabled); } finally { AutoStart.Set(false, null); }
            Assert.False(AutoStart.Enabled);
        }
    }
}
