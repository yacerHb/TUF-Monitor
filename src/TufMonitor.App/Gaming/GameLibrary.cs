using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TufMonitor.Services;

namespace TufMonitor.Gaming
{
    public sealed class GameEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Steam, Epic ou Manuel.</summary>
        public string Source { get; set; }
        public string InstallDir { get; set; }
        public string ExePath { get; set; }
        public string LaunchUri { get; set; }
        /// <summary>Profil ASUS à appliquer (0 Performance, 1 Turbo, 2 Silencieux), ou null pour ne rien changer.</summary>
        public int? Profile { get; set; }
    }

    public static class GameLibrary
    {
        // Programmes livrés avec les jeux, mais qui ne sont pas le jeu.
        private static readonly string[] NotGames = { "crash", "launcher", "setup", "install", "redist", "vcredist", "dxsetup", "easyanticheat", "battleye", "beservice", "updater", "helper", "report" };

        /// <summary>Valeurs « clé » "valeur" du format VDF/ACF de Steam.</summary>
        public static List<string> VdfValues(string text, string key)
        {
            return Regex.Matches(text ?? string.Empty, "\"" + Regex.Escape(key) + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m => m.Groups[1].Value.Replace("\\\\", "\\")).ToList();
        }

        public static GameEntry ParseSteamManifest(string acf, string libraryPath)
        {
            string id = VdfValues(acf, "appid").FirstOrDefault(), name = VdfValues(acf, "name").FirstOrDefault(), dir = VdfValues(acf, "installdir").FirstOrDefault();
            if (id == null || !Regex.IsMatch(id, @"^\d+$") || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dir)) return null;
            if (id == "228980" || name.IndexOf("Redistributable", StringComparison.OrdinalIgnoreCase) >= 0 || name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase)) return null;
            return new GameEntry
            {
                Id = "steam:" + id, Name = name, Source = "Steam",
                InstallDir = Path.Combine(libraryPath, "steamapps", "common", dir), LaunchUri = "steam://rungameid/" + id
            };
        }

        public sealed class EpicManifest
        {
            public string DisplayName { get; set; }
            public string InstallLocation { get; set; }
            public string LaunchExecutable { get; set; }
            public string AppName { get; set; }
        }

        public static GameEntry ParseEpicManifest(string json)
        {
            EpicManifest m = JsonStore.Deserialize<EpicManifest>(json);
            if (m == null || string.IsNullOrWhiteSpace(m.DisplayName) || string.IsNullOrWhiteSpace(m.InstallLocation) || string.IsNullOrWhiteSpace(m.AppName)) return null;
            return new GameEntry
            {
                Id = "epic:" + m.AppName, Name = m.DisplayName, Source = "Epic", InstallDir = m.InstallLocation,
                LaunchUri = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(m.AppName) + "?action=launch&silent=true"
            };
        }

        /// <summary>Lit les bibliothèques Steam et Epic installées. Lecture seule, sans réseau.</summary>
        public static List<GameEntry> Scan()
        {
            var found = new List<GameEntry>();
            try
            {
                string steam = null;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) if (key != null) steam = key.GetValue("SteamPath") as string;
                if (!string.IsNullOrEmpty(steam))
                {
                    steam = steam.Replace('/', '\\');
                    var libraries = new List<string> { steam };
                    string index = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(index)) libraries.AddRange(VdfValues(File.ReadAllText(index, Encoding.UTF8), "path"));
                    foreach (string library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        string apps = Path.Combine(library, "steamapps");
                        if (!Directory.Exists(apps)) continue;
                        foreach (string acf in Directory.GetFiles(apps, "appmanifest_*.acf")) Add(found, () => ParseSteamManifest(File.ReadAllText(acf, Encoding.UTF8), library));
                    }
                }
            }
            catch (Exception ex) { AppLog.Error("Bibliothèque Steam", ex); }
            try
            {
                string epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(epic))
                    foreach (string item in Directory.GetFiles(epic, "*.item")) Add(found, () => ParseEpicManifest(File.ReadAllText(item, Encoding.UTF8)));
            }
            catch (Exception ex) { AppLog.Error("Bibliothèque Epic", ex); }
            return found;
        }

        private static void Add(List<GameEntry> list, Func<GameEntry> read)
        {
            try
            {
                GameEntry g = read();
                if (g != null && list.All(x => x.Id != g.Id)) list.Add(g);
            }
            catch { /* manifeste illisible : ignoré */ }
        }

        /// <summary>Ajoute les nouveaux jeux et actualise les emplacements, en conservant les réglages de l'utilisateur.</summary>
        public static int Merge(List<GameEntry> current, IEnumerable<GameEntry> scanned)
        {
            int added = 0;
            foreach (GameEntry g in scanned)
            {
                GameEntry existing = current.FirstOrDefault(x => x.Id == g.Id);
                if (existing == null) { current.Add(g); added++; }
                else { existing.Name = g.Name; existing.InstallDir = g.InstallDir; existing.LaunchUri = g.LaunchUri; }
            }
            return added;
        }

        public static GameEntry FromExecutable(string path)
        {
            return new GameEntry { Id = "exe:" + path.ToLowerInvariant(), Name = Path.GetFileNameWithoutExtension(path), Source = "Manuel", ExePath = path, InstallDir = null };
        }

        /// <summary>Associe un processus à un jeu connu : exécutable exact, sinon emplacement d'installation.</summary>
        public static GameEntry Match(IEnumerable<GameEntry> games, string processPath)
        {
            if (string.IsNullOrEmpty(processPath)) return null;
            string file = processPath.Substring(processPath.LastIndexOfAny(new[] { '\\', '/' }) + 1).ToLowerInvariant();
            GameEntry folderMatch = null;
            foreach (GameEntry g in games)
            {
                if (!string.IsNullOrEmpty(g.ExePath) && string.Equals(g.ExePath, processPath, StringComparison.OrdinalIgnoreCase)) return g;
                if (folderMatch != null || string.IsNullOrEmpty(g.InstallDir)) continue;
                string root = g.InstallDir.Replace('/', '\\').TrimEnd('\\') + "\\";
                if (processPath.Replace('/', '\\').StartsWith(root, StringComparison.OrdinalIgnoreCase) && !NotGames.Any(file.Contains)) folderMatch = g;
            }
            return folderMatch;
        }
    }
}
