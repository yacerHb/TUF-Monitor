using System;
using TufMonitor.Services;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace TufMonitor.Diagnostics
{
    public sealed class StartupEntry
    {
        public string Name { get; set; }
        public string Command { get; set; }
        public string Location { get; set; }
        public bool Enabled { get; set; }
        /// <summary>Faux pour les entrées de tout l'ordinateur, qui exigent des droits administrateur.</summary>
        public bool CanChange { get; set; }
        internal string ApprovedKey;
    }

    /// <summary>
    /// Programmes lancés à l'ouverture de session. La désactivation utilise la même clé « StartupApproved » que le
    /// Gestionnaire des tâches : rien n'est supprimé et l'opération est réversible des deux côtés.
    /// </summary>
    public static class StartupManager
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        /// <summary>Premier octet pair : activé. Impair : désactivé. Absent : activé.</summary>
        public static bool IsEnabled(byte[] approved) { return approved == null || approved.Length == 0 || (approved[0] & 1) == 0; }

        public static byte[] ApprovedValue(bool enabled, DateTime now)
        {
            var data = new byte[12];
            data[0] = (byte)(enabled ? 2 : 3);
            if (!enabled) BitConverter.GetBytes(now.ToFileTimeUtc()).CopyTo(data, 4);
            return data;
        }

        public static List<StartupEntry> Read()
        {
            var list = new List<StartupEntry>();
            FromRegistry(list, Registry.CurrentUser, Run, "Run", L.T("Utilisateur"), true);
            FromRegistry(list, Registry.LocalMachine, Run, "Run", L.T("Ordinateur"), false);
            FromRegistry(list, Registry.LocalMachine, Run32, "Run32", L.T("Ordinateur (32 bits)"), false);
            FromFolder(list, Registry.CurrentUser, Environment.SpecialFolder.Startup, L.T("Dossier Démarrage"), true);
            FromFolder(list, Registry.LocalMachine, Environment.SpecialFolder.CommonStartup, L.T("Dossier commun"), false);
            return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static byte[] ApprovedBytes(RegistryKey root, string group, string name)
        {
            try { using (RegistryKey key = root.OpenSubKey(Approved + group)) return key == null ? null : key.GetValue(name) as byte[]; }
            catch { return null; }
        }

        private static void FromRegistry(List<StartupEntry> list, RegistryKey root, string path, string group, string location, bool canChange)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        string command = Convert.ToString(key.GetValue(name));
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command)) continue;
                        list.Add(new StartupEntry { Name = name, Command = command, Location = location, CanChange = canChange, ApprovedKey = group, Enabled = IsEnabled(ApprovedBytes(root, group, name)) });
                    }
                }
            }
            catch { /* clé inaccessible : simplement absente de la liste */ }
        }

        private static void FromFolder(List<StartupEntry> list, RegistryKey root, Environment.SpecialFolder folder, string location, bool canChange)
        {
            try
            {
                string path = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
                foreach (string file in Directory.GetFiles(path))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StartupEntry { Name = name, Command = file, Location = location, CanChange = canChange, ApprovedKey = "StartupFolder", Enabled = IsEnabled(ApprovedBytes(root, "StartupFolder", name)) });
                }
            }
            catch { }
        }

        public static void SetEnabled(StartupEntry entry, bool enabled)
        {
            if (!entry.CanChange) throw new InvalidOperationException(L.T("Cette entrée concerne tout l'ordinateur : utilisez le Gestionnaire des tâches."));
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Approved + entry.ApprovedKey))
                key.SetValue(entry.Name, ApprovedValue(enabled, DateTime.UtcNow), RegistryValueKind.Binary);
            entry.Enabled = enabled;
        }
    }
}
