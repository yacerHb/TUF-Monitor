using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TufMonitor.ViewModels;
using TufMonitor.Views;

namespace TufMonitor.Tests
{
    /// <summary>Une seule instance de Application est permise par processus : elle est partagée par les tests graphiques.</summary>
    internal static class UiHost
    {
        private static TufMonitor.App _app;
        public static readonly string ScreenshotDirectory = Environment.GetEnvironmentVariable("TUF_SCREENSHOTS");

        public static void EnsureApp()
        {
            if (_app != null) return;
            TufMonitor.App.HostedByTests = true;
            // Hors de Application.Run, les « await » des pages doivent tout de même revenir sur ce fil.
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            _app = new TufMonitor.App();
            _app.InitializeComponent();
            _app.ShutdownMode = ShutdownMode.OnExplicitShutdown; // après InitializeComponent, qui applique App.xaml
        }

        public static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        public static void Capture(FrameworkElement element, string name)
        {
            if (string.IsNullOrEmpty(ScreenshotDirectory)) return;
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap(Math.Max(1, (int)element.ActualWidth), Math.Max(1, (int)element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (DrawingContext dc = backdrop.RenderOpen())
            {
                var area = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
                dc.DrawRectangle((Brush)Application.Current.FindResource("AppBackgroundBrush"), null, area);
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, area);
            }
            bitmap.Render(backdrop);
            var encoder = new JpegBitmapEncoder { QualityLevel = 82 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(ScreenshotDirectory);
            using (FileStream file = File.Create(Path.Combine(ScreenshotDirectory, name + ".jpg"))) encoder.Save(file);
        }
    }

    public sealed class UiSmokeTests
    {
        [Test]
        public void MainWindowLoadsReadOnlyGaugeBindingsAndControlNavigation()
        {
            // Construit l'interface sans l'afficher, sans surveillance ni commande système.
            UiHost.EnsureApp();
            var window = new MainWindow();
            try
            {
                window.Measure(new Size(1200, 760));
                window.Arrange(new Rect(0, 0, 1200, 760));
                window.UpdateLayout();

                foreach (string name in new[] { "CpuGauge", "RamGauge", "GpuGauge", "DiskGauge" })
                {
                    var gauge = window.FindName(name) as ProgressBar;
                    Assert.NotNull(gauge, "Barre de monitoring absente : " + name);
                    Binding binding = BindingOperations.GetBinding(gauge, RangeBase.ValueProperty);
                    Assert.NotNull(binding);
                    Assert.Equal(BindingMode.OneWay, binding.Mode);
                }

                Assert.NotNull(window.FindName("PcControlsPage"));
                Assert.NotNull(window.FindName("AsusControlsPage"));
                var vm = (MainViewModel)window.DataContext;
                Assert.True(vm.IsDashboardVisible);
                vm.Navigate("controls");
                Assert.True(vm.IsControlsVisible);
                Assert.False(vm.IsDashboardVisible);
                vm.Navigate("asus");
                Assert.True(vm.IsAsusVisible);
                Assert.False(vm.IsControlsVisible);
                vm.Navigate("dashboard");
                Assert.False(vm.IsAsusVisible);
                Assert.True(vm.IsDashboardVisible);
                Assert.False(vm.IsControlsVisible);
            }
            finally { window.Close(); }
        }

        [Test]
        public void ThemesWidgetsCompactAndEnglish_Render()
        {
            UiHost.EnsureApp();
            var services = TufMonitor.Services.AppServices.Current;
            var look = services.Config.Value.Appearance;
            var saved = TufMonitor.Services.JsonStore.Serialize(look);
            MainWindow window = null;
            try
            {
                UiTranslator.Missing.Clear();
                TufMonitor.Services.L.Use("en");
                look.TrayIcon = true;
                window = new MainWindow { ShowActivated = false, Width = 1200, Height = 760 };
                window.Show();
                UiHost.Pump(2500);
                var vm = (MainViewModel)window.DataContext;
                foreach (string page in new[] { "gaming", "remote", "automation", "diagnostics", "settings", "asus", "controls", "history", "processes", "hardware" }) { vm.Navigate(page); UiHost.Pump(page == "diagnostics" ? 5000 : 500); UiHost.Capture((FrameworkElement)window.Content, "en-" + page); }
                Assert.Equal("", string.Join(" | ", UiTranslator.Missing), "Textes sans traduction anglaise");
                Assert.Equal("Hardware & system", vm.PageTitle);

                foreach (string theme in new[] { "purple", "light" })
                {
                    look.Theme = theme;
                    look.Accent = null;
                    look.Cards = theme == "purple" ? new System.Collections.Generic.List<string> { "gpu", "cpu", "battery" } : new System.Collections.Generic.List<string> { "cpu", "ram", "gpu", "disk", "battery" };
                    ThemeManager.Apply(look);
                    window.ApplyAppearance();
                    vm.Navigate("dashboard");
                    UiHost.Pump(1500);
                    UiHost.Capture((FrameworkElement)window.Content, "theme-" + theme);
                    vm.Navigate("settings");
                    UiHost.Pump(500);
                    UiHost.Capture((FrameworkElement)window.Content, "theme-" + theme + "-settings");
                }
                look.Theme = "dark";
                look.Widgets.Add(new TufMonitor.Services.WidgetConfig { Kind = "cpu", Left = 10, Top = 10 });
                ThemeManager.Apply(look);
                window.ApplyAppearance();
                UiHost.Pump(1500);
                foreach (Window other in Application.Current.Windows) if (other.Title == "TUF Monitor · cpu") UiHost.Capture((FrameworkElement)other.Content, "widget");
                window.ShowCompact();
                UiHost.Pump(1500);
                Assert.False(window.IsVisible, "Le mode compact doit remplacer la fenêtre.");
                foreach (Window other in Application.Current.Windows) if (other.Width == 236) UiHost.Capture((FrameworkElement)other.Content, "compact");
                window.BringToFront();
                UiHost.Pump(300);
                Assert.True(window.IsVisible);
            }
            finally
            {
                TufMonitor.Services.L.Use("fr");
                services.Config.Value.Appearance = TufMonitor.Services.JsonStore.Deserialize<TufMonitor.Services.AppearanceConfig>(saved);
                services.Config.Save();
                ThemeManager.Apply(services.Config.Value.Appearance);
                if (window != null) window.Close();
            }
        }

        /// <summary>Démarre le vrai serveur le temps d'une capture, puis restaure la configuration.</summary>
        private static void ShowPairing(Window window)
        {
            var services = TufMonitor.Services.AppServices.Current;
            services.Config.Value.Remote.Enabled = true;
            services.Remote.Apply();
            Assert.True(services.Remote.Running, services.Remote.LastError);
            UiHost.Pump(300);
            var panel = ((Panel)window.FindName("PageHost")).Children[1];
            ((Button)((FrameworkElement)panel).FindName("PairButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(services.Remote.Security.PairingActive);
            string status;
            using (var client = new System.Net.WebClient()) status = client.DownloadString("http://127.0.0.1:" + services.Remote.Port + "/api/hello");
            Assert.Contains("\"pairing\":true", status);
            UiHost.Pump(400);
            UiHost.Capture((FrameworkElement)window.Content, "remote-pairing");
            services.Config.Value.Remote.Enabled = false;
            services.Remote.Apply();
            Assert.False(services.Remote.Running);
            UiHost.Pump(300);
        }

        [Test]
        public void EveryPageRendersWithLiveMonitoring()
        {
            UiHost.EnsureApp();
            var window = new MainWindow { ShowActivated = false, Width = 1200, Height = 760 };
            try
            {
                window.Show();
                var vm = (MainViewModel)window.DataContext;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!vm.HasHistory && watch.ElapsedMilliseconds < 25000) UiHost.Pump(250);
                Console.WriteLine("  MESURE  premier échantillon après " + watch.ElapsedMilliseconds + " ms");
                Assert.True(vm.HasHistory, "Aucun échantillon (IsLoaded=" + window.IsLoaded + ", IsVisible=" + window.IsVisible + ", ActualWidth=" + window.ActualWidth + ", " + vm.LastUpdateText + ", matériel=" + vm.IsHardwareLoaded + ") : " + string.Join(" | ", TufMonitor.Services.AppLog.Tail()));
                UiHost.Pump(4000);
                foreach (string page in new[] { "dashboard", "controls", "asus", "gaming", "processes", "hardware", "history", "remote", "automation", "diagnostics", "settings" })
                {
                    vm.Navigate(page);
                    UiHost.Pump(page == "asus" ? 2500 : 1300);
                    if (page == "remote") ShowPairing(window);
                    UiHost.Capture((FrameworkElement)window.Content, page);
                }

                vm.Navigate("diagnostics");
                var diagnostics = (DiagnosticPanel)((Panel)window.FindName("PageHost")).Children[3];
                var found = (Panel)diagnostics.FindName("FindingList");
                for (int i = 0; i < 80 && found.Children.Count == 0; i++) UiHost.Pump(250);
                Assert.True(found.Children.Count > 0, "Le diagnostic n'a rien produit.");
                UiHost.Pump(300);
                UiHost.Capture((FrameworkElement)window.Content, "diagnostics");
                foreach (string tab in new[] { "Services", "Network" })
                {
                    diagnostics.Select(tab);
                    UiHost.Pump(1500);
                    UiHost.Capture((FrameworkElement)window.Content, "diagnostics-" + tab.ToLowerInvariant());
                }

                // Éditeur de règle ouvert, puis un raccourci global enregistré et libéré.
                vm.Navigate("automation");
                var automation = (UserControl)((Panel)window.FindName("PageHost")).Children[2];
                foreach (string part in new[] { "NewRule_Click" })
                    typeof(AutomationPanel).GetMethod(part, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(automation, new object[] { null, null });
                UiHost.Pump(400);
                UiHost.Capture((FrameworkElement)window.Content, "automation-editor");
                var config = TufMonitor.Services.AppServices.Current.Config.Value.Automation;
                config.Hotkeys.Add(new TufMonitor.Automation.Hotkey { Keys = "Ctrl+Alt+F9", Action = new TufMonitor.Automation.RuleAction("VolumeStep", "5") });
                config.Hotkeys.Add(new TufMonitor.Automation.Hotkey { Keys = "Ctrl+Alt+F9", Action = new TufMonitor.Automation.RuleAction("VolumeStep", "-5") });
                MainWindow.Hotkeys.Refresh();
                Assert.Equal(1, MainWindow.Hotkeys.Conflicts.Count, "Un doublon doit être signalé comme conflit.");
                config.Hotkeys.Clear();
                MainWindow.Hotkeys.Refresh();

                GamingOverlay.Preview = true;
                UiHost.Pump(1500);
                foreach (Window other in Application.Current.Windows)
                    if (other is GamingOverlay) { Assert.True(other.IsVisible, "Overlay absent en aperçu."); UiHost.Capture((FrameworkElement)other.Content, "overlay"); }
                GamingOverlay.Preview = false;
            }
            finally { window.Close(); }
        }
    }
}
