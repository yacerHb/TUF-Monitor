using System;
using System.Collections.Generic;

namespace TufMonitor.Gaming
{
    public sealed class FrameSnapshot
    {
        public double? Fps, FrametimeMs, AverageFps, MinimumFps, MaximumFps, OnePercentLowFps;
        public long Frames;
    }

    /// <summary>
    /// Statistiques d'images à mémoire constante. Horodatages en unités de 100 ns.
    /// 1 % low = FPS correspondant au 99e centile des frametimes. Min et max portent sur des secondes complètes.
    /// Les interruptions de plus de 2 s (chargement, jeu réduit) sont exclues.
    /// </summary>
    public sealed class FrameStats
    {
        private const long Second = 10000000;
        private const double BinMs = 0.1;
        private const int Bins = 20001; // jusqu'à 2 000 ms
        private readonly object _gate = new object();
        private readonly Queue<long> _recent = new Queue<long>();
        private readonly int[] _histogram = new int[Bins];
        private long _last, _intervals, _activeTime, _windowStart, _frames;
        private int _windowCount;
        private double? _min, _max;

        public void Add(long timestamp)
        {
            lock (_gate)
            {
                if (_last != 0 && timestamp <= _last) return;
                long delta = _last == 0 ? 0 : timestamp - _last;
                bool interrupted = delta > 2 * Second;
                if (interrupted) _recent.Clear();
                if (delta > 0 && !interrupted)
                {
                    int bin = (int)Math.Round(delta / 10000.0 / BinMs);
                    _histogram[Math.Min(bin, Bins - 1)]++;
                    _intervals++;
                    _activeTime += delta;
                }
                if (_last == 0 || interrupted) { _windowStart = timestamp; _windowCount = 0; }
                else
                {
                    _windowCount++;
                    if (timestamp - _windowStart >= Second)
                    {
                        double fps = _windowCount * (double)Second / (timestamp - _windowStart);
                        if (!_min.HasValue || fps < _min) _min = fps;
                        if (!_max.HasValue || fps > _max) _max = fps;
                        _windowStart = timestamp;
                        _windowCount = 0;
                    }
                }
                _last = timestamp;
                _frames++;
                _recent.Enqueue(timestamp);
                while (_recent.Count > 0 && timestamp - _recent.Peek() > Second) _recent.Dequeue();
            }
        }

        public long LastTimestamp { get { lock (_gate) return _last; } }

        public FrameSnapshot Read(long now)
        {
            lock (_gate)
            {
                var s = new FrameSnapshot { Frames = _frames, MinimumFps = _min, MaximumFps = _max };
                if (_intervals > 0)
                {
                    s.AverageFps = _intervals * (double)Second / _activeTime;
                    if (_intervals >= 100) s.OnePercentLowFps = 1000.0 / Percentile(0.99);
                }
                // La livraison ETW est groupée (≈ 1 s) : au-delà de 3 s sans image, la valeur n'est plus actuelle.
                if (_recent.Count > 1 && now - _last < 3 * Second)
                {
                    double span = _last - _recent.Peek();
                    s.Fps = (_recent.Count - 1) * (double)Second / span;
                    s.FrametimeMs = 1000.0 / s.Fps;
                }
                return s;
            }
        }

        private double Percentile(double share)
        {
            long target = (long)Math.Ceiling(_intervals * share), seen = 0;
            for (int i = 0; i < Bins; i++)
            {
                seen += _histogram[i];
                if (seen >= target) return Math.Max(BinMs, i * BinMs);
            }
            return (Bins - 1) * BinMs;
        }
    }

    public enum PresentSource : byte { Dxgi = 1, D3D9 = 2, Kernel = 3 }

    public struct PresentEvent
    {
        public int Pid;
        public long Timestamp;
        public PresentSource Source;
        public ulong SwapChain;
    }

    /// <summary>
    /// Répartit les images du processus suivi par swap chain. Les API graphiques sont prioritaires ;
    /// les événements du noyau servent aux jeux Vulkan/OpenGL. Les deux ne sont jamais additionnés.
    /// </summary>
    public sealed class PresentRouter
    {
        private readonly object _gate = new object();
        private readonly Dictionary<Tuple<PresentSource, ulong>, FrameStats> _streams = new Dictionary<Tuple<PresentSource, ulong>, FrameStats>();
        private int _pid;

        public void Follow(int pid) { lock (_gate) { _pid = pid; _streams.Clear(); } }

        public void Add(PresentEvent e)
        {
            lock (_gate)
            {
                if (_pid == 0 || e.Pid != _pid) return;
                var key = Tuple.Create(e.Source, e.SwapChain);
                FrameStats stats;
                if (!_streams.TryGetValue(key, out stats))
                {
                    if (_streams.Count >= 16) return;
                    _streams[key] = stats = new FrameStats();
                }
                stats.Add(e.Timestamp);
            }
        }

        public FrameSnapshot Read(long now, out string source)
        {
            lock (_gate)
            {
                FrameSnapshot best = null;
                PresentSource bestSource = 0;
                foreach (var pair in _streams)
                {
                    FrameSnapshot s = pair.Value.Read(now);
                    bool api = pair.Key.Item1 != PresentSource.Kernel, bestApi = best != null && bestSource != PresentSource.Kernel;
                    if (best == null || (api && !bestApi && s.Frames > 30) || (api == bestApi && s.Frames > best.Frames))
                    {
                        best = s;
                        bestSource = pair.Key.Item1;
                    }
                }
                source = best == null ? null : bestSource == PresentSource.Dxgi ? "DXGI" : bestSource == PresentSource.D3D9 ? "Direct3D 9" : "Noyau graphique (Vulkan/OpenGL)";
                return best ?? new FrameSnapshot();
            }
        }
    }
}
