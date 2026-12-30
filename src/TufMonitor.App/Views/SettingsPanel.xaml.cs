using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    public partial class SettingsPanel : UserControl
    {
        private readonly AppServices _services = AppServices.Current;
        private bool _loading;
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "cpu", L.T("Processeur") }, { "ram", L.T("Mémoire vive") }, { "gpu", L.T("Carte graphique") }, { "disk", L.T("Stockage") }, { "battery", L.T("Batterie") }, { "fps", "FPS" }
        };

        public SettingsPanel()
        {
            InitializeComponent();
            Load();
        }

        private AppearanceConfig Look { get { return _services.Config.Value.Appearance; } }
        private NotificationConfig Alerts { get { return _services.Config.Value.Notifications; } }
        private static MainWindow Main { get { return Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(); } }

        private void Load()
        {
            _loading = true;
            ThemeBox.SelectedItem = ThemeBox.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == Look.Theme);
            LanguageBox.SelectedItem = LanguageBox.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == Look.Language);
            HexBox.Text = Look.Accent ?? "";
            TraySwitch.IsChecked = Look.TrayIcon; CloseSwitch.IsChecked = Look.CloseToTray; TopmostSwitch.IsChecked = Look.CompactTopmost; ChartsSwitch.IsChecked = Look.ShowCharts;
            CloseSwitch.IsEnabled = Look.TrayIcon;
            WeeklySwitch.IsChecked = Look.WeeklyUpdateCheck;
            AboutText.Text = "TUF Monitor " + typeof(App).Assembly.GetName().Version.ToString(3) + (ConfigStore.Portable ? " · " + L.T("version portable") : "");
            NotifySwitch.IsChecked = Alerts.Enabled; QuietSwitch.IsChecked = Alerts.QuietInGame;
            try { AutoStartSwitch.IsChecked = AutoStart.Enabled; } catch { AutoStartSwitch.IsEnabled = false; }
            _loading = false;

            AccentList.Children.Clear();
            foreach (var accent in ThemePalette.Accents)
            {
                string value = accent.Value;
                int rgb;
                ThemePalette.TryParse(value, out rgb);
                var swatch = new Button { Width = 26, Height = 26, Margin = new Thickness(0, 0, 7, 4), Style = (Style)FindResource("GhostButton"), Padding = new Thickness(0), Background = new SolidColorBrush(ThemeManager.ToColor(rgb)), ToolTip = L.T(accent.Key) };
                System.Windows.Automation.AutomationProperties.SetName(swatch, L.T(accent.Key));
                swatch.Click += (s, e) => { Look.Accent = value; HexBox.Text = value; Save(); };
                AccentList.Children.Add(swatch);
            }
            RenderCards();
            RenderWidgets();
            RenderAlerts();
        }

        private void Save()
        {
            _services.Config.Save();
            ThemeManager.Apply(Look);
            if (Main != null) Main.ApplyAppearance();
        }

        private void Appearance_Changed(object sender, SelectionChangedEventArgs e) { if (_loading) return; Look.Theme = (string)((ComboBoxItem)ThemeBox.SelectedItem).Tag; Save(); }

        private void Hex_Click(object sender, RoutedEventArgs e)
        {
            int rgb;
            string text = HexBox.Text.Trim();
            if (text.Length > 0 && !ThemePalette.TryParse(text, out rgb)) { StatusText.Text = L.T("Couleur attendue au format #RRGGBB."); return; }
            Look.Accent = text.Length == 0 ? null : "#" + text.TrimStart('#').ToUpperInvariant();
            Save();
        }

        private void Language_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            Look.Language = (string)((ComboBoxItem)LanguageBox.SelectedItem).Tag;
            _services.Config.Save();
            StatusText.Text = Look.Language == "en" ? L.T("Restart TUF Monitor to switch to English.") : L.T("Redémarrez TUF Monitor pour passer en français.");
        }

        private void Behaviour_Changed(object sender, RoutedEventArgs e)
        {
            Look.TrayIcon = TraySwitch.IsChecked == true;
            Look.CloseToTray = Look.TrayIcon && CloseSwitch.IsChecked == true;
            CloseSwitch.IsEnabled = Look.TrayIcon;
            Look.CompactTopmost = TopmostSwitch.IsChecked == true;
            Look.ShowCharts = ChartsSwitch.IsChecked == true;
            Alerts.Enabled = NotifySwitch.IsChecked == true;
            Alerts.QuietInGame = QuietSwitch.IsChecked == true;
            Save();
        }

        private void AutoStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                AutoStart.Set(AutoStartSwitch.IsChecked == true, typeof(App).Assembly.Location);
                if (AutoStartSwitch.IsChecked == true && !Look.TrayIcon) { TraySwitch.IsChecked = true; Behaviour_Changed(null, null); }
            }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private void Weekly_Click(object sender, RoutedEventArgs e) { Look.WeeklyUpdateCheck = WeeklySwitch.IsChecked == true; _services.Config.Save(); }

        private string _updateUrl;
        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_updateUrl != null) { using (Process.Start(new ProcessStartInfo(_updateUrl) { UseShellExecute = true })) { } return; }
            UpdateButton.IsEnabled = false;
            UpdateText.Text = L.T("Vérification en cours…");
            try
            {
                Version current = typeof(App).Assembly.GetName().Version;
                UpdateInfo info = await System.Threading.Tasks.Task.Run(() => UpdateChecker.Check(current));
                if (info == null) UpdateText.Text = L.T("Aucune version publiée pour le moment.");
                else if (!info.IsNewer) UpdateText.Text = L.T("TUF Monitor est à jour.");
                else
                {
                    _updateUrl = info.Url;
                    UpdateText.Text = L.T("Nouvelle version disponible :") + " " + info.Version;
                    UpdateButton.Content = L.T("Ouvrir la page de téléchargement");
                }
            }
            catch (Exception ex) { UpdateText.Text = L.T("Vérification impossible :") + " " + ex.Message; }
            finally { UpdateButton.IsEnabled = true; }
        }

        private void Compact_Click(object sender, RoutedEventArgs e) { if (Main != null) Main.ShowCompact(); }

        private Button Small(string text, Action action, bool enabled = true)
        {
            var b = new Button { Content = text, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(6, 0, 0, 0), IsEnabled = enabled };
            b.Click += (s, e) => action();
            DockPanel.SetDock(b, Dock.Right);
            return b;
        }

        private void RenderCards()
        {
            CardList.Children.Clear();
            foreach (string key in Look.Cards.Concat(AppearanceConfig.AllCards.Except(Look.Cards)).ToArray())
            {
                string k = key;
                int index = Look.Cards.IndexOf(k);
                var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                if (index >= 0)
                {
                    Button down = Small("↓", () => Move(k, 1), index < Look.Cards.Count - 1), up = Small("↑", () => Move(k, -1), index > 0);
                    System.Windows.Automation.AutomationProperties.SetName(down, L.T("Descendre")); System.Windows.Automation.AutomationProperties.SetName(up, L.T("Monter"));
                    row.Children.Add(down); row.Children.Add(up);
                }
                var toggle = new CheckBox { Content = L.T(Names[k]), IsChecked = index >= 0, Style = (Style)FindResource("Switch") };
                toggle.Click += (s, e) =>
                {
                    if (toggle.IsChecked == true) Look.Cards.Add(k);
                    else if (Look.Cards.Count > 1) Look.Cards.Remove(k);
                    Save(); RenderCards();
                };
                row.Children.Add(toggle);
                CardList.Children.Add(row);
            }
        }

        private void Move(string key, int offset)
        {
            int i = Look.Cards.IndexOf(key);
            Look.Cards.RemoveAt(i);
            Look.Cards.Insert(i + offset, key);
            Save(); RenderCards();
        }

        public void RenderWidgets()
        {
            WidgetList.Children.Clear();
            foreach (string kind in AppearanceConfig.WidgetKinds)
            {
                string k = kind;
                var toggle = new CheckBox { Content = L.T(Names[k]), IsChecked = Look.Widgets.Any(w => w.Kind == k), Style = (Style)FindResource("Switch"), Margin = new Thickness(0, 3, 20, 3) };
                toggle.Click += (s, e) =>
                {
                    if (toggle.IsChecked == true) Look.Widgets.Add(new WidgetConfig { Kind = k, Left = SystemParameters.WorkArea.Right - 200, Top = 40 + 110 * Look.Widgets.Count });
                    else Look.Widgets.RemoveAll(w => w.Kind == k);
                    Save();
                };
                WidgetList.Children.Add(toggle);
            }
        }

        private void RenderAlerts()
        {
            AlertList.Children.Clear();
            foreach (AlertConfig alert in Alerts.Alerts)
            {
                AlertConfig a = alert;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
                var threshold = new TextBox { Text = a.Threshold.ToString(), Style = (Style)FindResource("SearchTextBoxStyle"), Width = 48, Padding = new Thickness(6, 4, 6, 4), MaxLength = 3, ToolTip = L.T("Seuil en %") };
                var message = new TextBox { Text = a.Message ?? L.T(SystemAlerts.DefaultMessage(a.Kind)), Style = (Style)FindResource("SearchTextBoxStyle"), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(46, 3, 0, 0), MaxLength = 120, ToolTip = L.T("Message affiché") };
                var toggle = new CheckBox { Content = L.T(SystemAlerts.Title(a.Kind)), IsChecked = a.Enabled, Style = (Style)FindResource("Switch") };
                Action store = () =>
                {
                    int v;
                    if (int.TryParse(threshold.Text, out v)) a.Threshold = v;
                    string text = message.Text.Trim();
                    a.Message = text.Length == 0 || text == L.T(SystemAlerts.DefaultMessage(a.Kind)) ? null : text;
                    a.Enabled = toggle.IsChecked == true;
                    _services.Config.Save();
                    threshold.Text = a.Threshold.ToString();
                };
                toggle.Click += (s, e) => store(); threshold.LostFocus += (s, e) => store(); message.LostFocus += (s, e) => store();
                DockPanel.SetDock(message, Dock.Bottom); DockPanel.SetDock(threshold, Dock.Right);
                row.Children.Add(message); row.Children.Add(threshold); row.Children.Add(toggle);
                AlertList.Children.Add(row);
            }
        }

        private void TestNotification_Click(object sender, RoutedEventArgs e) { ToastWindow.Show("TUF Monitor", L.T("Les notifications s'affichent ici."), "info"); }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Filter = "TUF Monitor (*.json)|*.json", FileName = "tuf-monitor-reglages-" + DateTime.Now.ToString("yyyyMMdd") + ".json" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { File.WriteAllText(dialog.FileName, JsonStore.Serialize(_services.Config.Value), new UTF8Encoding(false)); StatusText.Text = L.T("Réglages exportés."); }
            catch (Exception ex) { StatusText.Text = ex.Message; }
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "TUF Monitor (*.json)|*.json" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 1048576) throw new InvalidDataException(L.T("Fichier trop volumineux."));
                int programs;
                AppConfig config = ConfigStore.ReadImport(File.ReadAllText(dialog.FileName, Encoding.UTF8), out programs);
                string question = L.T("Remplacer tous les réglages actuels ?") + "\n\n" + L.T("Règles :") + " " + config.Automation.Rules.Count + " · " + L.T("Jeux :") + " " + config.Gaming.Games.Count + " · " + L.T("Programmes que ce fichier permet de lancer :") + " " + programs
                    + "\n\n" + L.T("N'importez qu'un fichier de confiance. Le contrôle distant sera désactivé.");
                if (MessageBox.Show(Window.GetWindow(this), question, "TUF Monitor", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _services.Config.Replace(config);
                _services.Remote.Apply();
                if (MainWindow.Hotkeys != null) MainWindow.Hotkeys.Refresh();
                Load(); Save();
                StatusText.Text = L.T("Réglages importés. Redémarrez TUF Monitor pour actualiser toutes les pages.");
            }
            catch (Exception ex) { StatusText.Text = L.T("Import impossible :") + " " + ex.Message; }
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(ConfigStore.DataFolder);
            using (Process.Start(new ProcessStartInfo(ConfigStore.DataFolder) { UseShellExecute = true })) { }
        }
    }
}
