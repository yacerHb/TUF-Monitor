using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
        public static HotkeyManager Hotkeys { get; private set; }
        private bool _started;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = _viewModel;
            _viewModel.PropertyChanged += (s, e) => { if (e.PropertyName == "CurrentPage") ShowPage(_viewModel.CurrentPage); };
            VersionText.Text = "v" + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
        }

        private static FrameworkElement CreatePage(string key)
        {
            switch (key)
            {
                case "gaming": return new GamingPanel();
                case "remote": return new RemotePanel();
                case "automation": return new AutomationPanel();
                case "diagnostics": return new DiagnosticPanel();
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
                _pages[key] = current;
                PageHost.Children.Add(current);
            }
            current.Visibility = Visibility.Visible;
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            ApplyDarkTitleBar();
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
            }
        }

        private void OnNotification(string title, string text, string category)
        {
            Dispatcher.BeginInvoke(new Action(() => ToastWindow.Show(title, text, category)));
        }

        public void BringToFront()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            AppServices.Current.Notification -= OnNotification;
            if (_overlay != null) _overlay.Close();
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
            ProcessActionText.Text = "Sélection : " + row.Name + " (PID " + row.PidText + ")";
        }

        private async void CloseProcess_Click(object sender, RoutedEventArgs e)
        {
            ProcessRow row = _selectedProcess;
            if (row == null) { ProcessActionText.Text = "Sélectionnez d'abord un processus."; return; }
            bool force = (string)((FrameworkElement)sender).Tag == "kill";
            string question = force ? "Forcer l'arrêt de " + row.Name + " ?\n\nLe travail non enregistré dans cette application sera perdu." : "Demander à " + row.Name + " de se fermer ?";
            if (MessageBox.Show(this, question, "Processus", MessageBoxButton.YesNo, force ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { ProcessActionText.Text = await System.Threading.Tasks.Task.Run(() => Diagnostics.ProcessControl.Close(row.Pid, row.Name, force)); }
            catch (Exception ex) { ProcessActionText.Text = ex.Message; }
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_viewModel.HasHistory) return;
            var dialog = new SaveFileDialog
            {
                Title = "Exporter l’historique TUF Monitor",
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

        /// <summary>Barre de titre sombre native (Windows 10 2004+ et Windows 11), sans chrome personnalisé.</summary>
        private void ApplyDarkTitleBar()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) return;
                int enabled = 1;
                if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
                }
                int captionColor = 0x001D140D; // COLORREF BGR de #0D141D
                int textColor = 0x00FAF5F0;    // COLORREF BGR de #F0F5FA
                DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(handle, 36, ref textColor, sizeof(int));
            }
            catch
            {
                // Attribut non supporté par une version ancienne de Windows : la barre de titre reste standard.
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);
    }
}
