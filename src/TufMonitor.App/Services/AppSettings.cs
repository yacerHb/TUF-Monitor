using System;
using System.IO;
using System.Text;

namespace TufMonitor.Services
{
    public sealed class AppSettings
    {
        public const int DefaultRefreshIntervalMs = 1000;
        public static readonly int[] AllowedRefreshIntervalsMs = { 500, 1000, 2000, 5000, 10000 };

        public int RefreshIntervalMs { get; set; }

        public AppSettings()
        {
            RefreshIntervalMs = DefaultRefreshIntervalMs;
        }

        public static bool IsAllowed(int milliseconds)
        {
            foreach (int allowed in AllowedRefreshIntervalsMs)
            {
                if (allowed == milliseconds) return true;
            }
            return false;
        }

        public static int Normalize(int milliseconds)
        {
            return IsAllowed(milliseconds) ? milliseconds : DefaultRefreshIntervalMs;
        }
    }

    /// <summary>Réglages persistés dans %LOCALAPPDATA%\TUFMonitor\settings.ini, sans registre ni droits particuliers.</summary>
    public sealed class SettingsStore
    {
        public const string DefaultFolderName = "TUFMonitor";
        public const string DefaultFileName = "settings.ini";
        private const string IntervalKey = "refreshIntervalMs";

        public string SettingsPath { get; private set; }

        public SettingsStore(string settingsPath = null)
        {
            if (!string.IsNullOrWhiteSpace(settingsPath))
            {
                SettingsPath = settingsPath;
            }
            else
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                SettingsPath = Path.Combine(local, DefaultFolderName, DefaultFileName);
            }
        }

        public AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return settings;
                foreach (string raw in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (!string.Equals(key, IntervalKey, StringComparison.OrdinalIgnoreCase)) continue;
                    int parsed;
                    if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out parsed))
                    {
                        settings.RefreshIntervalMs = AppSettings.Normalize(parsed);
                    }
                }
            }
            catch
            {
                // Un fichier illisible ne doit jamais empêcher l’application de démarrer.
                return new AppSettings();
            }
            return settings;
        }

        public void Save(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            string directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            int normalized = AppSettings.Normalize(settings.RefreshIntervalMs);
            string content = IntervalKey + "=" + normalized.ToString(System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine;
            File.WriteAllText(SettingsPath, content, new UTF8Encoding(false));
        }
    }
}
