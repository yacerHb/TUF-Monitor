using System;
using System.Collections.Generic;
using TufMonitor.Models;

namespace TufMonitor.Services
{
    /// <summary>File circulaire bornée : la mémoire utilisée reste constante pendant toute la session.</summary>
    public sealed class HistoryBuffer
    {
        private readonly Queue<SystemSnapshot> _items;

        public int Capacity { get; private set; }
        public int Count { get { return _items.Count; } }

        public HistoryBuffer(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException("capacity");
            Capacity = capacity;
            _items = new Queue<SystemSnapshot>(Math.Min(capacity, 512));
        }

        public void Add(SystemSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            if (_items.Count == Capacity) _items.Dequeue();
            _items.Enqueue(snapshot);
        }

        /// <summary>Copie chronologique (du plus ancien au plus récent) pour l’export.</summary>
        public SystemSnapshot[] ToArray()
        {
            return _items.ToArray();
        }

        /// <summary>Copie du plus récent au plus ancien, limitée à maxCount.</summary>
        public SystemSnapshot[] GetNewest(int maxCount)
        {
            if (maxCount <= 0 || _items.Count == 0) return new SystemSnapshot[0];
            SystemSnapshot[] all = _items.ToArray();
            int take = Math.Min(maxCount, all.Length);
            var result = new SystemSnapshot[take];
            for (int i = 0; i < take; i++) result[i] = all[all.Length - 1 - i];
            return result;
        }

        public void Clear()
        {
            _items.Clear();
        }
    }
}
