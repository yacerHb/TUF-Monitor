using System;
using TufMonitor.Services;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace TufMonitor.Diagnostics
{
    /// <summary>Fermeture de processus, toujours à la demande et confirmée. Les processus vitaux sont refusés.</summary>
    public static class ProcessControl
    {
        private static readonly string[] Protected =
        {
            "system", "idle", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost", "explorer",
            "msmpeng", "nissrv", "securityhealthservice", "audiodg", "sihost", "conhost", "memory compression", "secure system", "spoolsv", "nvdisplay.container", "tuf-monitor"
        };

        public static bool IsProtectedName(string name)
        {
            string n = (name ?? string.Empty).Trim().ToLowerInvariant();
            if (n.EndsWith(".exe", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 4);
            return n.Length == 0 || Protected.Contains(n);
        }

        /// <summary>force = false : demande de fermeture normale (l'application peut proposer d'enregistrer).</summary>
        public static string Close(int pid, string expectedName, bool force)
        {
            if (IsProtectedName(expectedName)) throw new InvalidOperationException(L.T("Processus nécessaire à Windows ou à TUF Monitor : fermeture refusée."));
            Process p;
            try { p = Process.GetProcessById(pid); } catch (ArgumentException) { return L.T("Le processus est déjà terminé."); }
            using (p)
            {
                // Le PID a pu être réattribué depuis l'affichage de la liste.
                string name = expectedName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? expectedName.Substring(0, expectedName.Length - 4) : expectedName;
                if (!p.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase)) return L.T("La liste a changé. Réessayez.");
                bool critical;
                try { if (IsProcessCritical(p.Handle, out critical) && critical) throw new InvalidOperationException(L.T("Windows signale ce processus comme critique : fermeture refusée.")); }
                catch (Win32Exception) { throw new InvalidOperationException(L.T("Accès refusé : ce processus appartient au système ou à un administrateur.")); }
                if (!force) return p.CloseMainWindow() ? L.T("Fermeture demandée à ") + name + "." : name + L.T(" n'a pas de fenêtre. Utilisez « Forcer l'arrêt » si nécessaire.");
                p.Kill();
                return p.WaitForExit(3000) ? name + L.T(" arrêté.") : L.T("Arrêt demandé, en attente de Windows.");
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsProcessCritical(IntPtr process, [MarshalAs(UnmanagedType.Bool)] out bool critical);
    }
}
