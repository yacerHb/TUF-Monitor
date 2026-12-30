using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Automation
{
    public sealed class JournalEntry
    {
        public DateTime Time { get; set; }
        public string Rule { get; set; }
        public string Result { get; set; }
    }

    public sealed class Journal
    {
        public const int Maximum = 400;
        public sealed class JournalFile { public List<JournalEntry> Entries { get; set; } }
        private readonly string _path;
        private readonly object _gate = new object();
        private List<JournalEntry> _entries;
        public Journal(string path = null) { _path = path ?? Path.Combine(ConfigStore.DataFolder, "automation-journal.json"); }

        public JournalEntry[] Read()
        {
            lock (_gate) return (_entries ?? (_entries = JsonStore.Load<JournalFile>(_path).Entries ?? new List<JournalEntry>())).ToArray();
        }

        public void Add(string rule, string result, DateTime now)
        {
            lock (_gate)
            {
                Read();
                _entries.Insert(0, new JournalEntry { Time = now, Rule = rule, Result = result });
                if (_entries.Count > Maximum) _entries.RemoveRange(Maximum, _entries.Count - Maximum);
                try { JsonStore.Save(_path, new JournalFile { Entries = _entries }); } catch (Exception ex) { AppLog.Error("Journal", ex); }
            }
        }

        public void Clear() { lock (_gate) { _entries = new List<JournalEntry>(); if (File.Exists(_path)) File.Delete(_path); } }
    }

    public sealed class AutomationService : IActionTarget
    {
        private readonly AppServices _services;
        private readonly RuleEngine _engine = new RuleEngine();
        private readonly ActionRunner _runner;
        private Task _queue = Task.FromResult(0);
        private readonly object _gate = new object();
        private int _tick;
        private HashSet<string> _processes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Journal Journal { get; private set; }
        public event Action Updated;

        public AutomationService(AppServices services)
        {
            _services = services;
            _runner = new ActionRunner(this);
            Journal = new Journal();
        }

        private AutomationConfig Config { get { return _services.Config.Value.Automation; } }

        public void OnSnapshot(SystemSnapshot s)
        {
            Rule[] rules = Config.Rules.ToArray();
            if (rules.Length == 0) return;
            // L'inventaire des processus n'est fait que si une règle active en dépend.
            string[] watched = rules.Where(r => r.Enabled && (r.Trigger == Triggers.AppStarted || r.Trigger == Triggers.AppStopped)).Select(r => RuleEngine.ProcessName(r.Parameter)).Where(n => n.Length > 0).ToArray();
            if (watched.Length > 0 && _tick++ % 3 == 0) _processes = Running(watched);
            BatteryState battery = BatteryReader.ReadQuick();
            var context = new AutomationContext
            {
                Now = s.Timestamp, Game = _services.Gaming.State.Game == null ? null : _services.Gaming.State.Game.Name,
                OnAc = battery.OnAc, Battery = battery.Percent, CpuTemperature = s.CpuTemperatureC, GpuTemperature = s.Gpu.TemperatureC,
                IdleMinutes = UserActivity.IdleMinutes(), Processes = _processes
            };
            foreach (Rule rule in _engine.Evaluate(rules, context, Config.Paused)) Execute(rule.Name, rule.Actions);
        }

        private static HashSet<string> Running(string[] names)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Process[] found = Process.GetProcessesByName(name);
                if (found.Length > 0) result.Add(name);
                foreach (Process p in found) p.Dispose();
            }
            return result;
        }

        /// <summary>Exécution en file, hors de l'interface et de la boucle de mesure.</summary>
        public Task<string> Execute(string origin, IEnumerable<RuleAction> actions)
        {
            RuleAction[] copy = actions.ToArray();
            lock (_gate)
            {
                Task<string> next = _queue.ContinueWith(t =>
                {
                    string result = _runner.Run(copy);
                    Journal.Add(origin, result, DateTime.Now);
                    Action handler = Updated;
                    if (handler != null) handler();
                    return result;
                });
                _queue = next;
                return next;
            }
        }

        public Task<string> RunScene(string id)
        {
            Scene scene = FindScene(id);
            if (scene == null) throw new ArgumentException(L.T("Profil d'usage inconnu."));
            return Execute(L.T("Profil ") + scene.Name, new[] { new RuleAction(Actions.Scene, id) });
        }

        // ---- IActionTarget : mêmes contrôles que l'interface ----
        public int? ReadProfile() { return _services.Asus.Read().Profile; }
        public string SetProfile(int value)
        {
            AsusChangeResult r = _services.Asus.SetProfile(value, BatteryReader.ReadQuick().OnAc == true);
            return Describe(r, L.T("Profil"), value == 1 ? L.T("Turbo exige le secteur") : null);
        }
        public string SetKeyboard(int level) { return Describe(_services.Asus.SetKeyboard(level), L.T("Clavier"), null); }
        private static string Describe(AsusChangeResult r, string subject, string refused)
        {
            return r == AsusChangeResult.Confirmed ? null : subject + (r == AsusChangeResult.Unsupported ? L.T(" non exposé par le firmware") : r == AsusChangeResult.Refused ? L.T(" refusé") + (refused == null ? "" : " : " + refused) : L.T(" non confirmé"));
        }
        public int? ReadBrightness() { return _services.Windows.ReadBrightness().Percent; }
        public void SetBrightness(int percent) { _services.Windows.SetBrightness(percent); }
        public int? ReadVolume() { return _services.Windows.ReadAudio().Volume; }
        public void SetVolume(int percent) { _services.Windows.SetVolume(percent); }
        public bool? ReadMuted() { return _services.Windows.ReadAudio().Muted; }
        public void SetMuted(bool muted) { _services.Windows.SetMute(muted); }
        public void Media(string key) { _services.Windows.SendMedia(key == "next" ? MediaAction.Next : key == "previous" ? MediaAction.Previous : MediaAction.PlayPause); }
        public string SetPowerPlan(string plan) { return PowerPlans.Set(plan); }
        public void Notify(string text) { _services.Notify("Automatisation", text, "info"); }
        public void Lock() { _services.Windows.RequestPower(PowerAction.Lock); }
        public void ToggleOverlay() { _services.Config.Value.Gaming.ShowOverlay = !_services.Config.Value.Gaming.ShowOverlay; _services.Config.Save(); }
        public bool TogglePause() { Config.Paused = !Config.Paused; _services.Config.Save(); return Config.Paused; }
        public Scene FindScene(string id) { return Config.Scenes.FirstOrDefault(s => s.Id == id); }
    }
}
