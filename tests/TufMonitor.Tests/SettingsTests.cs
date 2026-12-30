using System;
using System.IO;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class SettingsTests
    {
        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TUF-Monitor-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Test]
        public void AppSettings_DefaultsToOneSecond()
        {
            Assert.Equal(1000, new AppSettings().RefreshIntervalMs);
            Assert.Equal(1000, AppSettings.DefaultRefreshIntervalMs);
        }

        [Test]
        public void AppSettings_AllowedIntervalsAreStable()
        {
            Assert.SequenceEqual(new[] { 500, 1000, 2000, 5000, 10000 }, AppSettings.AllowedRefreshIntervalsMs);
            foreach (int ms in AppSettings.AllowedRefreshIntervalsMs) Assert.True(AppSettings.IsAllowed(ms));
            Assert.False(AppSettings.IsAllowed(750));
            Assert.False(AppSettings.IsAllowed(0));
        }

        [Test]
        public void AppSettings_NormalizeFallsBackToDefault()
        {
            Assert.Equal(500, AppSettings.Normalize(500));
            Assert.Equal(10000, AppSettings.Normalize(10000));
            Assert.Equal(1000, AppSettings.Normalize(750));
            Assert.Equal(1000, AppSettings.Normalize(0));
            Assert.Equal(1000, AppSettings.Normalize(-500));
            Assert.Equal(1000, AppSettings.Normalize(60000));
        }

        [Test]
        public void DefaultPath_IsUnderLocalAppDataTufMonitor()
        {
            string path = new SettingsStore().SettingsPath;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Assert.Equal(Path.Combine(local, "TUFMonitor", "settings.ini"), path);
        }

        [Test]
        public void SettingsStore_RoundTripsAllAllowedIntervalsWithoutBom()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "settings.ini");
                var store = new SettingsStore(path);
                foreach (int ms in AppSettings.AllowedRefreshIntervalsMs)
                {
                    store.Save(new AppSettings { RefreshIntervalMs = ms });
                    Assert.Equal(ms, store.Load().RefreshIntervalMs);
                    byte[] bytes = File.ReadAllBytes(path);
                    Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "Le fichier de réglages ne doit pas contenir de BOM.");
                    Assert.Contains("refreshIntervalMs=" + ms, File.ReadAllText(path));
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void SettingsStore_MissingFileReturnsDefaults()
        {
            string dir = NewTempDir();
            try
            {
                var store = new SettingsStore(Path.Combine(dir, "absent.ini"));
                Assert.Equal(1000, store.Load().RefreshIntervalMs);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void SettingsStore_CorruptFileReturnsDefaults()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "settings.ini");
                File.WriteAllText(path, "refreshIntervalMs=abc\nautreChose=42\nrefreshIntervalMs\n");
                Assert.Equal(1000, new SettingsStore(path).Load().RefreshIntervalMs);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void SettingsStore_ParsesKeyCaseInsensitivelyAndNormalizesValue()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "settings.ini");
                File.WriteAllText(path, "   REFRESHINTERVALMS = 2000   \n");
                Assert.Equal(2000, new SettingsStore(path).Load().RefreshIntervalMs);
                File.WriteAllText(path, "refreshIntervalMs=750\n");
                Assert.Equal(1000, new SettingsStore(path).Load().RefreshIntervalMs);
                File.WriteAllText(path, "refreshIntervalMs=-1\n");
                Assert.Equal(1000, new SettingsStore(path).Load().RefreshIntervalMs);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void SettingsStore_SaveNormalizesInvalidValueAndCreatesNestedDirectory()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "nested", "deeper", "settings.ini");
                var store = new SettingsStore(path);
                store.Save(new AppSettings { RefreshIntervalMs = 1234 });
                Assert.True(File.Exists(path));
                Assert.Contains("refreshIntervalMs=1000", File.ReadAllText(path));
                Assert.Equal(1000, store.Load().RefreshIntervalMs);
                Assert.Throws<ArgumentNullException>(() => store.Save(null));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
