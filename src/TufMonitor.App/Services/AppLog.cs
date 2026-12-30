using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TufMonitor.Services
{
    /// <summary>Journal de diagnostic local, borné à 512 Ko. Aucune donnée n'est envoyée.</summary>
    public static class AppLog
    {
        private const long MaxBytes = 512 * 1024;
        private static readonly object Gate = new object();
        private static readonly Queue<string> Recent = new Queue<string>();
        private static string _lastMessage;
        public static string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TUFMonitor", "logs");

        public static void Error(string context, Exception ex) { Write("ERREUR", context + " : " + ex); }
        public static void Info(string message) { Write("INFO", message); }

        public static string[] Tail() { lock (Gate) return Recent.ToArray(); }

        private static void Write(string level, string message)
        {
            lock (Gate)
            {
                if (message == _lastMessage) return; // une erreur répétée chaque seconde ne remplit pas le disque
                _lastMessage = message;
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + level + "] " + message;
                Recent.Enqueue(line);
                while (Recent.Count > 100) Recent.Dequeue();
                try
                {
                    Directory.CreateDirectory(Folder);
                    string path = Path.Combine(Folder, "tuf-monitor.log");
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        File.Copy(path, path + ".1", true);
                        File.Delete(path);
                    }
                    File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch { /* le journal ne doit jamais perturber l'application */ }
            }
        }
    }
}
