using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TufMonitor.Automation;
using TufMonitor.Services;
using ActionTypes = TufMonitor.Automation.Actions;
using TriggerTypes = TufMonitor.Automation.Triggers;

namespace TufMonitor.Views
{
    public partial class AutomationPanel : UserControl
    {
        private readonly AppServices _services = AppServices.Current;
        private Rule _rule;
        private Scene _scene;
        private bool _newRule;

        private static readonly Dictionary<string, string[]> TriggerInfo = new Dictionary<string, string[]>
        {
            // déclencheur → libellé, intitulé du paramètre, valeur proposée
            { TriggerTypes.GameStarted, new[] { L.T("Un jeu démarre"), null, null } },
            { TriggerTypes.GameStopped, new[] { L.T("Un jeu se ferme"), null, null } },
            { TriggerTypes.AppStarted, new[] { L.T("Une application démarre"), L.T("Exécutable"), "code.exe" } },
            { TriggerTypes.AppStopped, new[] { L.T("Une application se ferme"), L.T("Exécutable"), "code.exe" } },
            { TriggerTypes.AcConnected, new[] { L.T("Le chargeur est branché"), null, null } },
            { TriggerTypes.AcDisconnected, new[] { L.T("Le chargeur est débranché"), null, null } },
            { TriggerTypes.BatteryBelow, new[] { L.T("La batterie passe sous un seuil"), L.T("Seuil (%)"), "20" } },
            { TriggerTypes.CpuAbove, new[] { L.T("Le processeur dépasse une température"), L.T("Seuil (°C)"), "90" } },
            { TriggerTypes.GpuAbove, new[] { L.T("La carte graphique dépasse une température"), L.T("Seuil (°C)"), "85" } },
            { TriggerTypes.Idle, new[] { L.T("Le PC est inactif"), L.T("Minutes"), "10" } },
            { TriggerTypes.IdleEnded, new[] { L.T("L'activité reprend"), L.T("Après (min)"), "10" } },
            { TriggerTypes.Time, new[] { L.T("À une heure précise"), L.T("Heure"), "23:00" } }
        };

        public AutomationPanel()
        {
            InitializeComponent();
            foreach (string t in TriggerTypes.All) TriggerBox.Items.Add(new ComboBoxItem { Content = TriggerInfo[t][0], Tag = t });
            Fill(HotkeyActionBox, Choices(true), null);
        }

        private AutomationConfig Config { get { return _services.Config.Value.Automation; } }
        private string SceneName(string id) { Scene s = Config.Scenes.FirstOrDefault(x => x.Id == id); return s == null ? null : L.T(s.Name); }
        private string Label(RuleAction a) { return ActionRunner.Label(a, SceneName); }

        private void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            _services.Automation.Updated -= OnUpdated;
            if (!IsVisible) return;
            _services.Automation.Updated += OnUpdated;
            Render();
        }

        private void OnUpdated() { Dispatcher.BeginInvoke(new Action(() => { JournalGrid.ItemsSource = _services.Automation.Journal.Read().Take(100).ToList(); PauseSwitch.IsChecked = Config.Paused; })); }
        private void Save() { _services.Config.Save(); Render(); }
        private Style Look(string key) { return (Style)FindResource(key); }

