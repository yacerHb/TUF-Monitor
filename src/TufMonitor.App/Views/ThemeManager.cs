using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    /// <summary>Remplace les pinceaux partagés ; toutes les vues les suivent par DynamicResource.</summary>
    public static class ThemeManager
    {
        private static Dictionary<string, int> _palette = ThemePalette.Build("dark", null);
        public static bool IsLight { get; private set; }

        public static Color ToColor(int rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }

        public static void Apply(AppearanceConfig config)
        {
            IsLight = config.Theme == "light";
            _palette = ThemePalette.Build(config.Theme, config.Accent);
            ResourceDictionary resources = Application.Current.Resources;
            foreach (var pair in _palette)
            {
                var brush = new SolidColorBrush(ToColor(pair.Value));
                brush.Freeze();
                resources[pair.Key + "Brush"] = brush;
            }
            var logo = new LinearGradientBrush(ToColor(_palette["AccentCyan"]), ToColor(ThemePalette.Mix(_palette["AccentCyan"], 0x000000, 0.28)), 45);
            logo.Freeze();
            resources["LogoBrush"] = logo;
            foreach (Window window in Application.Current.Windows) TitleBar(window);
        }

        /// <summary>Barre de titre native assortie (Windows 10 2004+ et Windows 11).</summary>
        public static void TitleBar(Window window)
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                int dark = IsLight ? 0 : 1, caption = Bgr(_palette["Sidebar"]), text = Bgr(_palette["TextPrimary"]);
                if (DwmSetWindowAttribute(handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(handle, 19, ref dark, 4);
                DwmSetWindowAttribute(handle, 35, ref caption, 4);
                DwmSetWindowAttribute(handle, 36, ref text, 4);
            }
            catch { /* attribut absent des anciennes versions de Windows */ }
        }

        private static int Bgr(int rgb) { return (rgb & 0xFF) << 16 | (rgb & 0xFF00) | (rgb >> 16) & 0xFF; }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }

    /// <summary>Traduit une fois les textes fixes du XAML, à la création de chaque vue. Les liaisons ne sont pas touchées.</summary>
    public static class UiTranslator
    {
        public static readonly HashSet<string> Missing = new HashSet<string>();

        public static void Apply(DependencyObject root)
        {
            if (!L.English || root == null) return;
            var text = root as TextBlock;
            if (text != null && text.ReadLocalValue(TextBlock.TextProperty) is string) text.Text = Look(text.Text);
            var content = root as ContentControl;
            if (content != null && content.Content is string && content.ReadLocalValue(ContentControl.ContentProperty) is string) content.Content = Look((string)content.Content);
            var element = root as FrameworkElement;
            if (element != null && element.ReadLocalValue(FrameworkElement.ToolTipProperty) is string) element.ToolTip = Look((string)element.ToolTip);
            var grid = root as DataGrid;
            if (grid != null) foreach (DataGridColumn column in grid.Columns) if (column.Header is string) column.Header = Look((string)column.Header);
            foreach (object child in LogicalTreeHelper.GetChildren(root)) Apply(child as DependencyObject);
        }

        private static string Look(string french)
        {
            // Un texte déjà traduit par le code passe aussi par ici : seul un reste de français est signalé.
            if (!L.Knows(french) && System.Text.RegularExpressions.Regex.IsMatch(french ?? "", @"[à-üÀ-Ü]|\b(le|la|les|de|des|du|et|sur|un|une|est|pour|dans)\b")) Missing.Add(french);
            return L.T(french);
        }
    }
}
