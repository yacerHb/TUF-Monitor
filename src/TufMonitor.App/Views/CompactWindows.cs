using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TufMonitor.Controls;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    internal sealed class Metric
    {
        public string Label, Value, Detail, Brush;
        public double? Percent;

        public static Metric Read(string kind, SystemSnapshot s)
        {
            switch (kind)
            {
                case "cpu": return new Metric { Label = "CPU", Brush = "AccentCyanBrush", Percent = s.Cpu.UsagePercent, Value = Formatting.Percent(s.Cpu.UsagePercent), Detail = Formatting.Temperature(s.CpuTemperatureC) };
                case "gpu": return new Metric { Label = "GPU", Brush = "AccentGreenBrush", Percent = s.Gpu.UsagePercent, Value = Formatting.Percent(s.Gpu.UsagePercent), Detail = Formatting.Temperature(s.Gpu.TemperatureC) };
                case "ram":
                    double? ram = s.Memory.IsAvailable ? (double?)s.Memory.UsagePercent : null;
                    return new Metric { Label = "RAM", Brush = "AccentVioletBrush", Percent = ram, Value = Formatting.Percent(ram), Detail = s.Memory.IsAvailable ? Formatting.Bytes(s.Memory.UsedBytes, 1) : Formatting.Missing };
                case "battery":
                    BatteryState b = BatteryReader.ReadQuick();
                    return new Metric { Label = L.T("Batterie"), Brush = "AccentAmberBrush", Percent = b.Percent, Value = Formatting.Percent(b.Percent), Detail = b.OnAc == true ? L.T("Secteur") : b.OnAc == false ? L.T("Autonome") : Formatting.Missing };
                default:
                    var g = AppServices.Current.Gaming.State;
                    return new Metric { Label = "FPS", Brush = "AccentGreenBrush", Value = Formatting.Number(g.Frames.Fps), Detail = "1 % " + Formatting.Number(g.Frames.OnePercentLowFps) };
            }
        }
    }

    internal abstract class FloatingWindow : Window
    {
        protected readonly Border Card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 11) };

        protected FloatingWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Segoe UI"); UseLayoutRounding = true;
            Card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            Card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Content = Card;
            AppServices.Current.SnapshotTaken += OnSnapshot;
            Closed += (s, e) => AppServices.Current.SnapshotTaken -= OnSnapshot;
            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); Moved(); } };
        }

        private void OnSnapshot(SystemSnapshot s) { Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded) Render(s); })); }
        protected abstract void Render(SystemSnapshot s);
        protected virtual void Moved() { }

        /// <summary>Ramène la fenêtre à l'écran si un moniteur a été débranché.</summary>
        protected void KeepVisible()
        {
            Left = Math.Max(SystemParameters.VirtualScreenLeft, Math.Min(Left, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80));
            Top = Math.Max(SystemParameters.VirtualScreenTop, Math.Min(Top, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60));
        }

        protected static TextBlock Text(double size, string brush, bool strong = false)
        {
            var t = new TextBlock { FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        protected static MenuItem Item(string text, Action action) { var i = new MenuItem { Header = L.T(text) }; i.Click += (s, e) => action(); return i; }
    }

    internal sealed class WidgetWindow : FloatingWindow
    {
        private readonly WidgetConfig _config;
        private readonly TextBlock _label, _value, _detail;
        private readonly LineChart _chart = new LineChart { Height = 34, Minimal = true, Capacity = 60, Margin = new Thickness(0, 5, 0, 0) };
        private readonly List<double?> _values = new List<double?>();
        public string Kind { get { return _config.Kind; } }

        public WidgetWindow(WidgetConfig config, Action<string> remove)
        {
            _config = config;
            Title = "TUF Monitor · " + config.Kind;
            Width = 172; SizeToContent = SizeToContent.Height; ShowActivated = false;
            Left = config.Left; Top = config.Top;
            var stack = new StackPanel();
            var line = new DockPanel();
            _label = Text(11, "TextSecondaryBrush", true);
            _detail = Text(11.5, "TextSecondaryBrush");
            DockPanel.SetDock(_detail, Dock.Right);
            line.Children.Add(_detail); line.Children.Add(_label);
            _value = Text(25, "TextPrimaryBrush", true);
            stack.Children.Add(line); stack.Children.Add(_value);
            if (config.Kind != "fps") stack.Children.Add(_chart);
            Card.Child = stack;
            ContextMenu = new ContextMenu();
            ContextMenu.Items.Add(Item(L.T("Retirer ce widget"), () => remove(config.Kind)));
            Loaded += (s, e) => { KeepVisible(); foreach (SystemSnapshot old in AppServices.Current.Recent().Skip(60)) _values.Add(Metric.Read(config.Kind, old).Percent); if (AppServices.Current.Latest != null) Render(AppServices.Current.Latest); };
        }

        protected override void Moved() { _config.Left = Left; _config.Top = Top; AppServices.Current.Config.Save(); }

        protected override void Render(SystemSnapshot s)
        {
            Metric m = Metric.Read(_config.Kind, s);
            _label.Text = m.Label; _value.Text = m.Value; _detail.Text = m.Detail;
            _label.SetResourceReference(TextBlock.ForegroundProperty, m.Brush);
            _chart.SetResourceReference(LineChart.AccentProperty, m.Brush);
            _values.Add(m.Percent);
            if (_values.Count > 60) _values.RemoveAt(0);
            _chart.Values = _values.ToArray();
        }
    }

    internal sealed class CompactWindow : FloatingWindow
    {
        private readonly Dictionary<string, TextBlock[]> _rows = new Dictionary<string, TextBlock[]>();

        public CompactWindow(Action expand)
        {
            Title = "TUF Monitor"; Width = 236; SizeToContent = SizeToContent.Height; ShowInTaskbar = true;
            Topmost = AppServices.Current.Config.Value.Appearance.CompactTopmost;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var stack = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var button = new Button { Content = L.T("Agrandir"), Style = (Style)Application.Current.FindResource("GhostButton"), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0), FontSize = 11 };
            button.Click += (s, e) => expand();
            DockPanel.SetDock(button, Dock.Right);
            TextBlock title = Text(11, "AccentCyanBrush", true);
            title.Text = "TUF MONITOR"; title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(button); head.Children.Add(title);
            stack.Children.Add(head);
            foreach (string kind in AppearanceConfig.WidgetKinds)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                TextBlock label = Text(12, "TextSecondaryBrush", true), value = Text(13, "TextPrimaryBrush", true), detail = Text(12, "TextSecondaryBrush");
                label.Width = 62; detail.Width = 62; detail.TextAlignment = TextAlignment.Right; value.TextAlignment = TextAlignment.Right;
                DockPanel.SetDock(detail, Dock.Right);
                row.Children.Add(label); row.Children.Add(detail); row.Children.Add(value);
                label.SetValue(DockPanel.DockProperty, Dock.Left);
                stack.Children.Add(row);
                _rows[kind] = new[] { label, value, detail };
            }
            Card.Child = stack;
            Loaded += (s, e) => { if (AppServices.Current.Latest != null) Render(AppServices.Current.Latest); };
        }

        protected override void Render(SystemSnapshot s)
        {
            foreach (var row in _rows)
            {
                Metric m = Metric.Read(row.Key, s);
                row.Value[0].Text = m.Label; row.Value[1].Text = m.Value; row.Value[2].Text = m.Detail;
                row.Value[0].SetResourceReference(TextBlock.ForegroundProperty, m.Brush);
            }
        }
    }
}
