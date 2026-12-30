using System;
using System.Collections.Generic;
using System.Globalization;

namespace TufMonitor.Services
{
    /// <summary>Calcul des couleurs d'un thème, sans dépendance à WPF. Couleurs au format 0xRRGGBB.</summary>
    public static class ThemePalette
    {
        public static readonly string[] Themes = { "dark", "purple", "light" };
        public static readonly Dictionary<string, string> Accents = new Dictionary<string, string>
        {
            { "Cyan", "#22D3EE" }, { "Bleu", "#60A5FA" }, { "Violet", "#C4A1FF" }, { "Rose", "#F472B6" }, { "Rouge", "#F87171" }, { "Orange", "#FB923C" }, { "Ambre", "#FBBF24" }, { "Vert", "#34D399" }
        };

        public static bool TryParse(string text, out int rgb)
        {
            rgb = 0;
            string t = (text ?? string.Empty).Trim().TrimStart('#');
            return t.Length == 6 && int.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
        }

        public static int Mix(int a, int b, double share)
        {
            int result = 0;
            for (int shift = 16; shift >= 0; shift -= 8)
            {
                int x = (a >> shift) & 255, y = (b >> shift) & 255;
                result |= (int)Math.Round(x + (y - x) * share) << shift;
            }
            return result;
        }

        public static double Luminance(int rgb)
        {
            Func<int, double> channel = v => { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); };
            return 0.2126 * channel((rgb >> 16) & 255) + 0.7152 * channel((rgb >> 8) & 255) + 0.0722 * channel(rgb & 255);
        }

        public static double Contrast(int a, int b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>Rapproche l'accent du noir ou du blanc jusqu'à rester lisible sur le fond (contraste d'au moins 3).</summary>
        public static int Readable(int accent, int background)
        {
            int target = Luminance(background) > 0.5 ? 0x000000 : 0xFFFFFF, result = accent;
            for (int i = 1; i <= 10 && Contrast(result, background) < 3.0; i++) result = Mix(accent, target, i / 10.0);
            return result;
        }

        public static Dictionary<string, int> Build(string theme, string accentText)
        {
            bool light = theme == "light", purple = theme == "purple";
            int accent;
            if (!TryParse(accentText, out accent)) accent = purple ? 0xC4A1FF : 0x22D3EE;
            var p = new Dictionary<string, int>
            {
                { "AppBackground", light ? 0xF3F6FA : purple ? 0x150E1C : 0x0B1016 }, { "Sidebar", light ? 0xFFFFFF : purple ? 0x1A1123 : 0x0D141D },
                { "Surface", light ? 0xFFFFFF : purple ? 0x211730 : 0x111923 }, { "SurfaceAlt", light ? 0xF1F5F9 : purple ? 0x1C1329 : 0x0E1620 },
                { "SurfaceHover", light ? 0xE2E8F0 : purple ? 0x33244A : 0x16212E }, { "Border", light ? 0xD5DDE7 : purple ? 0x3A2A52 : 0x1D2A39 },
                { "BorderSoft", light ? 0xE4EAF1 : purple ? 0x2C2040 : 0x162331 }, { "TextPrimary", light ? 0x0F172A : 0xF0F5FA },
                { "TextSecondary", light ? 0x475569 : purple ? 0xB6A8C9 : 0x94A3B8 }, { "TextMuted", light ? 0x64748B : purple ? 0x85769B : 0x64748B },
                { "AccentViolet", light ? 0x7C3AED : 0xA78BFA }, { "AccentGreen", light ? 0x047857 : 0x34D399 }, { "AccentAmber", light ? 0xB45309 : 0xFBBF24 }, { "AccentDanger", light ? 0xDC2626 : 0xF87171 }
            };
            p["AccentCyan"] = Readable(accent, p["Surface"]); // nom historique : c'est la couleur d'accentuation
            p["AccentHover"] = Mix(p["AccentCyan"], light ? 0x000000 : 0xFFFFFF, 0.2);
            p["AccentSoft"] = Mix(p["Surface"], p["AccentCyan"], light ? 0.16 : 0.18);
            p["OnAccent"] = Contrast(p["AccentCyan"], 0x05222B) >= Contrast(p["AccentCyan"], 0xFFFFFF) ? 0x05222B : 0xFFFFFF;
            p["LiveBackground"] = Mix(p["Surface"], p["AccentGreen"], 0.12);
            p["LiveBorder"] = Mix(p["Surface"], p["AccentGreen"], 0.35);
            p["Track"] = light ? 0xE2E8F0 : p["SurfaceHover"];
            p["ScrollThumb"] = Mix(p["Border"], p["TextMuted"], 0.35);
            p["CpuDim"] = Mix(p["Surface"], p["AccentCyan"], 0.14); p["RamDim"] = Mix(p["Surface"], p["AccentViolet"], 0.14);
            p["GpuDim"] = Mix(p["Surface"], p["AccentGreen"], 0.14); p["DiskDim"] = Mix(p["Surface"], p["AccentAmber"], 0.14);
            return p;
        }
    }
}
