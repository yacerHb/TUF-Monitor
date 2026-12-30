using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Gaming
{
    public sealed class GameSession
    {
        public string GameId { get; set; }
        public string Game { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public string FpsSource { get; set; }
        public double? AverageFps { get; set; }
        public double? MinimumFps { get; set; }
        public double? MaximumFps { get; set; }
        public double? OnePercentLowFps { get; set; }
        public double? AverageCpu { get; set; }
        public double? AverageGpu { get; set; }
        public double? MaximumCpuTemperature { get; set; }
        public double? MaximumGpuTemperature { get; set; }
        public double? MaximumRamGb { get; set; }
        public double? MaximumVramGb { get; set; }
        public double Minutes { get { return Math.Max(0, (End - Start).TotalMinutes); } }
    }

    /// <summary>Agrège les mesures système pendant une session. Un capteur absent reste absent dans le résumé.</summary>
    public sealed class SessionRecorder
    {
        private readonly GameSession _session;
        private double _cpuSum, _gpuSum;
        private int _cpuCount, _gpuCount;
        public GameSession Session { get { return _session; } }

        public SessionRecorder(GameEntry game, DateTime start)
        {
            _session = new GameSession { GameId = game.Id, Game = game.Name, Start = start, End = start };
        }

        private static double? Max(double? a, double? b) { return !a.HasValue ? b : !b.HasValue ? a : Math.Max(a.Value, b.Value); }

        public void Add(SystemSnapshot s)
        {
            _session.End = s.Timestamp;
            if (s.Cpu.UsagePercent.HasValue) { _cpuSum += s.Cpu.UsagePercent.Value; _session.AverageCpu = _cpuSum / ++_cpuCount; }
            if (s.Gpu.UsagePercent.HasValue) { _gpuSum += s.Gpu.UsagePercent.Value; _session.AverageGpu = _gpuSum / ++_gpuCount; }
            _session.MaximumCpuTemperature = Max(_session.MaximumCpuTemperature, s.CpuTemperatureC);
            _session.MaximumGpuTemperature = Max(_session.MaximumGpuTemperature, s.Gpu.TemperatureC);
            if (s.Memory.IsAvailable) _session.MaximumRamGb = Max(_session.MaximumRamGb, s.Memory.UsedBytes / 1073741824.0);
            if (s.Gpu.MemoryUsedBytes.HasValue) _session.MaximumVramGb = Max(_session.MaximumVramGb, s.Gpu.MemoryUsedBytes.Value / 1073741824.0);
        }

        public void SetFrames(FrameSnapshot f, string source)
        {
            if (f == null || f.Frames < 100) return;
            _session.AverageFps = f.AverageFps;
            _session.MinimumFps = f.MinimumFps;
            _session.MaximumFps = f.MaximumFps;
            _session.OnePercentLowFps = f.OnePercentLowFps;
            _session.FpsSource = source;
        }
    }

    public sealed class SessionStore
    {
        public const int MaximumSessions = 300;
        public sealed class SessionFile { public List<GameSession> Sessions { get; set; } }
        private readonly string _path;
        private readonly object _gate = new object();
        public SessionStore(string path = null) { _path = path ?? Path.Combine(ConfigStore.DataFolder, "sessions.json"); }

        public List<GameSession> Load()
        {
            lock (_gate) return JsonStore.Load<SessionFile>(_path).Sessions ?? new List<GameSession>();
        }

        public void Add(GameSession session)
        {
            lock (_gate)
            {
                List<GameSession> all = Load();
                all.Add(session);
                JsonStore.Save(_path, new SessionFile { Sessions = all.OrderByDescending(s => s.Start).Take(MaximumSessions).ToList() });
            }
        }

        public void Clear() { lock (_gate) if (File.Exists(_path)) File.Delete(_path); }

        /// <summary>Écart lisible entre deux sessions (la plus récente par rapport à l'autre).</summary>
        public static string Compare(GameSession a, GameSession b)
        {
            GameSession recent = a.Start >= b.Start ? a : b, older = a.Start >= b.Start ? b : a;
            var parts = new List<string>();
            Action<string, double?, double?, string, int> add = (label, now, before, unit, decimals) =>
            {
                if (!now.HasValue || !before.HasValue) return;
                double delta = Math.Round(now.Value - before.Value, decimals);
                parts.Add(label + " " + (delta > 0 ? "+" : "") + Formatting.Number(delta, decimals) + unit);
            };
            add("FPS moyens", recent.AverageFps, older.AverageFps, "", 1);
            add("1 % low", recent.OnePercentLowFps, older.OnePercentLowFps, "", 1);
            add(L.T("CPU max"), recent.MaximumCpuTemperature, older.MaximumCpuTemperature, " °C", 0);
            add(L.T("GPU max"), recent.MaximumGpuTemperature, older.MaximumGpuTemperature, " °C", 0);
            return Formatting.DateTimeFr(recent.Start) + L.T(" par rapport à ") + Formatting.DateTimeFr(older.Start) + " : " +
                (parts.Count == 0 ? L.T("aucune mesure commune.") : string.Join(" · ", parts));
        }
    }

    /// <summary>Alerte après plusieurs mesures consécutives au-dessus du seuil, puis silence pendant cinq minutes.</summary>
    public sealed class ThermalAlert
    {
        public const int RequiredSamples = 3;
        public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(5);
        private int _count;
        private DateTime _lastAlert = DateTime.MinValue;

        public bool Evaluate(double? temperature, double threshold, DateTime now)
        {
            if (!temperature.HasValue || temperature < threshold) { _count = 0; return false; }
            if (++_count < RequiredSamples || now - _lastAlert < Cooldown) return false;
            _lastAlert = now;
            return true;
        }
    }

    /// <summary>
    /// Applique un profil pendant un jeu puis restaure le précédent, sauf si l'utilisateur a changé de profil entre-temps.
    /// </summary>
    public sealed class ProfileSwitcher
    {
        private int? _previous, _applied;

        public string Enter(int target, Func<int?> read, Func<int, bool> apply)
        {
            int? before = read();
            if (!before.HasValue) return L.T("Profil non appliqué : état du firmware illisible.");
            if (before == target) return null;
            if (!apply(target)) return L.T("Profil refusé ou non confirmé par le firmware.");
            if (!_applied.HasValue) _previous = before;
            _applied = target;
            return null;
        }

        public string Leave(Func<int?> read, Func<int, bool> apply)
        {
            int? applied = _applied, previous = _previous;
            _applied = _previous = null;
            if (!applied.HasValue || !previous.HasValue) return null;
            if (read() != applied) return L.T("Profil modifié pendant la partie : conservé.");
            return apply(previous.Value) ? null : L.T("Le profil précédent n'a pas pu être restauré.");
        }
    }
}
