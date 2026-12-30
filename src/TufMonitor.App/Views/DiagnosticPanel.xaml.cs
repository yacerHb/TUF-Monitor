using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using TufMonitor.Diagnostics;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    public partial class DiagnosticPanel : UserControl
    {
        private readonly AppServices _services = AppServices.Current;
        private readonly NetworkProbe _network = new NetworkProbe();
        private readonly ProcessSampler _processes = new ProcessSampler();
        private readonly DispatcherTimer _networkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        private string _tab = "Summary";
        private DiagnosticData _data;
        private List<Finding> _findings;
        private bool _busy, _pinging;

        public DiagnosticPanel()
        {
            InitializeComponent();
            _networkTimer.Tick += async (s, e) => await RefreshNetwork();
        }

        private Style Look(string key) { return (Style)FindResource(key); }

        private async void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible) { _networkTimer.Stop(); return; }
            if (_data == null) await Analyze();
            await Select(_tab);
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) { await Analyze(); await Select(_tab); }
        private async void Tab_Click(object sender, RoutedEventArgs e) { await Select((string)((RadioButton)sender).Tag); }

        public async Task Select(string tab)
        {
            _tab = tab;
            foreach (RadioButton b in Tabs.Children) b.IsChecked = (string)b.Tag == tab;
            foreach (var pair in new Dictionary<string, FrameworkElement> { { "Summary", SummaryTab }, { "Startup", StartupTab }, { "Services", ServicesTab }, { "Network", NetworkTab }, { "Drivers", DriversTab } })
                pair.Value.Visibility = pair.Key == tab ? Visibility.Visible : Visibility.Collapsed;
            _networkTimer.Stop();
            if (tab == "Network" && IsVisible) { await RefreshNetwork(); _networkTimer.Start(); }
            if (tab == "Drivers" && DriverGrid.ItemsSource == null)
            {
                DriverStatus.Text = L.T("Lecture des pilotes, quelques secondes…");
                try
                {
                    List<DriverEntry> drivers = await Task.Run(() => DriverInventory.Read());
                    DriverGrid.ItemsSource = drivers;
                    DriverStatus.Text = drivers.Count + L.T(" pilotes installés, hors pilotes génériques Microsoft.");
                }
                catch (Exception ex) { DriverStatus.Text = L.T("Inventaire indisponible : ") + ex.Message; }
            }
        }

        private async Task Analyze()
        {
            if (_busy) return;
            _busy = true;
            RefreshButton.IsEnabled = ReportButton.IsEnabled = false;
            SummaryStatus.Text = L.T("Analyse en cours…");
            try
            {
                _data = await Task.Run(() =>
                {
                    _processes.Sample();
                    System.Threading.Thread.Sleep(1000); // la charge CPU se mesure entre deux relevés
                    var d = new DiagnosticData
                    {
                        Recent = _services.Recent(), BaseMhz = CpuSampler.SampleFrequencyMhz(true), Battery = BatteryReader.Read(), Drives = StorageHealth.Read(),
                        Startup = StartupManager.Read(), Services = ServiceInspector.Read(), Interfaces = _network.Read(), Processes = _processes.Sample().ToList()
                    };
                    var log = new BatteryLog();
                    log.Record(d.Battery, DateTime.Now);
                    d.BatteryHistory = log.Load();
                    return d;
                });
                _findings = DiagnosticAnalyzer.Analyze(_data);
                Render();
                SummaryStatus.Text = L.T("Analyse du ") + Formatting.DateTimeFr(DateTime.Now) + L.T(", sur les ") + _data.Recent.Length + L.T(" dernières mesures.");
            }
            catch (Exception ex) { SummaryStatus.Text = "Analyse interrompue : " + ex.Message; AppLog.Error("Diagnostic", ex); }
            finally { _busy = false; RefreshButton.IsEnabled = true; ReportButton.IsEnabled = _data != null; }
        }

        private void Line(Panel panel, string label, string value, string brush = "TextPrimaryBrush")
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(new TextBlock { Text = label, Width = 150, Style = Look("PanelText"), Margin = new Thickness(0, 0, 10, 0) });
            var text = new TextBlock { Text = value, Style = Look("PanelText"), Margin = new Thickness(0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            row.Children.Add(text);
            panel.Children.Add(row);
        }

        private void Render()
        {
            FindingList.Children.Clear();
            foreach (Finding f in _findings)
                Line(FindingList, f.Title, f.Detail, f.Level == Severity.Critical ? "AccentDangerBrush" : f.Level == Severity.Warning ? "AccentAmberBrush" : f.Level == Severity.Good ? "AccentGreenBrush" : "TextPrimaryBrush");

            DriveList.Children.Clear();
            if (_data.Drives.Count == 0) Line(DriveList, "Disques", L.T("Aucun disque interrogeable"));
            foreach (DriveHealth d in _data.Drives)
            {
                Line(DriveList, string.IsNullOrEmpty(d.Model) ? L.T("Disque ") + d.Index : d.Model, d.Bus + " · Windows : " + (L.T(d.WindowsStatus) ?? L.T("non communiqué")), "AccentCyanBrush");
                if (!d.NvmeLogAvailable) { Line(DriveList, "SMART", L.T("Non exposé sans droits administrateur")); continue; }
                Line(DriveList, L.T("Vie estimée"), Formatting.Percent(d.RemainingLife) + L.T(" · réserve ") + Formatting.Percent(d.AvailableSpare));
                Line(DriveList, L.T("Température"), Formatting.Temperature(d.TemperatureC));
                Line(DriveList, L.T("Données écrites"), Formatting.Bytes(d.WrittenTb * 1099511627776.0, 1));
                Line(DriveList, L.T("Utilisation"), d.PowerOnHours + " h · " + d.PowerCycles + L.T(" démarrages · ") + d.UnsafeShutdowns + L.T(" arrêts brutaux"));
                Line(DriveList, L.T("Erreurs"), d.MediaErrors.ToString());
            }

            ThrottleList.Children.Clear();
            SystemSnapshot last = _data.Recent.LastOrDefault() ?? new SystemSnapshot();
            string cpu = Throttling.Cpu(_data.Recent, _data.BaseMhz);
            Line(ThrottleList, L.T("Processeur"), cpu == null ? L.T("Capteurs insuffisants pour conclure") : cpu.Length == 0 ? L.T("Aucune limitation observée") : cpu);
            Line(ThrottleList, L.T("Fréquence"), Formatting.Frequency(last.Cpu.FrequencyMhz) + " · base " + Formatting.Frequency(_data.BaseMhz));
            List<string> gpu = Throttling.Gpu(last.Gpu.ThrottleReasons);
            Line(ThrottleList, L.T("Carte graphique"), gpu == null ? L.T("Non communiqué par le pilote") : gpu.Count == 0 ? L.T("Aucune limitation actuelle") : L.T("Limitée par : ") + string.Join(", ", gpu));

            EnergyList.Children.Clear();
            BatteryState b = _data.Battery;
            Line(EnergyList, L.T("Charge"), Formatting.Percent(b.Percent) + (b.OnAc == true ? L.T(" · sur secteur") : b.OnAc == false ? L.T(" · sur batterie") : ""));
            Line(EnergyList, L.T("Santé estimée"), Formatting.Percent(b.HealthPercent, 1));
            Line(EnergyList, L.T("Capacité"), b.FullMwh.HasValue && b.DesignMwh.HasValue ? Formatting.Number(b.FullMwh / 1000.0, 1) + L.T(" Wh sur ") + Formatting.Number(b.DesignMwh / 1000.0, 1) + " d'origine" : "—");
            Line(EnergyList, L.T("Cycles"), b.CycleCount.HasValue ? b.CycleCount.ToString() : "—");
            Line(EnergyList, L.T("Consommation du PC"), b.OnAc == false && b.RateMw < 0 ? Formatting.Number(-b.RateMw / 1000.0, 1) + " W" : L.T("Mesurable uniquement sur batterie"));
            Line(EnergyList, L.T("Autonomie estimée"), b.RemainingSeconds.HasValue ? Formatting.Uptime(TimeSpan.FromSeconds(b.RemainingSeconds.Value)) : "—");
            Line(EnergyList, L.T("Puissance GPU"), last.Gpu.PowerWatts.HasValue ? Formatting.Number(last.Gpu.PowerWatts, 1) + " W" : "—");
            List<BatteryPoint> history = _data.BatteryHistory;
            Line(EnergyList, L.T("Évolution"), history.Count < 2 ? history.Count == 0 ? L.T("Aucun relevé possible") : L.T("Premier relevé enregistré ; un relevé par jour d'utilisation")
                : Formatting.Number(history.Last().FullWh - history.First().FullWh, 1) + L.T(" Wh depuis le ") + history.First().Date.ToString("dd/MM/yyyy") + " (" + history.Count + L.T(" relevés)"));

            StartupList.Children.Clear();
            if (_data.Startup.Count == 0) StartupList.Children.Add(new TextBlock { Text = L.T("Aucun programme au démarrage."), Style = Look("PanelText") });
            foreach (StartupEntry entry in _data.Startup)
            {
                StartupEntry x = entry;
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 6) };
                var toggle = new CheckBox { IsChecked = x.Enabled, IsEnabled = x.CanChange, Style = Look("Switch"), VerticalAlignment = VerticalAlignment.Center, ToolTip = x.CanChange ? null : L.T("Droits administrateur requis : utilisez le Gestionnaire des tâches.") };
                System.Windows.Automation.AutomationProperties.SetName(toggle, x.Name);
                toggle.Click += (o, e) =>
                {
                    try { StartupManager.SetEnabled(x, toggle.IsChecked == true); StartupStatus.Text = x.Name + (x.Enabled ? L.T(" réactivé.") : L.T(" désactivé au démarrage. Vous pouvez le réactiver ici.")); }
                    catch (Exception ex) { toggle.IsChecked = x.Enabled; StartupStatus.Text = ex.Message; }
                };
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = x.Name + "  ·  " + x.Location, Style = Look("PanelLabel") });
                text.Children.Add(new TextBlock { Text = x.Command, Style = Look("PanelText"), FontSize = 11, Margin = new Thickness(0, 1, 0, 0), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = x.Command });
                row.Children.Add(toggle); row.Children.Add(text);
                StartupList.Children.Add(row);
            }
            ServiceGrid.ItemsSource = _data.Services;
        }

        private async Task RefreshNetwork()
        {
            try
            {
                var r = await Task.Run(() => Tuple.Create(_network.Read(), NetworkProbe.Connections()));
                InterfaceList.Children.Clear();
                if (r.Item1.Count == 0) Line(InterfaceList, L.T("Réseau"), L.T("Aucune interface active"));
                foreach (InterfaceInfo i in r.Item1)
                {
                    Line(InterfaceList, i.Kind + " · " + i.Name, (i.Address ?? L.T("sans adresse IPv4")) + (i.Gateway == null ? "" : " · passerelle " + i.Gateway) + (i.SpeedMbps.HasValue ? " · lien " + i.SpeedMbps + " Mbit/s" : ""), "AccentCyanBrush");
                    Line(InterfaceList, L.T("Téléchargement"), Formatting.DiskRate(i.DownBytesPerSecond));
                    Line(InterfaceList, L.T("Envoi"), Formatting.DiskRate(i.UpBytesPerSecond));
                }
                ConnectionGrid.ItemsSource = r.Item2;
            }
            catch (Exception ex) { AppLog.Error("Réseau", ex); }
        }

        private async void Ping_Click(object sender, RoutedEventArgs e)
        {
            if (_pinging) return;
            _pinging = true;
            PingButton.IsEnabled = false;
            PingText.Text = L.T("Mesure en cours…");
            try
            {
                var lines = await Task.Run(() =>
                {
                    InterfaceInfo main = _network.Read().FirstOrDefault(i => i.Gateway != null);
                    var results = new List<PingResult>();
                    if (main != null) results.Add(NetworkProbe.Ping(main.Gateway));
                    results.Add(NetworkProbe.Ping("1.1.1.1"));
                    return results.Select((r, i) => (main != null && i == 0 ? "Box (" + r.Target + ")" : L.T("Internet (") + r.Target + ")") + " : " + (r.Received == 0 ? L.T("aucune réponse")
                        : Formatting.Number(r.AverageMs, 0) + L.T(" ms en moyenne, ") + Formatting.Number(r.MaximumMs, 0) + L.T(" ms au plus, variation ") + Formatting.Number(r.JitterMs, 1) + " ms, pertes " + Formatting.Percent(r.LossPercent)));
                });
                PingText.Text = string.Join(Environment.NewLine, lines);
            }
            catch (Exception ex) { PingText.Text = L.T("Test impossible : ") + ex.Message; }
            finally { _pinging = false; PingButton.IsEnabled = true; }
        }

        private async void Report_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Title = L.T("Enregistrer le rapport"), Filter = "Page web (*.html)|*.html", FileName = "diagnostic-tuf-monitor-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".html" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                HardwareInfo hw = await Task.Run(() => new HardwareInfoProvider().LoadBase());
                File.WriteAllText(dialog.FileName, DiagnosticReport.Html(_data, _findings, hw, DateTime.Now), new UTF8Encoding(true));
                SummaryStatus.Text = L.T("Rapport enregistré : ") + dialog.FileName;
            }
            catch (Exception ex) { SummaryStatus.Text = L.T("Rapport non enregistré : ") + ex.Message; }
        }
    }
}
