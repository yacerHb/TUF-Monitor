using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Automation
{
    /// <summary>Opérations dont l'automatisation a besoin ; remplaçables dans les tests.</summary>
    public interface IActionTarget
    {
        int? ReadProfile();
        string SetProfile(int value);
        int? ReadBrightness();
        void SetBrightness(int percent);
        int? ReadVolume();
        void SetVolume(int percent);
        bool? ReadMuted();
        void SetMuted(bool muted);
        string SetKeyboard(int level);
        void Media(string key);
        string SetPowerPlan(string plan);
        void Notify(string text);
        void Lock();
        void ToggleOverlay();
        bool TogglePause();
        Scene FindScene(string id);
    }

    /// <summary>Exécute les actions, retient la valeur précédente du profil et de la luminosité, et rend un résultat lisible.</summary>
    public sealed class ActionRunner
    {
        private readonly IActionTarget _target;
        private int? _previousProfile, _previousBrightness;
        public ActionRunner(IActionTarget target) { _target = target; }

        public string Run(IEnumerable<RuleAction> actions, bool insideScene = false)
        {
            var results = new List<string>();
            foreach (RuleAction a in actions ?? new RuleAction[0])
            {
                string result;
                try { result = RunOne(a, insideScene); }
                catch (Exception ex) { result = Label(a) + L.T(" : échec (") + ex.Message + ")"; }
                if (result != null) results.Add(result);
            }
            return results.Count == 0 ? L.T("Aucune action.") : string.Join(" ; ", results);
        }

        private static int Number(string text, int minimum, int maximum)
        {
            int n;
            if (!int.TryParse(text, out n) || n < minimum || n > maximum) throw new ArgumentException(L.T("valeur invalide « ") + text + " »");
            return n;
        }

        private string RunOne(RuleAction a, bool insideScene)
        {
            switch (a.Type)
            {
                case Actions.Profile:
                {
                    int? before = _target.ReadProfile();
                    int wanted;
                    if (a.Value == Actions.Previous)
                    {
                        if (!_previousProfile.HasValue) return L.T("Profil : aucun état précédent");
                        wanted = _previousProfile.Value;
                        _previousProfile = null;
                    }
                    else
                    {
                        wanted = Number(a.Value, 0, 2);
                        if (before.HasValue && before != wanted) _previousProfile = before;
                    }
                    return _target.SetProfile(wanted) ?? Label(new RuleAction(Actions.Profile, wanted.ToString()));
                }
                case Actions.Brightness:
                {
                    int? before = _target.ReadBrightness();
                    if (!before.HasValue) return L.T("Luminosité indisponible");
                    int wanted;
                    if (a.Value == Actions.Previous)
                    {
                        if (!_previousBrightness.HasValue) return L.T("Luminosité : aucun état précédent");
                        wanted = _previousBrightness.Value;
                        _previousBrightness = null;
                    }
                    else
                    {
                        wanted = Number(a.Value, 5, 100);
                        if (before != wanted) _previousBrightness = before;
                    }
                    _target.SetBrightness(wanted);
                    return L.T("Luminosité ") + wanted + " %";
                }
                case Actions.BrightnessStep:
                {
                    int? before = _target.ReadBrightness();
                    if (!before.HasValue) return L.T("Luminosité indisponible");
                    int wanted = Math.Max(5, Math.Min(100, before.Value + Number(a.Value, -50, 50)));
                    _target.SetBrightness(wanted);
                    return L.T("Luminosité ") + wanted + " %";
                }
                case Actions.Volume: { int v = Number(a.Value, 0, 100); _target.SetVolume(v); return L.T("Volume ") + v + " %"; }
                case Actions.VolumeStep:
                {
                    int? before = _target.ReadVolume();
                    if (!before.HasValue) return L.T("Volume indisponible");
                    int wanted = Math.Max(0, Math.Min(100, before.Value + Number(a.Value, -50, 50)));
                    _target.SetVolume(wanted);
                    return L.T("Volume ") + wanted + " %";
                }
                case Actions.Mute:
                {
                    bool? muted = _target.ReadMuted();
                    if (!muted.HasValue) return L.T("Son indisponible");
                    bool wanted = a.Value == "1" || (a.Value != "0" && !muted.Value);
                    _target.SetMuted(wanted);
                    return wanted ? L.T("Son coupé") : L.T("Son rétabli");
                }
                case Actions.Keyboard: return _target.SetKeyboard(Number(a.Value, 0, 3)) ?? Label(a);
                case Actions.Media: _target.Media(a.Value); return L.T("Multimédia");
                case Actions.PowerPlan: return _target.SetPowerPlan(a.Value) ?? Label(a);
                case Actions.Notify: _target.Notify(string.IsNullOrWhiteSpace(a.Value) ? L.T("Règle déclenchée.") : a.Value); return L.T("Notification");
                case Actions.Lock: _target.Lock(); return L.T("Session verrouillée");
                case Actions.Overlay: _target.ToggleOverlay(); return L.T("Overlay basculé");
                case Actions.Pause: return _target.TogglePause() ? L.T("Automatisations suspendues") : L.T("Automatisations reprises");
                case Actions.Scene:
                    // Un profil d'usage ne peut pas en appeler un autre : aucune boucle possible.
                    if (insideScene) return L.T("Profil d'usage imbriqué ignoré");
                    Scene scene = _target.FindScene(a.Value);
                    return scene == null ? L.T("Profil d'usage introuvable") : scene.Name + " (" + Run(scene.Actions, true) + ")";
                default: return L.T("Action inconnue ignorée");
            }
        }

        private static string Signed(string v) { v = v ?? ""; return (v.StartsWith("-", StringComparison.Ordinal) ? "−" + v.Substring(1) : "+" + v) + " %"; }

        public static string Label(RuleAction a, Func<string, string> sceneName = null)
        {
            bool previous = a.Value == Actions.Previous;
            switch (a.Type)
            {
                case Actions.Profile: return previous ? L.T("Profil ASUS précédent") : L.T("Profil ") + (a.Value == "0" ? L.T("Performance") : a.Value == "1" ? L.T("Turbo") : L.T("Silencieux"));
                case Actions.Brightness: return previous ? L.T("Luminosité précédente") : L.T("Luminosité ") + a.Value + " %";
                case Actions.BrightnessStep: return L.T("Luminosité ") + Signed(a.Value);
                case Actions.Volume: return L.T("Volume ") + a.Value + " %";
                case Actions.VolumeStep: return L.T("Volume ") + Signed(a.Value);
                case Actions.Mute: return a.Value == "1" ? L.T("Couper le son") : a.Value == "0" ? L.T("Rétablir le son") : L.T("Couper ou rétablir le son");
                case Actions.Keyboard: return a.Value == "0" ? L.T("Clavier éteint") : L.T("Clavier niveau ") + a.Value;
                case Actions.Media: return a.Value == "next" ? L.T("Piste suivante") : a.Value == "previous" ? L.T("Piste précédente") : "Lecture / pause";
                case Actions.PowerPlan: return L.T("Mode d'alimentation ") + (a.Value == "saver" ? L.T("économie d'énergie") : a.Value == "high" ? L.T("performances élevées") : L.T("équilibré"));
                case Actions.Notify: return L.T("Notification");
                case Actions.Lock: return L.T("Verrouiller la session");
                case Actions.Overlay: return L.T("Afficher ou masquer l'overlay");
                case Actions.Pause: return L.T("Suspendre ou reprendre les automatisations");
                case Actions.Scene: return L.T("Profil d'usage ") + (sceneName == null ? a.Value : sceneName(a.Value) ?? "introuvable");
                default: return a.Type;
            }
        }
    }

    /// <summary>Modes d'alimentation Windows documentés. Un mode absent du PC est signalé, jamais simulé.</summary>
    public static class PowerPlans
    {
        private static readonly Dictionary<string, Guid> Known = new Dictionary<string, Guid>
        {
            { "saver", new Guid("a1841308-3541-4fab-bc81-f71556f20b4a") },
            { "balanced", new Guid("381b4222-f694-41f0-9685-ff5bb260df2e") },
            { "high", new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c") }
        };

        public static List<Guid> Installed()
        {
            var result = new List<Guid>();
            for (uint i = 0; i < 50; i++)
            {
                uint size = 16;
                var buffer = new byte[16];
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, buffer, ref size) != 0) break;
                result.Add(new Guid(buffer));
            }
            return result;
        }

        public static string Set(string name)
        {
            Guid plan;
            if (name == null || !Known.TryGetValue(name, out plan)) return L.T("Mode d'alimentation inconnu");
            if (!Installed().Contains(plan)) return L.T("Mode d'alimentation absent de ce PC");
            uint rc = PowerSetActiveScheme(IntPtr.Zero, ref plan);
            return rc == 0 ? null : L.T("Mode d'alimentation refusé par Windows (code ") + rc + ")";
        }

        [DllImport("powrprof.dll")] private static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr subGroup, uint flags, uint index, [Out] byte[] buffer, ref uint size);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    }

    internal static class UserActivity
    {
        [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);

        public static double IdleMinutes()
        {
            var info = new LastInput { Size = 8 };
            return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 60000.0 : 0;
        }
    }
}
