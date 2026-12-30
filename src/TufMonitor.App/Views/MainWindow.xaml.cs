using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using TufMonitor.Automation;
using TufMonitor.Services;
using TufMonitor.ViewModels;

namespace TufMonitor.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel = new MainViewModel();
        private readonly Dictionary<string, FrameworkElement> _pages = new Dictionary<string, FrameworkElement>();
        private GamingOverlay _overlay;
        private readonly List<WidgetWindow> _widgets = new List<WidgetWindow>();
        private CompactWindow _compact;
        private TrayIcon _tray;
        private bool _quitting;
        public static HotkeyManager Hotkeys { get; private set; }
        private bool _started;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = _viewModel;
            _viewModel.PropertyChanged += (s, e) => { if (e.PropertyName == "CurrentPage") ShowPage(_viewModel.CurrentPage); };
            IsVisibleChanged += (s, e) => UpdateDisplayed();
            StateChanged += (s, e) => UpdateDisplayed();
            UiTranslator.Apply(this);
            ApplyAppearance();
            VersionText.Text = "v" + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
        }

        private void UpdateDisplayed() { _viewModel.IsDisplayed = IsVisible && WindowState != WindowState.Minimized; }

        private static FrameworkElement CreatePage(string key)
        {
            switch (key)
            {
                case "gaming": return new GamingPanel();
                case "remote": return new RemotePanel();
                case "automation": return new AutomationPanel();
                case "diagnostics": return new DiagnosticPanel();
                case "settings": return new SettingsPanel();
                default: return null;
            }
        }

        private void ShowPage(string key)
        {
            foreach (RadioButton item in NavPanel.Children.OfType<RadioButton>()) item.IsChecked = (string)item.Tag == key;
            foreach (FrameworkElement page in _pages.Values) page.Visibility = Visibility.Collapsed;
            FrameworkElement current;
            if (!_pages.TryGetValue(key, out current))
            {
                current = CreatePage(key);
                if (current == null) return;
                UiTranslator.Apply(current);
                _pages[key] = current;
                PageHost.Children.Add(current);
            }
            current.Visibility = Visibility.Visible;
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            ThemeManager.TitleBar(this);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            foreach (RadioButton option in RefreshPanel.Children.OfType<RadioButton>())
            {
                int milliseconds;
                if (int.TryParse(Convert.ToString(option.Tag), out milliseconds) && milliseconds == _viewModel.RefreshIntervalMs)
                {
                    option.IsChecked = true;
                }
            }
            if (!_started)
            {
                _started = true;
                _overlay = new GamingOverlay();
                Hotkeys = new HotkeyManager(AppServices.Current, new WindowInteropHelper(this).Handle);
                AppServices.Current.Notification += OnNotification;
                _viewModel.Start();
                AppServices.Current.Remote.Apply();
                ApplyAppearance();
                CheckUpdates();
            }
        }

        private void OnNotification(string title, string text, string category)
        {
            Dispatcher.BeginInvoke(new Action(() => ToastWindow.Show(title, text, category)));
        }

        public void BringToFront()
        {
            if (_compact != null) { CompactWindow c = _compact; _compact = null; c.Close(); }
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        private async void CheckUpdates()
        {
            AppearanceConfig look = AppServices.Current.Config.Value.Appearance;
            if (!look.WeeklyUpdateCheck || DateTime.Now - look.LastUpdateCheck < TimeSpan.FromDays(7)) return;
            try
            {
                Version current = typeof(MainWindow).Assembly.GetName().Version;
                UpdateInfo info = await System.Threading.Tasks.Task.Run(() => UpdateChecker.Check(current));
                look.LastUpdateCheck = DateTime.Now;
                AppServices.Current.Config.Save();
                if (info != null && info.IsNewer) AppServices.Current.Notify(L.T("Mise à jour disponible"), "TUF Monitor " + info.Version + " · " + L.T("voir Paramètres"), "info");
            }
            catch (Exception ex) { AppLog.Error("Mise à jour", ex); }
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            AppServices.Current.Notification -= OnNotification;
            if (_overlay != null) _overlay.Close();
            if (_tray != null) _tray.Dispose();
            _quitting = true;
            if (_compact != null) _compact.Close();
            foreach (WidgetWindow w in _widgets.ToArray()) w.Close();
            if (Hotkeys != null) { Hotkeys.Dispose(); Hotkeys = null; }
            _viewModel.Dispose();
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element == null) return;
            _viewModel.Navigate(Convert.ToString(element.Tag));
        }

        private void RefreshOption_Click(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element == null) return;
            int milliseconds;
            if (int.TryParse(Convert.ToString(element.Tag), out milliseconds)) _viewModel.SetRefreshInterval(milliseconds);
        }

        private void Sort_Click(object sender, RoutedEventArgs e) { _viewModel.SetProcessSort((string)((FrameworkElement)sender).Tag); }

        // La liste est remplacée à chaque cycle : la sélection est mémorisée par PID.
        private ProcessRow _selectedProcess;
        private void ProcessGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = ProcessGrid.SelectedItem as ProcessRow;
            if (row == null) return;
            _selectedProcess = row;
            ProcessActionText.Text = L.T("Sélection : ") + row.Name + " (PID " + row.PidText + ")";
        }

        private async void CloseProcess_Click(object sender, RoutedEventArgs e)
        {
            ProcessRow row = _selectedProcess;
            if (row == null) { ProcessActionText.Text = L.T("Sélectionnez d'abord un processus."); return; }
            bool force = (string)((FrameworkElement)sender).Tag == "kill";
            string question = force ? L.T("Forcer l'arrêt de ") + row.Name + L.T(" ?\n\nLe travail non enregistré dans cette application sera perdu.") : L.T("Demander à ") + row.Name + L.T(" de se fermer ?");
            if (MessageBox.Show(this, question, L.T("Processus"), MessageBoxButton.YesNo, force ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { ProcessActionText.Text = await System.Threading.Tasks.Task.Run(() => Diagnostics.ProcessControl.Close(row.Pid, row.Name, force)); }
            catch (Exception ex) { ProcessActionText.Text = ex.Message; }
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_viewModel.HasHistory) return;
            var dialog = new SaveFileDialog
            {
                Title = L.T("Exporter l’historique TUF Monitor"),
                Filter = "Fichier CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "tuf-monitor-historique-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv"
            };
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(documents) && Directory.Exists(documents)) dialog.InitialDirectory = documents;
            if (dialog.ShowDialog(this) == true)
            {
                _viewModel.ExportHistory(dialog.FileName);
            }
        }

        /// <summary>Cartes, graphiques, widgets et icône, selon la configuration.</summary>
        public void ApplyAppearance()
        {
            AppearanceConfig look = AppServices.Current.Config.Value.Appearance;
            Arrange(CardPanel, look.Cards);
            Arrange(ChartPanel, look.ShowCharts ? look.Cards : new List<string>());
            int charts = ChartPanel.Children.Cast<FrameworkElement>().Count(c => c.Visibility == Visibility.Visible);
            ChartPanel.Columns = charts <= 1 ? 1 : 2;
            if (!_started) return;

            foreach (WidgetWindow w in _widgets.Where(w => look.Widgets.All(c => c.Kind != w.Kind)).ToArray()) { _widgets.Remove(w); w.Close(); }
            foreach (WidgetConfig c in look.Widgets.Where(c => _widgets.All(w => w.Kind != c.Kind)).ToArray())
            {
                var widget = new WidgetWindow(c, RemoveWidget);
                _widgets.Add(widget);
                widget.Show();
            }
            if (look.TrayIcon && _tray == null) _tray = new TrayIcon(BringToFront, ShowCompact, Quit);
            else if (!look.TrayIcon && _tray != null) { _tray.Dispose(); _tray = null; }
        }

        private static void Arrange(Panel panel, List<string> order)
        {
            var all = panel.Children.Cast<FrameworkElement>().ToList();
            panel.Children.Clear();
            foreach (FrameworkElement e in all.OrderBy(e => { int i = order.IndexOf((string)e.Tag); return i < 0 ? 100 : i; }))
            {
                e.Visibility = order.Contains((string)e.Tag) ? Visibility.Visible : Visibility.Collapsed;
                panel.Children.Add(e);
            }
        }

        private void RemoveWidget(string kind)
        {
            AppServices.Current.Config.Value.Appearance.Widgets.RemoveAll(w => w.Kind == kind);
            AppServices.Current.Config.Save();
            ApplyAppearance();
            FrameworkElement settings;
            if (_pages.TryGetValue("settings", out settings)) ((SettingsPanel)settings).RenderWidgets();
        }

        public void ShowCompact()
        {
            if (_compact == null)
            {
                _compact = new CompactWindow(BringToFront);
                _compact.Closed += (s, e) => { _compact = null; if (!_quitting && !IsVisible) BringToFront(); };
                _compact.Show();
            }
            Hide();
        }

        private void Quit() { _quitting = true; Close(); }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_quitting || _tray == null || !AppServices.Current.Config.Value.Appearance.CloseToTray) { _quitting = true; return; }
            e.Cancel = true;
            Hide();
        }
    }
}
