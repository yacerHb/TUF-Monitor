using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using TufMonitor.ViewModels;

namespace TufMonitor.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel = new MainViewModel();
        private bool _started;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = _viewModel;
            VersionText.Text = "v" + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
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
                _viewModel.Start();
            }
        }

        public void BringToFront()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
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
