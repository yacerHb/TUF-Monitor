using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace TufMonitor.Services
{
    /// <summary>
    /// Traduction par texte source français. Assets/en.tsv contient « français TAB anglais » ; un texte absent reste en français.
    /// La langue est fixée au démarrage de l'application.
    /// </summary>
    public static class L
    {
        private static Dictionary<string, string> _table;
        public static string Language { get; private set; }
        public static CultureInfo Culture { get; private set; }
        public static bool English { get { return Language == "en"; } }

        static L() { Use("fr"); }

        public static void Use(string language)
        {
            Language = language == "en" ? "en" : "fr";
            Culture = CultureInfo.GetCultureInfo(English ? "en-GB" : "fr-FR");
            _table = English ? LoadTable() : null;
        }

        public static Dictionary<string, string> LoadTable()
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TufMonitor.en.tsv"))
            {
                if (s == null) return table;
                using (var reader = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0) table[line.Substring(0, tab).Replace("\\n", "\n")] = line.Substring(tab + 1).Replace("\\n", "\n");
                    }
                }
            }
            return table;
        }

        /// <summary>Traduit un texte ou un fragment ; les espaces de bord sont conservés.</summary>
        public static string T(string french)
        {
            if (_table == null || string.IsNullOrEmpty(french)) return french;
            string core = french.Trim(' '), english;
            if (core.Length == 0 || !_table.TryGetValue(core, out english)) return french;
            int start = french.IndexOf(core, StringComparison.Ordinal);
            return french.Substring(0, start) + english + french.Substring(start + core.Length);
        }

        public static bool Knows(string french) { return _table != null && _table.ContainsKey((french ?? string.Empty).Trim(' ')); }
    }
}