        private void Render()
        {
            PauseSwitch.IsChecked = Config.Paused;
            SceneGrid.Children.Clear();
            foreach (Scene scene in Config.Scenes)
            {
                Scene s = scene;
                var card = new StackPanel { Margin = new Thickness(5, 0, 5, 0) };
                var run = new Button { Content = L.T(s.Name), Style = Look("GhostButton"), Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(10, 12, 10, 12), FontSize = 13.5, FontWeight = FontWeights.SemiBold, ToolTip = string.Join(Environment.NewLine, s.Actions.Select(Label)) };
                run.Click += async (o, e) => { StatusText.Text = L.T("Application du profil ") + s.Name + "…"; StatusText.Text = await _services.Automation.RunScene(s.Id); };
                var edit = new Button { Content = L.T("Modifier"), Style = Look("GhostButton"), Margin = new Thickness(0), Padding = new Thickness(8, 4, 8, 4), FontSize = 11 };
                edit.Click += (o, e) => OpenScene(s);
                card.Children.Add(run); card.Children.Add(edit);
                SceneGrid.Children.Add(card);
            }

            RuleList.Children.Clear();
            if (Config.Rules.Count == 0) RuleList.Children.Add(new TextBlock { Text = L.T("Aucune règle."), Style = Look("PanelText") });
            foreach (Rule rule in Config.Rules)
            {
                Rule r = rule;
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
                var delete = new Button { Content = L.T("Supprimer"), Style = Look("GhostButton"), Margin = new Thickness(0) };
                delete.Click += (o, e) => { Config.Rules.Remove(r); Save(); };
                var edit = new Button { Content = L.T("Modifier"), Style = Look("GhostButton"), Margin = new Thickness(8, 0, 8, 0) };
                edit.Click += (o, e) => OpenRule(r, false);
                DockPanel.SetDock(delete, Dock.Right); DockPanel.SetDock(edit, Dock.Right);
                var enabled = new CheckBox { IsChecked = r.Enabled, Style = Look("Switch"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), ToolTip = L.T("Activer la règle") };
                System.Windows.Automation.AutomationProperties.SetName(enabled, r.Name);
                enabled.Click += (o, e) => { r.Enabled = enabled.IsChecked == true; _services.Config.Save(); };
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = L.T(r.Name), Style = Look("PanelLabel") });
                text.Children.Add(new TextBlock { Text = Describe(r), Style = Look("PanelText"), Margin = new Thickness(0, 2, 0, 0), FontSize = 11.5 });
                row.Children.Add(delete); row.Children.Add(edit); row.Children.Add(enabled); row.Children.Add(text);
                RuleList.Children.Add(row);
            }

            HotkeyList.Children.Clear();
            HotkeyManager manager = MainWindow.Hotkeys;
            HotkeyStatus.Text = manager != null && manager.Conflicts.Count > 0
                ? L.T("Déjà utilisé par une autre application ou invalide : ") + string.Join(", ", manager.Conflicts)
                : L.T("Actifs partout dans Windows. Exemple : Ctrl+Alt+Haut pour monter le volume sans la touche Fn.");
            foreach (Hotkey hotkey in Config.Hotkeys.ToArray())
            {
                Hotkey h = hotkey;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 3) };
                var delete = new Button { Content = L.T("Retirer"), Style = Look("GhostButton"), Margin = new Thickness(0) };
                delete.Click += (o, e) => { Config.Hotkeys.Remove(h); RefreshHotkeys(); };
                DockPanel.SetDock(delete, Dock.Right);
                row.Children.Add(delete);
                row.Children.Add(new TextBlock { Text = h.Keys, Width = 190, FontFamily = new System.Windows.Media.FontFamily("Consolas"), Style = Look("PanelLabel") });
                row.Children.Add(new TextBlock { Text = Label(h.Action), Style = Look("PanelLabel") });
                HotkeyList.Children.Add(row);
            }
            JournalGrid.ItemsSource = _services.Automation.Journal.Read().Take(100).ToList();
        }

        private string Describe(Rule r)
        {
            string[] info = TriggerInfo[r.Trigger];
            string when = info[0] + (info[1] == null || string.IsNullOrEmpty(r.Parameter) ? "" : " (" + r.Parameter + ")");
            if (!string.IsNullOrEmpty(r.From) && !string.IsNullOrEmpty(r.To)) when += L.T(", de ") + r.From + " à " + r.To;
            return when + "  →  " + (r.Actions.Count == 0 ? L.T("aucune action") : string.Join(", ", r.Actions.Select(Label)));
        }

        // ---- Éditeur ----
        private IEnumerable<RuleAction> Choices(bool hotkeys, bool scenes = true)
        {
            Func<string, string[], IEnumerable<RuleAction>> many = (type, values) => values.Select(v => new RuleAction(type, v));
            IEnumerable<RuleAction> list = scenes ? Config.Scenes.Select(s => new RuleAction(ActionTypes.Scene, s.Id)) : new RuleAction[0];
            list = list.Concat(many(ActionTypes.Profile, hotkeys ? new[] { "2", "0", "1" } : new[] { "2", "0", "1", ActionTypes.Previous }));
            if (hotkeys)
                return list.Concat(many(ActionTypes.VolumeStep, new[] { "5", "-5" })).Concat(many(ActionTypes.BrightnessStep, new[] { "10", "-10" })).Concat(many(ActionTypes.Mute, new[] { "toggle" }))
                    .Concat(many(ActionTypes.Media, new[] { "playpause", "next", "previous" })).Concat(many(ActionTypes.Keyboard, new[] { "0", "1", "2", "3" })).Concat(new[] { new RuleAction(ActionTypes.Overlay, null), new RuleAction(ActionTypes.Pause, null), new RuleAction(ActionTypes.Lock, null) });
            return list.Concat(many(ActionTypes.PowerPlan, new[] { "saver", "balanced", "high" })).Concat(many(ActionTypes.Brightness, new[] { ActionTypes.Previous, "10", "20", "25", "40", "50", "60", "70", "80", "100" }))
                .Concat(many(ActionTypes.Volume, new[] { "0", "10", "15", "20", "30", "50", "70", "100" })).Concat(many(ActionTypes.Mute, new[] { "1", "0" })).Concat(many(ActionTypes.Keyboard, new[] { "0", "1", "2", "3" }))
                .Concat(new[] { new RuleAction(ActionTypes.Notify, L.T("Règle déclenchée.")), new RuleAction(ActionTypes.Lock, null) });
        }

        private void Fill(ComboBox box, IEnumerable<RuleAction> choices, RuleAction selected)
        {
            box.Items.Clear();
            foreach (RuleAction a in choices)
            {
                bool same = selected != null && a.Type == selected.Type && (a.Value == selected.Value || a.Type == ActionTypes.Notify);
                var item = new ComboBoxItem { Content = Label(a), Tag = same ? selected : a };
                box.Items.Add(item);
                if (same) box.SelectedItem = item;
            }
            if (selected != null && box.SelectedItem == null) { var item = new ComboBoxItem { Content = Label(selected), Tag = selected }; box.Items.Insert(0, item); box.SelectedItem = item; }
            if (box.SelectedItem == null && box.Items.Count > 0) box.SelectedIndex = 0;
        }

        private void AddActionRow(RuleAction action)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var remove = new Button { Content = L.T("Retirer"), Style = Look("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(remove, Dock.Right);
            remove.Click += (o, e) => ActionList.Children.Remove(row);
            var box = new ComboBox { Style = Look("Combo") };
            Fill(box, Choices(false, _scene == null), action);
            row.Children.Add(remove); row.Children.Add(box);
            ActionList.Children.Add(row);
        }

        private void Open(string title, string name, IEnumerable<RuleAction> actions)
        {
            EditorTitle.Text = title; NameBox.Text = name; EditorError.Text = "";
            TriggerPart.Visibility = _scene == null ? Visibility.Visible : Visibility.Collapsed;
            ActionList.Children.Clear();
            foreach (RuleAction a in actions) AddActionRow(a);
            EditorCard.Visibility = Visibility.Visible;
            Scroller.ScrollToTop();
        }

        private void OpenRule(Rule r, bool isNew)
        {
            _rule = r; _scene = null; _newRule = isNew;
            TriggerBox.SelectedIndex = Array.IndexOf(TriggerTypes.All, r.Trigger);
            ParameterBox.Text = r.Parameter ?? ""; FromBox.Text = r.From ?? ""; ToBox.Text = r.To ?? "";
            Open(isNew ? L.T("Nouvelle règle") : L.T("Modifier la règle"), r.Name, r.Actions);
        }

        private void OpenScene(Scene s) { _scene = s; _rule = null; Open(L.T("Modifier le profil d'usage"), s.Name, s.Actions); }
        private void NewRule_Click(object sender, RoutedEventArgs e) { OpenRule(new Rule { Name = L.T("Nouvelle règle"), Enabled = true, Trigger = TriggerTypes.AcDisconnected, Actions = { new RuleAction(ActionTypes.Profile, "2") } }, true); }
        private void AddAction_Click(object sender, RoutedEventArgs e) { AddActionRow(null); }
        private void CancelEditor_Click(object sender, RoutedEventArgs e) { EditorCard.Visibility = Visibility.Collapsed; }

        private void Trigger_Changed(object sender, SelectionChangedEventArgs e)
        {
            var item = TriggerBox.SelectedItem as ComboBoxItem;
            if (item == null) return;
            string[] info = TriggerInfo[(string)item.Tag];
            ParameterRow.Visibility = info[1] == null ? Visibility.Collapsed : Visibility.Visible;
            ParameterLabel.Text = info[1] ?? "";
            ParameterBox.Text = info[2] ?? "";
        }

        private void SaveEditor_Click(object sender, RoutedEventArgs e)
        {
            var actions = ActionList.Children.Cast<DockPanel>().Select(row => (RuleAction)((ComboBoxItem)row.Children.OfType<ComboBox>().First().SelectedItem).Tag).ToList();
            string name = NameBox.Text.Trim();
            if (name.Length == 0) { EditorError.Text = L.T("Donnez un nom."); return; }
            if (actions.Count == 0) { EditorError.Text = L.T("Ajoutez au moins une action."); return; }
            if (_scene != null) { _scene.Name = name; _scene.Actions = actions; }
            else
            {
                string trigger = (string)((ComboBoxItem)TriggerBox.SelectedItem).Tag, parameter = ParameterBox.Text.Trim().Replace(',', '.');
                TimeSpan time;
                double number;
                bool text = trigger == TriggerTypes.AppStarted || trigger == TriggerTypes.AppStopped;
                if (trigger == TriggerTypes.Time && !RuleEngine.TryTime(parameter, out time)) { EditorError.Text = L.T("Heure attendue au format 23:00."); return; }
                if (text && parameter.Length == 0) { EditorError.Text = L.T("Indiquez le nom de l'exécutable."); return; }
                if (TriggerInfo[trigger][1] != null && !text && trigger != TriggerTypes.Time && (!double.TryParse(parameter, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) || number <= 0)) { EditorError.Text = L.T("Un nombre positif est attendu."); return; }
                string from = FromBox.Text.Trim(), to = ToBox.Text.Trim();
                if ((from.Length > 0 || to.Length > 0) && (!RuleEngine.TryTime(from, out time) || !RuleEngine.TryTime(to, out time))) { EditorError.Text = L.T("Indiquez deux heures valides, ou laissez les champs vides."); return; }
                foreach (RuleAction a in actions.Where(a => a.Type == ActionTypes.Notify)) a.Value = name;
                _rule.Name = name; _rule.Trigger = trigger; _rule.Parameter = TriggerInfo[trigger][1] == null ? null : parameter; _rule.From = from; _rule.To = to; _rule.Actions = actions;
                if (_newRule) Config.Rules.Insert(0, _rule);
            }
            EditorCard.Visibility = Visibility.Collapsed;
            Save();
        }

        private void Pause_Click(object sender, RoutedEventArgs e) { Config.Paused = PauseSwitch.IsChecked == true; _services.Config.Save(); }
        private void ClearJournal_Click(object sender, RoutedEventArgs e) { _services.Automation.Journal.Clear(); Render(); }

        // ---- Raccourcis ----
        private void Hotkey_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) return;
            e.Handled = true;
            if (new[] { Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin }.Contains(key)) return;
            string name = key >= Key.A && key <= Key.Z || key >= Key.F1 && key <= Key.F24 ? key.ToString()
                : key >= Key.D0 && key <= Key.D9 ? ((int)(key - Key.D0)).ToString()
                : key == Key.Up ? "Haut" : key == Key.Down ? "Bas" : key == Key.Left ? "Gauche" : key == Key.Right ? "Droite" : key == Key.PageUp ? "PageHaut" : key == Key.PageDown ? "PageBas" : null;
            if (name == null) { HotkeyBox.Text = L.T("Touche non prise en charge"); return; }
            ModifierKeys m = Keyboard.Modifiers;
            HotkeyBox.Text = ((m & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((m & ModifierKeys.Alt) != 0 ? "Alt+" : "") + ((m & ModifierKeys.Shift) != 0 ? "Maj+" : "") + ((m & ModifierKeys.Windows) != 0 ? "Win+" : "") + name;
        }

        private void AddHotkey_Click(object sender, RoutedEventArgs e)
        {
            uint m, k;
            if (!HotkeyParser.TryParse(HotkeyBox.Text, out m, out k)) { HotkeyStatus.Text = L.T("Utilisez Ctrl, Alt ou Win avec une lettre, un chiffre, une flèche ou une touche F."); return; }
            Config.Hotkeys.RemoveAll(h => h.Keys == HotkeyBox.Text);
            Config.Hotkeys.Add(new Hotkey { Keys = HotkeyBox.Text, Action = (RuleAction)((ComboBoxItem)HotkeyActionBox.SelectedItem).Tag });
            RefreshHotkeys();
        }

        private void RefreshHotkeys()
        {
            _services.Config.Save();
            if (MainWindow.Hotkeys != null) MainWindow.Hotkeys.Refresh();
            Render();
        }
    }
}
