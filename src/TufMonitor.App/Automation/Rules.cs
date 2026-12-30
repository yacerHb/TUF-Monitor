using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TufMonitor.Automation
{
    // Chaînes plutôt qu'énumérations : config.json reste lisible et une valeur inconnue est simplement ignorée.
    public static class Triggers
    {
        public const string GameStarted = "GameStarted", GameStopped = "GameStopped", AppStarted = "AppStarted", AppStopped = "AppStopped",
            AcConnected = "AcConnected", AcDisconnected = "AcDisconnected", BatteryBelow = "BatteryBelow", CpuAbove = "CpuAbove", GpuAbove = "GpuAbove",
            Idle = "Idle", IdleEnded = "IdleEnded", Time = "Time";
        public static readonly string[] All = { GameStarted, GameStopped, AppStarted, AppStopped, AcConnected, AcDisconnected, BatteryBelow, CpuAbove, GpuAbove, Idle, IdleEnded, Time };
    }

    public static class Actions
    {
        public const string Profile = "Profile", PowerPlan = "PowerPlan", Brightness = "Brightness", BrightnessStep = "BrightnessStep", Volume = "Volume",
            VolumeStep = "VolumeStep", Mute = "Mute", Keyboard = "Keyboard", Media = "Media", Notify = "Notify", Scene = "Scene", Lock = "Lock", Overlay = "Overlay", Pause = "Pause";
        /// <summary>Permises dans une règle. Ni veille, ni arrêt, ni redémarrage : ces actions exigent toujours une confirmation humaine.</summary>
        public static readonly string[] ForRules = { Profile, PowerPlan, Brightness, Volume, Mute, Keyboard, Notify, Scene, Lock };
        public static readonly string[] ForHotkeys = { Scene, Profile, VolumeStep, BrightnessStep, Mute, Keyboard, Media, Overlay, Pause, Lock };
        public const string Previous = "previous";
    }

    public sealed class RuleAction
    {
        public string Type { get; set; }
        public string Value { get; set; }
        public RuleAction() { }
        public RuleAction(string type, string value) { Type = type; Value = value; }
    }

    public sealed class Rule
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool Enabled { get; set; }
        public string Trigger { get; set; }
        /// <summary>Seuil, minutes, heure « HH:mm » ou nom d'exécutable, selon le déclencheur.</summary>
        public string Parameter { get; set; }
        /// <summary>Plage horaire facultative ; 22:00 à 06:00 traverse minuit.</summary>
        public string From { get; set; }
        public string To { get; set; }
        public List<RuleAction> Actions { get; set; }
        public Rule() { Id = Guid.NewGuid().ToString("N").Substring(0, 12); Actions = new List<RuleAction>(); }
    }

    public sealed class Scene
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<RuleAction> Actions { get; set; }
        public Scene() { Actions = new List<RuleAction>(); }
    }

    public sealed class Hotkey
    {
        public string Keys { get; set; }
        public RuleAction Action { get; set; }
    }

    public sealed class AutomationConfig
    {
        public bool Paused { get; set; }
        public List<Rule> Rules { get; set; }
        public List<Scene> Scenes { get; set; }
        public List<Hotkey> Hotkeys { get; set; }

        public AutomationConfig Normalize()
        {
            // Règles de la feuille de route, livrées désactivées : rien ne change sans décision de l'utilisateur.
            Rules = Rules ?? DefaultRules();
            Hotkeys = Hotkeys ?? new List<Hotkey>();
            Scenes = Scenes ?? new List<Scene>();
            foreach (Scene s in DefaultScenes()) if (Scenes.All(x => x == null || x.Id != s.Id)) Scenes.Add(s);
            Scenes.RemoveAll(s => s == null || string.IsNullOrEmpty(s.Id));
            Rules.RemoveAll(r => r == null || Array.IndexOf(Triggers.All, r.Trigger) < 0);
            foreach (Rule r in Rules)
            {
                r.Actions = (r.Actions ?? new List<RuleAction>()).Where(a => a != null && Array.IndexOf(Automation.Actions.ForRules, a.Type) >= 0).ToList();
                if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            }
            Hotkeys.RemoveAll(h => h == null || h.Action == null || Array.IndexOf(Automation.Actions.ForHotkeys, h.Action.Type) < 0);
            return this;
        }

        private static Rule Make(string name, string trigger, string parameter, params RuleAction[] actions)
        {
            return new Rule { Name = name, Trigger = trigger, Parameter = parameter, Actions = actions.ToList() };
        }

        public static List<Rule> DefaultRules()
        {
            return new List<Rule>
            {
                Make("Lancement d'un jeu", Triggers.GameStarted, null, new RuleAction(Automation.Actions.Profile, "0")),
                Make("Fermeture d'un jeu", Triggers.GameStopped, null, new RuleAction(Automation.Actions.Profile, Automation.Actions.Previous)),
                Make("Chargeur débranché", Triggers.AcDisconnected, null, new RuleAction(Automation.Actions.Scene, "battery")),
                Make("Chargeur branché", Triggers.AcConnected, null, new RuleAction(Automation.Actions.PowerPlan, "balanced"), new RuleAction(Automation.Actions.Brightness, Automation.Actions.Previous)),
                Make("Inactivité prolongée", Triggers.Idle, "10", new RuleAction(Automation.Actions.Brightness, "20")),
                Make("Reprise d'activité", Triggers.IdleEnded, "10", new RuleAction(Automation.Actions.Brightness, Automation.Actions.Previous)),
                Make("Température élevée", Triggers.CpuAbove, "90", new RuleAction(Automation.Actions.Notify, "Le processeur chauffe.")),
                Make("Batterie faible", Triggers.BatteryBelow, "20", new RuleAction(Automation.Actions.PowerPlan, "saver"), new RuleAction(Automation.Actions.Notify, "Batterie faible.")),
                Make("Heure de coucher", Triggers.Time, "23:00", new RuleAction(Automation.Actions.Scene, "night"))
            };
        }

        public static List<Scene> DefaultScenes()
        {
            Func<string, string, RuleAction[], Scene> scene = (id, name, a) => new Scene { Id = id, Name = name, Actions = a.ToList() };
            return new List<Scene>
            {
                scene("study", "Études", new[] { new RuleAction(Automation.Actions.Profile, "2"), new RuleAction(Automation.Actions.Brightness, "70"), new RuleAction(Automation.Actions.Volume, "20") }),
                scene("gaming", "Gaming", new[] { new RuleAction(Automation.Actions.Profile, "0"), new RuleAction(Automation.Actions.Brightness, "100"), new RuleAction(Automation.Actions.Keyboard, "2") }),
                scene("night", "Nuit", new[] { new RuleAction(Automation.Actions.Profile, "2"), new RuleAction(Automation.Actions.Brightness, "25"), new RuleAction(Automation.Actions.Volume, "15"), new RuleAction(Automation.Actions.Keyboard, "0") }),
                scene("battery", "Batterie", new[] { new RuleAction(Automation.Actions.Profile, "2"), new RuleAction(Automation.Actions.PowerPlan, "saver"), new RuleAction(Automation.Actions.Brightness, "40"), new RuleAction(Automation.Actions.Keyboard, "0") })
            };
        }
    }

    /// <summary>État observé à un instant. Null signifie « inconnu » et ne déclenche jamais rien.</summary>
    public sealed class AutomationContext
    {
        public DateTime Now;
        public string Game;
        public bool? OnAc;
        public int? Battery;
        public double? CpuTemperature, GpuTemperature;
        public double IdleMinutes;
        public HashSet<string> Processes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Évaluation pure, sur changement d'état. La première observation sert de référence : démarrer TUF Monitor
    /// ne déclenche rien. Une règle ne peut pas se relancer dans les dix secondes.
    /// </summary>
    public sealed class RuleEngine
    {
        private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(10);
        private readonly Dictionary<string, bool> _states = new Dictionary<string, bool>();
        private readonly Dictionary<string, DateTime> _fired = new Dictionary<string, DateTime>();
        private DateTime? _last;

        public static bool TryTime(string text, out TimeSpan time)
        {
            return TimeSpan.TryParseExact(text ?? string.Empty, @"h\:mm", CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromDays(1);
        }

        public static bool InWindow(Rule rule, DateTime now)
        {
            TimeSpan from, to;
            if (!TryTime(rule.From, out from) || !TryTime(rule.To, out to) || from == to) return true;
            TimeSpan t = now.TimeOfDay;
            return from < to ? t >= from && t < to : t >= from || t < to;
        }

        private static double? Limit(Rule r)
        {
            double v;
            return double.TryParse(r.Parameter, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? (double?)v : null;
        }

        public static string ProcessName(string text)
        {
            string name = (text ?? string.Empty).Trim();
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }

        /// <summary>Condition actuelle ; null si elle est inconnue ou mal configurée.</summary>
        private static bool? Condition(Rule r, AutomationContext c, bool active)
        {
            double? limit = Limit(r);
            string process = ProcessName(r.Parameter);
            switch (r.Trigger)
            {
                case Triggers.GameStarted: return c.Game != null;
                case Triggers.GameStopped: return c.Game == null;
                case Triggers.AppStarted: return process.Length == 0 ? (bool?)null : c.Processes.Contains(process);
                case Triggers.AppStopped: return process.Length == 0 ? (bool?)null : !c.Processes.Contains(process);
                case Triggers.AcConnected: return c.OnAc;
                case Triggers.AcDisconnected: return c.OnAc.HasValue ? !c.OnAc : null;
                case Triggers.BatteryBelow: return limit.HasValue && c.Battery.HasValue && c.OnAc.HasValue ? (bool?)(c.OnAc == false && c.Battery < limit) : null;
                // Hystérésis de 5 °C : une température qui oscille autour du seuil ne relance pas la règle.
                case Triggers.CpuAbove: return limit.HasValue && c.CpuTemperature.HasValue ? (bool?)(c.CpuTemperature >= (active ? limit - 5 : limit)) : null;
                case Triggers.GpuAbove: return limit.HasValue && c.GpuTemperature.HasValue ? (bool?)(c.GpuTemperature >= (active ? limit - 5 : limit)) : null;
                case Triggers.Idle: return limit > 0 ? (bool?)(c.IdleMinutes >= limit) : null;
                case Triggers.IdleEnded: return limit > 0 ? (bool?)(c.IdleMinutes < limit) : null;
                default: return null;
            }
        }

        public List<Rule> Evaluate(IEnumerable<Rule> rules, AutomationContext c, bool paused)
        {
            var due = new List<Rule>();
            foreach (Rule r in rules)
            {
                bool triggered = false;
                if (r.Trigger == Triggers.Time)
                {
                    TimeSpan at;
                    // Un long intervalle (veille, changement d'heure) n'est pas rattrapé.
                    if (TryTime(r.Parameter, out at) && _last.HasValue && c.Now > _last && c.Now - _last < TimeSpan.FromMinutes(5))
                    {
                        DateTime today = c.Now.Date + at, yesterday = today.AddDays(-1);
                        triggered = (_last < today && today <= c.Now) || (_last < yesterday && yesterday <= c.Now);
                    }
                }
                else
                {
                    // L'état est lié au déclencheur et à son paramètre : modifier une règle repart d'une référence neuve.
                    string key = r.Id + "|" + r.Trigger + "|" + r.Parameter;
                    bool before;
                    bool known = _states.TryGetValue(key, out before);
                    bool? now = Condition(r, c, known && before);
                    if (!now.HasValue) continue;
                    _states[key] = now.Value;
                    triggered = known && !before && now.Value;
                }
                DateTime last;
                if (!triggered || paused || !r.Enabled || !InWindow(r, c.Now)) continue;
                if (_fired.TryGetValue(r.Id, out last) && c.Now - last < MinimumInterval) continue;
                _fired[r.Id] = c.Now;
                due.Add(r);
            }
            _last = c.Now;
            return due;
        }
    }

    public static class HotkeyParser
    {
        public const uint Alt = 1, Control = 2, Shift = 4, Windows = 8;

        /// <summary>« Ctrl+Alt+F1 » vers modificateurs et code virtuel. Au moins un de Ctrl, Alt ou Win est exigé.</summary>
        public static bool TryParse(string text, out uint modifiers, out uint key)
        {
            modifiers = key = 0;
            foreach (string raw in (text ?? string.Empty).Split('+'))
            {
                string part = raw.Trim().ToUpperInvariant();
                switch (part)
                {
                    case "CTRL": modifiers |= Control; continue;
                    case "ALT": modifiers |= Alt; continue;
                    case "MAJ": case "SHIFT": modifiers |= Shift; continue;
                    case "WIN": modifiers |= Windows; continue;
                }
                uint code = 0;
                int f;
                if (part.Length == 1 && ((part[0] >= 'A' && part[0] <= 'Z') || (part[0] >= '0' && part[0] <= '9'))) code = part[0];
                else if (part.Length >= 2 && part[0] == 'F' && int.TryParse(part.Substring(1), out f) && f >= 1 && f <= 24 && f != 12) code = (uint)(0x70 + f - 1); // F12 est réservé au débogueur
                else if (part == "GAUCHE") code = 0x25; else if (part == "HAUT") code = 0x26; else if (part == "DROITE") code = 0x27; else if (part == "BAS") code = 0x28;
                else if (part == "PAGEHAUT") code = 0x21; else if (part == "PAGEBAS") code = 0x22;
                if (code == 0 || key != 0) return false;
                key = code;
            }
            return key != 0 && (modifiers & (Control | Alt | Windows)) != 0;
        }
    }
}
