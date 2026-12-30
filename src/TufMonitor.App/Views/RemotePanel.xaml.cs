using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using TufMonitor.Remote;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    public partial class RemotePanel : UserControl
    {
        private readonly AppServices _services = AppServices.Current;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private DateTime _pairingEnds;

        public RemotePanel()
        {
            InitializeComponent();
            _timer.Tick += (s, e) => UpdatePairing();
        }

        private RemoteConfig Config { get { return _services.Config.Value.Remote; } }

        private void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            _services.Remote.Updated -= OnUpdated;
            if (IsVisible) { _services.Remote.Updated += OnUpdated; Render(); }
            else { _timer.Stop(); _services.Remote.Security.CancelPairing(); PairCard.Visibility = Visibility.Collapsed; }
        }

        private void OnUpdated() { Dispatcher.BeginInvoke(new Action(Render)); }

        private void Render()
        {
            RemoteService remote = _services.Remote;
            EnableSwitch.IsChecked = Config.Enabled;
            PowerSwitch.IsChecked = Config.AllowPower;
            if (!PortBox.IsKeyboardFocused) PortBox.Text = Config.Port.ToString();
            PairButton.IsEnabled = remote.Running;
            StatusText.Text = remote.LastError ?? (remote.Running ? L.T("Actif : ") + string.Join("  ·  ", remote.Urls())
                : L.T("Désactivé. Aucun port n'est ouvert tant que cette option reste éteinte."));
            ActivityText.Text = string.Join(Environment.NewLine, remote.Activity().Take(8));

            DeviceList.Children.Clear();
            PairedDevice[] devices = remote.Devices.All();
            if (devices.Length == 0) DeviceList.Children.Add(new TextBlock { Text = "Aucun appareil associé.", Style = (Style)FindResource("PanelText") });
            foreach (PairedDevice device in devices)
                DeviceList.Children.Add(Row(device.Name, L.T("vu le ") + Formatting.DateTimeFr(device.LastSeen), L.T("Révoquer"), () => remote.Devices.Remove(device.Id)));
            AppList.Children.Clear();
            foreach (RemoteApp app in Config.Apps.ToArray())
                AppList.Children.Add(Row(app.Name, null, L.T("Retirer"), () => { Config.Apps.Remove(app); _services.Config.Save(); }));
            if (PairCard.Visibility == Visibility.Visible && !remote.Security.PairingActive) UpdatePairing();
        }

        private UIElement Row(string name, string detail, string action, Action execute)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var button = new Button { Content = action, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
            button.Click += (s, e) => { execute(); Render(); };
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            row.Children.Add(new TextBlock { Text = name + (detail == null ? "" : "  ·  " + detail), Style = (Style)FindResource("PanelLabel"), TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        }

        private void Enable_Click(object sender, RoutedEventArgs e)
        {
            Config.Enabled = EnableSwitch.IsChecked == true;
            _services.Config.Save();
            _services.Remote.Apply();
        }

        private void Power_Click(object sender, RoutedEventArgs e) { Config.AllowPower = PowerSwitch.IsChecked == true; _services.Config.Save(); }

        private void Port_Click(object sender, RoutedEventArgs e)
        {
            int port;
            if (!int.TryParse(PortBox.Text, out port) || port < 1024 || port > 65535) { StatusText.Text = L.T("Le port doit être compris entre 1024 et 65535."); return; }
            Config.Port = port;
            _services.Config.Save();
            _services.Remote.Apply();
        }

        private void Pair_Click(object sender, RoutedEventArgs e)
        {
            string code = _services.Remote.Security.BeginPairing(), url = _services.Remote.Urls().First();
            _pairingEnds = DateTime.UtcNow + RemoteSecurity.PairingLifetime;
            QrImage.Source = Draw(QrCode.Encode(url + "#p=" + code));
            UrlText.Text = url;
            CodeText.Text = string.Join(" ", Enumerable.Range(0, 4).Select(i => code.Substring(i * 4, 4)));
            PairCard.Visibility = Visibility.Visible;
            UpdatePairing();
            _timer.Start();
        }

        private void UpdatePairing()
        {
            if (_services.Remote.Security.PairingActive)
            {
                TimeSpan left = _pairingEnds - DateTime.UtcNow;
                PairHint.Text = L.T("Code à usage unique, valable encore ") + left.ToString(@"m\:ss") + ".";
                return;
            }
            _timer.Stop();
            PairCard.Visibility = Visibility.Collapsed;
        }

        public static BitmapSource Draw(QrCode code)
        {
            const int quiet = 2;
            int size = code.Size + 2 * quiet;
            var pixels = new byte[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;
            for (int y = 0; y < code.Size; y++) for (int x = 0; x < code.Size; x++) if (code[x, y]) pixels[(y + quiet) * size + x + quiet] = 0;
            BitmapSource image = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
            image.Freeze();
            return image;
        }

        private void AddApp_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = L.T("Choisir une application"), Filter = "Programmes et raccourcis (*.exe;*.lnk)|*.exe;*.lnk", DereferenceLinks = false };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            Config.Apps.Add(new RemoteApp { Id = "app:" + Guid.NewGuid().ToString("N").Substring(0, 12), Name = Path.GetFileNameWithoutExtension(dialog.FileName), Path = dialog.FileName });
            _services.Config.Save();
            Render();
        }
    }
}
