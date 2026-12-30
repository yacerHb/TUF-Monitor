using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    /// <summary>
    /// Fenêtre Windows ordinaire, transparente aux clics, placée au-dessus du jeu. Elle ne touche pas au processus du jeu ;
    /// en contrepartie, elle n'est pas visible en plein écran exclusif.
    /// </summary>
    public partial class GamingOverlay : Window
    {
        public static bool Preview;
        private readonly AppServices _services = AppServices.Current;

        public GamingOverlay()
        {
            InitializeComponent();
            _services.SnapshotTaken += OnSnapshot;
            Closed += (s, e) => _services.SnapshotTaken -= OnSnapshot;
        }

        private void Overlay_SourceInitialized(object sender, EventArgs e)
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            // TRANSPARENT | TOOLWINDOW | NOACTIVATE : clics transmis au jeu, absent de Alt+Tab, jamais actif.
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x80 | 0x8000000);
        }

        private void OnSnapshot(SystemSnapshot snapshot) { Dispatcher.BeginInvoke(new Action(() => Render(snapshot))); }

        public void Render(SystemSnapshot s)
        {
            GamingState state = _services.Gaming.State;
            GamingConfig config = _services.Config.Value.Gaming;
            bool visible = Preview || (state.Game != null && config.ShowOverlay);
            if (!visible) { if (IsVisible) Hide(); return; }

            FpsText.Text = Formatting.Number(state.Frames.Fps) + " FPS";
            LowText.Text = state.Frames.Fps.HasValue || state.Frames.OnePercentLowFps.HasValue
                ? "1 % low : " + Formatting.Number(state.Frames.OnePercentLowFps) + " · " + Formatting.Number(state.Frames.FrametimeMs, 1) + " ms"
                : state.Game == null ? L.T("Aperçu : aucun jeu en cours") : _services.Gaming.Feed.State == FeedState.NeedsElevation ? L.T("FPS : autorisation requise") : L.T("FPS en attente…");
            CpuText.Text = Pair(s.Cpu.UsagePercent, s.CpuTemperatureC);
            GpuText.Text = Pair(s.Gpu.UsagePercent, s.Gpu.TemperatureC);
            RamText.Text = s.Memory.IsAvailable ? Gb(s.Memory.UsedBytes) + " / " + Gb(s.Memory.TotalBytes) + " Go" : Formatting.Missing;
            VramText.Text = s.Gpu.MemoryUsedBytes.HasValue && s.Gpu.MemoryTotalBytes.HasValue
                ? Gb(s.Gpu.MemoryUsedBytes.Value) + " / " + Gb(s.Gpu.MemoryTotalBytes.Value) + " Go" : Formatting.Missing;
            CardBackground.Color = Color.FromArgb((byte)(config.OverlayOpacity * 255 / 100), 0x0B, 0x11, 0x1C);
            if (!IsVisible) Show();
            Place(config.OverlayCorner);
        }

        private static string Gb(ulong bytes) { return Formatting.Number(bytes / 1073741824.0, 1); }
        private static string Pair(double? usage, double? temperature) { return Formatting.Percent(usage) + "  |  " + Formatting.Temperature(temperature); }

        private void Place(string corner)
        {
            const double margin = 18;
            Left = corner.EndsWith("Right", StringComparison.Ordinal) ? SystemParameters.PrimaryScreenWidth - ActualWidth - margin : margin;
            Top = corner.StartsWith("Bottom", StringComparison.Ordinal) ? SystemParameters.PrimaryScreenHeight - ActualHeight - margin - 40 : margin;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    }
}
