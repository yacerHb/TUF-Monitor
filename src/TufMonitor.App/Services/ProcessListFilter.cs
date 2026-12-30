using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TufMonitor.Models;

namespace TufMonitor.Services
{
    /// <summary>Filtre (nom ou PID) et tri stable : CPU décroissant, CPU inconnu en dernier, puis RAM et nom.</summary>
    public static class ProcessListFilter
    {
        public const int DefaultMaxCount = 400;

        public static List<ProcessSample> Apply(IEnumerable<ProcessSample> samples, string query, int maxCount = DefaultMaxCount)
        {
            var result = new List<ProcessSample>();
            if (samples == null) return result;
            string q = (query ?? string.Empty).Trim();
            CompareInfo compare = CultureInfo.InvariantCulture.CompareInfo;

            IEnumerable<ProcessSample> filtered = samples.Where(s => s != null);
            if (q.Length > 0)
            {
                filtered = filtered.Where(s =>
                    (s.Name != null && compare.IndexOf(s.Name, q, CompareOptions.IgnoreCase) >= 0) ||
                    s.Pid.ToString(CultureInfo.InvariantCulture).IndexOf(q, StringComparison.Ordinal) >= 0);
            }

            IEnumerable<ProcessSample> ordered = filtered
                .OrderByDescending(s => s.CpuPercent.HasValue ? 1 : 0)
                .ThenByDescending(s => s.CpuPercent ?? 0.0)
                .ThenByDescending(s => s.WorkingSetBytes)
                .ThenBy(s => s.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Pid);

            if (maxCount >= 0) ordered = ordered.Take(maxCount);
            result.AddRange(ordered);
            return result;
        }
    }
}
