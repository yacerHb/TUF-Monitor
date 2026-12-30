using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TufMonitor.Gaming;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    public partial class GamingPanel : UserControl
    {
        private readonly AppServices _services = AppServices.Current;
        private bool _loading;

        public GamingPanel()
        {
            InitializeComponent();
            LoadOptions();
            RenderGames();
            _services.Gaming.GameStopped += g => Dispatcher.BeginInvoke(new Action(RenderSessions));
        }

        private GamingConfig Config { get { return _services.Config.Value.Gaming; } }

        private void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            _services.SnapshotTaken -= OnSnapshot;
            if (!IsVisible) return;
            _services.SnapshotTaken += OnSnapshot;
            RenderSessions();
            RenderState();
        }

        private void OnSnapshot(SystemSnapshot s) { Dispatcher.BeginInvoke(new Action(RenderState)); }

        private void RenderState()
        {
            GamingState state = _services.Gaming.State;
            PresentFeed feed = _services.Gaming.Feed;
            GameTitle.Text = state.Game == null ? L.T("Aucun jeu en cours") : state.Game.Name;
            FeedText.Text = state.Game == null && feed.State == FeedState.Stopped
                ? L.T("La mesure démarre automatiquement quand un jeu de la bibliothèque passe au premier plan.")
                : feed.Message + (state.FpsSource == null ? "" : " Source : " + state.FpsSource + ".");
            ElevateButton.Visibility = feed.State == FeedState.NeedsElevation || (feed.State == FeedState.Stopped && state.Game == null) ? Visibility.Visible : Visibility.Collapsed;
            FrameSnapshot f = state.Frames;
            FpsValue.Text = Formatting.Number(f.Fps);
            FrametimeValue.Text = Formatting.Number(f.FrametimeMs, 1);
            AverageValue.Text = Formatting.Number(f.AverageFps);
            LowValue.Text = Formatting.Number(f.OnePercentLowFps);
            MinimumValue.Text = Formatting.Number(f.MinimumFps);
            MaximumValue.Text = Formatting.Number(f.MaximumFps);
        }

        private void LoadOptions()
        {
            _loading = true;
            DetectSwitch.IsChecked = Config.DetectGames;
            OverlaySwitch.IsChecked = Config.ShowOverlay;
            AlertSwitch.IsChecked = Config.AlertsEnabled;
            OpacitySlider.Value = Config.OverlayOpacity;
            CpuAlertSlider.Value = Config.CpuAlertC;
            GpuAlertSlider.Value = Config.GpuAlertC;
            CornerBox.SelectedItem = CornerBox.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == Config.OverlayCorner);
            CpuAlertText.Text = Config.CpuAlertC + " °C";
            GpuAlertText.Text = Config.GpuAlertC + " °C";
            _loading = false;
        }

        private void Option_Changed(object sender, RoutedEventArgs e) { SaveOptions(); }
        private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { SaveOptions(); }

        private void SaveOptions()
        {
            if (_loading || !IsLoaded) return;
            Config.DetectGames = DetectSwitch.IsChecked == true;
            Config.ShowOverlay = OverlaySwitch.IsChecked == true;
            Config.AlertsEnabled = AlertSwitch.IsChecked == true;
            Config.OverlayOpacity = (int)OpacitySlider.Value;
            Config.CpuAlertC = (int)CpuAlertSlider.Value;
            Config.GpuAlertC = (int)GpuAlertSlider.Value;
            Config.OverlayCorner = (string)((ComboBoxItem)CornerBox.SelectedItem).Tag;
            CpuAlertText.Text = Config.CpuAlertC + " °C";
            GpuAlertText.Text = Config.GpuAlertC + " °C";
            _services.Config.Save();
        }

        private void Preview_Click(object sender, RoutedEventArgs e) { GamingOverlay.Preview = PreviewSwitch.IsChecked == true; }

        private void Elevate_Click(object sender, RoutedEventArgs e)
        {
            _services.Gaming.Feed.TryStart(); // sans UAC si l'utilisateur appartient au groupe autorisé
            if (_services.Gaming.Feed.State == FeedState.NeedsElevation) _services.Gaming.Feed.StartElevated();
            RenderState();
        }

        private void RenderGames()
        {
            GameList.Children.Clear();
            LibraryStatus.Text = Config.Games.Count == 0
                ? L.T("Aucun jeu enregistré. Recherchez vos bibliothèques ou ajoutez un exécutable.")
                : Config.Games.Count + (Config.Games.Count > 1 ? L.T(" jeux") : L.T(" jeu")) + L.T(" · le profil ASUS choisi est appliqué pendant la partie, puis le précédent est restauré.");
            foreach (GameEntry game in Config.Games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)) GameList.Children.Add(Row(game));
        }

        private UIElement Row(GameEntry game)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var remove = new Button { Content = "Retirer", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0) };
            remove.Click += (s, e) => { Config.Games.Remove(game); _services.Config.Save(); RenderGames(); };
            var launch = new Button { Content = "Lancer", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 8, 0) };
            launch.Click += (s, e) =>
            {
                try { GamingService.Launch(game); LibraryStatus.Text = L.T("Lancement demandé : ") + game.Name; }
                catch (Exception ex) { LibraryStatus.Text = L.T("Lancement impossible : ") + ex.Message; }
            };
            var profile = new ComboBox { Style = (Style)FindResource("Combo"), Width = 170 };
            foreach (var option in new[] { Tuple.Create(L.T("Ne pas changer"), (int?)null), Tuple.Create(L.T("Silencieux"), (int?)2), Tuple.Create(L.T("Performance"), (int?)0), Tuple.Create(L.T("Turbo (secteur)"), (int?)1) })
            {
                var item = new ComboBoxItem { Content = option.Item1, Tag = option.Item2 };
                profile.Items.Add(item);
                if (option.Item2 == game.Profile) profile.SelectedItem = item;
            }
            profile.SelectionChanged += (s, e) => { game.Profile = (int?)((ComboBoxItem)profile.SelectedItem).Tag; _services.Config.Save(); };
            foreach (Control control in new Control[] { remove, launch, profile }) { DockPanel.SetDock(control, Dock.Right); row.Children.Add(control); }
            var source = new TextBlock { Text = game.Source, Width = 62, Style = (Style)FindResource("PanelText"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(source);
            row.Children.Add(new TextBlock { Text = game.Name, Style = (Style)FindResource("PanelLabel"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = game.ExePath ?? game.InstallDir });
            return row;
        }

        private async void Scan_Click(object sender, RoutedEventArgs e)
        {
            LibraryStatus.Text = L.T("Lecture des bibliothèques Steam et Epic…");
            var found = await Task.Run(() => GameLibrary.Scan());
            int added = GameLibrary.Merge(Config.Games, found);
            _services.Config.Save();
            RenderGames();
            LibraryStatus.Text = found.Count == 0 ? L.T("Aucun jeu Steam ou Epic trouvé.") : added + L.T(" ajouté(s), ") + (found.Count - added) + L.T(" déjà connu(s).");
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = L.T("Choisir l'exécutable du jeu"), Filter = "Programmes (*.exe)|*.exe" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            GameLibrary.Merge(Config.Games, new[] { GameLibrary.FromExecutable(dialog.FileName) });
            _services.Config.Save();
            RenderGames();
        }

        private sealed class SessionRow
        {
            public GameSession Session { get; set; }
            public string Date { get { return Formatting.DateTimeFr(Session.Start); } }
            public string Game { get { return Session.Game; } }
            public string Duration { get { return Formatting.Uptime(TimeSpan.FromMinutes(Session.Minutes)); } }
            public string Average { get { return Formatting.Number(Session.AverageFps); } }
            public string Low { get { return Formatting.Number(Session.OnePercentLowFps); } }
            public string Cpu { get { return Formatting.Temperature(Session.MaximumCpuTemperature); } }
            public string Gpu { get { return Formatting.Temperature(Session.MaximumGpuTemperature); } }
        }

        private void RenderSessions() { SessionGrid.ItemsSource = _services.Gaming.Sessions.Load().Select(s => new SessionRow { Session = s }).ToList(); }

        private void Session_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = SessionGrid.SelectedItems.Cast<SessionRow>().ToList();
            CompareText.Text = selected.Count == 2 ? SessionStore.Compare(selected[0].Session, selected[1].Session)
                : L.T("Sélectionnez deux sessions (Ctrl + clic) pour les comparer.");
        }

        private void ClearSessions_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(Window.GetWindow(this), L.T("Effacer définitivement toutes les sessions enregistrées ?"), "Sessions", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _services.Gaming.Sessions.Clear();
            RenderSessions();
        }
    }
}
