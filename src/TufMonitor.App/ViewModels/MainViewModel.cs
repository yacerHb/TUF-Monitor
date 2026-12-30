using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TufMonitor.Models;
using TufMonitor.Monitoring;
using TufMonitor.Services;

namespace TufMonitor.ViewModels
{
    /// <summary>État de l’interface et boucle de mesure unique (un cycle à la fois).</summary>
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        public const int ChartPointCount = 120;
        public const int HistoryCapacity = 3600;
        public const int HistoryDisplayRows = 300;
        private const int DefaultMaxProcesses = ProcessListFilter.DefaultMaxCount;

        private enum Page { Dashboard, Processes, Hardware, History, Controls, Asus, Gaming, Remote, Automation, Diagnostics, Settings }

        private static readonly Brush StatusNeutralBrush = Freeze(0x94, 0xA3, 0xB8);
        private static readonly Brush StatusSuccessBrush = Freeze(0x34, 0xD3, 0x99);
        private static readonly Brush StatusErrorBrush = Freeze(0xF8, 0x71, 0x71);
        private static readonly Regex CpuShortRegex = new Regex(@"i[3579]-\d{4,5}[A-Z]*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly string[] DashboardPropertyNames =
        {
            "CpuValueText", "CpuBarValue", "CpuSubText", "CpuToolTip",
            "RamValueText", "RamBarValue", "RamSubText", "RamToolTip",
            "GpuValueText", "GpuBarValue", "GpuSubText", "GpuToolTip",
            "DiskValueText", "DiskBarValue", "DiskSubText", "DiskToolTip",
            "CpuChartValues", "CpuChartAvailable", "CpuChartUnavailableText",
            "RamChartValues", "RamChartAvailable", "RamChartUnavailableText",
            "GpuChartValues", "GpuChartAvailable", "GpuChartUnavailableText",
            "DiskChartValues", "DiskChartAvailable", "DiskChartUnavailableText",
            "GpuChartSubtitle", "LastUpdateText", "BatteryValueText", "BatteryBarValue", "BatterySubText"
        };

        private readonly SettingsStore _settingsStore = new SettingsStore();
        private readonly HistoryBuffer _history = new HistoryBuffer(HistoryCapacity);
        private readonly CpuSampler _cpu = new CpuSampler();
        private readonly MemorySampler _memorySampler = new MemorySampler();
        private readonly GpuSampler _gpuSampler = new GpuSampler();
        private readonly PdhMetricsSampler _pdh = new PdhMetricsSampler();
        private readonly ProcessSampler _processSampler = new ProcessSampler();
        private readonly HardwareInfoProvider _hardwareProvider = new HardwareInfoProvider();
        private readonly object _sampleLock = new object();

        private readonly double? _nominalMhz = CpuSampler.SampleFrequencyMhz(true);
        private int _asusTemperatureMisses;
        private CancellationTokenSource _loopCts;
        private int _loopGeneration;
        private bool _started;
        private bool _disposed;
        private volatile bool _includeProcesses;
        private int _intervalMs;
        private Page _currentPage = Page.Dashboard;

        private double? _cpuUsage;
        private double? _cpuFrequencyMhz;
        private MemoryMetrics _memory = new MemoryMetrics();
        private GpuMetrics _gpuMetrics;
        private DiskMetrics _disk = new DiskMetrics();
        private double? _cpuTemp;
        private string _cpuTempSource;
        private bool _cpuAvailable = true;
        private bool _diskActiveEverAvailable;
        private int _diskConsecutiveMisses;
        private int _tickCount;
        private double?[] _cpuSeries = new double?[0];
        private double?[] _ramSeries = new double?[0];
        private double?[] _gpuSeries = new double?[0];
        private string _gpuSeriesSource;
        private double?[] _diskSeries = new double?[0];
        private string _lastUpdateText = "En attente de la première mesure…";

        private string _processSearch = string.Empty;
        private string _processSort = "cpu";
        public void SetProcessSort(string sort) { _processSort = sort; ApplyProcessView(); }
        private string SortText { get { return _processSort == "ram" ? " · tri par mémoire" : _processSort == "gpu" ? " · tri par GPU" : " · tri par CPU"; } }
        private IReadOnlyList<ProcessRow> _processRows = new List<ProcessRow>();
        private string _processSummary = "Lecture des processus…";
        private List<ProcessSample> _lastProcessSamples = new List<ProcessSample>();

        private HardwareInfo _hardware;
        private WmiEnrichment _wmi;
        private int _sensorsRefreshTicksRemaining;
        private string _machineTitle = "Détection du matériel…";
        private string _machineSubtitle = "Initialisation des capteurs";
        private HardwareCard _cpuCard;
        private HardwareCard _gpuCard;
        private HardwareCard _memoryCard;
        private HardwareCard _storageCard;
        private HardwareCard _boardCard;
        private HardwareCard _systemCard;
        private HardwareCard _sensorsCard;
        private string _historyStatusText = "Les mesures sont conservées en mémoire pour la session uniquement. L’export CSV contient tout l’historique, pas seulement les 300 dernières lignes.";
        private Brush _historyStatusBrush = StatusNeutralBrush;

        public ObservableCollection<HistoryRow> HistoryRows { get; private set; }

        public MainViewModel()
        {
            AppSettings settings = _settingsStore.Load();
            _intervalMs = AppSettings.Normalize(settings.RefreshIntervalMs);
            HistoryRows = new ObservableCollection<HistoryRow>();
            _gpuMetrics = new GpuMetrics
            {
                IsAvailable = _gpuSampler.IsAvailable,
                Source = _gpuSampler.SourceDescription,
                Name = _gpuSampler.DeviceName,
                DriverVersion = _gpuSampler.DriverVersion,
                UnavailableReason = _gpuSampler.InitializationNote
            };
            _cpuCard = new HardwareCard("Processeur", new InfoItem[0]);
            _gpuCard = new HardwareCard("Cartes graphiques", new InfoItem[0]);
            _memoryCard = new HardwareCard("Mémoire", new InfoItem[0]);
            _storageCard = new HardwareCard("Stockage", new InfoItem[0]);
            _boardCard = new HardwareCard("Carte mère & BIOS", new InfoItem[0]);
            _systemCard = new HardwareCard("Système", new InfoItem[0]);
            _sensorsCard = new HardwareCard("Capteurs & sources", new InfoItem[0]);
        }

        private static Brush Freeze(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        // ------------------------------------------------------------------
        // Navigation
        // ------------------------------------------------------------------

        public string PageTitle
        {
            get
            {
                switch (_currentPage)
                {
                    case Page.Processes: return "Processus";
                    case Page.Hardware: return "Matériel & système";
                    case Page.History: return "Historique";
                    case Page.Controls: return "Contrôle du PC";
                    case Page.Asus: return "Contrôle ASUS";
                    case Page.Gaming: return "Gaming";
                    case Page.Remote: return "iPhone";
                    case Page.Automation: return "Automatisation";
                    case Page.Diagnostics: return "Diagnostic";
                    case Page.Settings: return "Paramètres";
                    default: return "Tableau de bord";
                }
            }
        }

        public string PageSubtitle
        {
            get
            {
                switch (_currentPage)
                {
                    case Page.Processes: return "Consommation CPU et mémoire par processus";
                    case Page.Hardware: return "Informations matérielles et sources de capteurs";
                    case Page.History: return "Historique des mesures · * GPU = charge globale de tous les adaptateurs";
                    case Page.Controls: return "Audio, écran, multimédia et alimentation";
                    case Page.Asus: return "Profils, ventilation, batterie et clavier";
                    case Page.Gaming: return "FPS, overlay, bibliothèque et sessions";
                    case Page.Remote: return "Contrôle à distance sur le réseau local";
                    case Page.Automation: return "Règles, profils d’usage, raccourcis et journal";
                    case Page.Diagnostics: return "Santé du PC, démarrage, services, réseau et pilotes";
                    case Page.Settings: return "Apparence, tableau de bord, notifications et sauvegarde";
                    default: return "Vue d’ensemble en temps réel de votre poste";
                }
            }
        }

        /// <summary>Clé de la page affichée ; les pages ajoutées depuis la V1.3 sont créées à la première visite.</summary>
        public string CurrentPage { get { return _currentPage.ToString().ToLowerInvariant(); } }

        public bool IsDashboardVisible { get { return _currentPage == Page.Dashboard; } }
        public bool IsProcessesVisible { get { return _currentPage == Page.Processes; } }
        public bool IsHardwareVisible { get { return _currentPage == Page.Hardware; } }
        public bool IsHistoryVisible { get { return _currentPage == Page.History; } }
        public bool IsControlsVisible { get { return _currentPage == Page.Controls; } }
        public bool IsAsusVisible { get { return _currentPage == Page.Asus; } }

        public void Navigate(string pageKey)
        {
            Page next;
            switch ((pageKey ?? string.Empty).ToLowerInvariant())
            {
                case "processes": next = Page.Processes; break;
                case "hardware": next = Page.Hardware; break;
                case "history": next = Page.History; break;
                case "controls": next = Page.Controls; break;
                case "asus": next = Page.Asus; break;
                case "gaming": next = Page.Gaming; break;
                case "remote": next = Page.Remote; break;
                case "automation": next = Page.Automation; break;
                case "diagnostics": next = Page.Diagnostics; break;
                case "settings": next = Page.Settings; break;
                default: next = Page.Dashboard; break;
            }
            if (next == _currentPage) return;
            _currentPage = next;
            _includeProcesses = next == Page.Processes;
            OnPropertyChanged("CurrentPage");
            OnPropertyChanged("PageTitle");
            OnPropertyChanged("PageSubtitle");
            OnPropertyChanged("IsDashboardVisible");
            OnPropertyChanged("IsProcessesVisible");
            OnPropertyChanged("IsHardwareVisible");
            OnPropertyChanged("IsHistoryVisible");
            OnPropertyChanged("IsControlsVisible");
            OnPropertyChanged("IsAsusVisible");
            if (next == Page.Processes && _started) RestartMonitoring();
        }

        // ------------------------------------------------------------------
        // Cycle de vie de la surveillance
        // ------------------------------------------------------------------

        public void Start()
        {
            if (_started || _disposed) return;
            _started = true;
            BeginHardwareLoad();
            RestartMonitoring();
        }

        public int RefreshIntervalMs { get { return _intervalMs; } }

        public void SetRefreshInterval(int milliseconds)
        {
            int normalized = AppSettings.Normalize(milliseconds);
            if (normalized == _intervalMs) return;
            _intervalMs = normalized;
            try
            {
                _settingsStore.Save(new AppSettings { RefreshIntervalMs = normalized });
            }
            catch (Exception ex)
            {
                AppLog.Error("réglage non enregistré", ex);
            }
            OnPropertyChanged("RefreshIntervalMs");
            if (_started) RestartMonitoring();
        }

        private void RestartMonitoring()
        {
            if (!_started || _disposed) return;
            CancellationTokenSource previous = _loopCts;
            _loopCts = new CancellationTokenSource();
            int generation = ++_loopGeneration;
            CancellationToken token = _loopCts.Token;
            if (previous != null)
            {
                try { previous.Cancel(); } catch { }
                previous.Dispose();
            }
            _ = Task.Run(() => MonitorLoopAsync(generation, token));
        }

        private async Task MonitorLoopAsync(int generation, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                Stopwatch watch = Stopwatch.StartNew();
                try
                {
                    SystemSnapshot snapshot;
                    IReadOnlyList<ProcessSample> processes = null;
                    lock (_sampleLock)
                    {
                        if (token.IsCancellationRequested) break;
                        snapshot = BuildSnapshot();
                        if (_includeProcesses) processes = _processSampler.Sample();
                    }
                    if (token.IsCancellationRequested || generation != _loopGeneration) break;
                    AppServices.Current.Publish(snapshot);
                    Dispatcher dispatcher = Application.Current != null ? Application.Current.Dispatcher : null;
                    if (dispatcher == null) break;
                    await dispatcher.InvokeAsync(new Action(() =>
                    {
                        if (generation == _loopGeneration && !_disposed) ApplySnapshot(snapshot, processes);
                    }));
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    AppLog.Error("cycle de mesure", ex);
                }

                int remaining = _intervalMs - (int)watch.ElapsedMilliseconds;
                if (remaining < 50) remaining = 50;
                try { await Task.Delay(remaining, token); }
                catch (OperationCanceledException) { break; }
            }
        }

        private SystemSnapshot BuildSnapshot()
        {
            var snapshot = new SystemSnapshot { Timestamp = DateTime.Now };
            snapshot.Cpu.UsagePercent = _cpu.Sample();
            snapshot.Cpu.LogicalProcessors = Environment.ProcessorCount;
            snapshot.Memory = _memorySampler.Sample();
            snapshot.Gpu = _gpuSampler.Sample();
            PdhSample pdh = _pdh.Sample();
            snapshot.Cpu.PerformanceLimitPercent = pdh.PerformanceLimitPercent;
            snapshot.Cpu.FrequencyMhz = CpuSampler.EffectiveFrequencyMhz(_nominalMhz, pdh.ProcessorPerformancePercent) ?? CpuSampler.SampleFrequencyMhz();
            snapshot.Disk.ActivePercent = pdh.DiskActivePercent;
            snapshot.Disk.ReadBytesPerSec = pdh.DiskReadBytesPerSec;
            snapshot.Disk.WriteBytesPerSec = pdh.DiskWriteBytesPerSec;
            snapshot.Disk.Volumes = VolumeReader.ReadVolumes();
            snapshot.CpuTemperatureC = pdh.Thermal != null ? pdh.Thermal.TemperatureC : null;
            snapshot.CpuTemperatureSource = pdh.Thermal != null && pdh.Thermal.TemperatureC.HasValue ? pdh.Thermal.Source + " via PDH (zone thermique ACPI)" : null;
            // Le contrôleur ASUS expose la température CPU utilisée pour la ventilation : prioritaire si elle répond.
            if (_asusTemperatureMisses < 3 && AppServices.Current.Firmware.IsNative)
            {
                int? asus = AppServices.Current.Asus.ReadCpuTemperature();
                if (asus.HasValue)
                {
                    snapshot.CpuTemperatureC = asus;
                    snapshot.CpuTemperatureSource = "Contrôleur ASUS (ATKACPI)";
                    _asusTemperatureMisses = 0;
                }
                else _asusTemperatureMisses++;
            }
            return snapshot;
        }

        private void ApplySnapshot(SystemSnapshot snapshot, IReadOnlyList<ProcessSample> processes)
        {
            _tickCount++;
            _battery = BatteryReader.ReadQuick();
            _cpuUsage = snapshot.Cpu.UsagePercent;
            _cpuFrequencyMhz = snapshot.Cpu.FrequencyMhz;
            _cpuAvailable = _cpu.LastCallSucceeded || _cpuUsage.HasValue;
            if (snapshot.Memory != null) _memory = snapshot.Memory;
            _gpuMetrics = snapshot.Gpu ?? GpuMetrics.Unavailable("Capteur GPU absent");
            _disk = snapshot.Disk ?? new DiskMetrics();
            _cpuTemp = snapshot.CpuTemperatureC;
            _cpuTempSource = snapshot.CpuTemperatureSource;
            if (_disk.ActivePercent.HasValue)
            {
                _diskActiveEverAvailable = true;
                _diskConsecutiveMisses = 0;
            }
            else
            {
                _diskConsecutiveMisses++;
            }

            _cpuSeries = Append(_cpuSeries, _cpuUsage);
            _ramSeries = Append(_ramSeries, _memory.IsAvailable ? (double?)_memory.UsagePercent : null);
            if (_gpuMetrics.UsagePercent.HasValue && _gpuSeriesSource != _gpuMetrics.UsageSource)
            {
                _gpuSeries = new double?[0];
                _gpuSeriesSource = _gpuMetrics.UsageSource;
            }
            _gpuSeries = Append(_gpuSeries, _gpuMetrics.IsAvailable ? _gpuMetrics.UsagePercent : null);
            _diskSeries = Append(_diskSeries, _disk.ActivePercent);

            _history.Add(snapshot);
            HistoryRows.Insert(0, new HistoryRow(snapshot));
            while (HistoryRows.Count > HistoryDisplayRows) HistoryRows.RemoveAt(HistoryRows.Count - 1);
            _lastUpdateText = "Dernière mesure : " + Formatting.TimeFr(snapshot.Timestamp);

            for (int i = 0; i < DashboardPropertyNames.Length; i++) OnPropertyChanged(DashboardPropertyNames[i]);
            OnPropertyChanged("HistoryCountText");
            OnPropertyChanged("HasHistory");

            if (processes != null) ApplyProcesses(processes);
            if (_hardware != null && _sensorsRefreshTicksRemaining > 0)
            {
                _sensorsRefreshTicksRemaining--;
                RefreshHardwareCards();
            }
        }

        private static double?[] Append(double?[] series, double? value)
        {
            if (series.Length < ChartPointCount)
            {
                var next = new double?[series.Length + 1];
                Array.Copy(series, next, series.Length);
                next[series.Length] = value;
                return next;
            }
            var shifted = new double?[ChartPointCount];
            Array.Copy(series, 1, shifted, 0, ChartPointCount - 1);
            shifted[ChartPointCount - 1] = value;
            return shifted;
        }

        // ------------------------------------------------------------------
        // Cartes du tableau de bord
        // ------------------------------------------------------------------

        public string CpuValueText { get { return Formatting.Percent(_cpuUsage, 0); } }
        public double CpuBarValue { get { return _cpuUsage ?? 0.0; } }

        public string CpuSubText
        {
            get
            {
                string freq = _cpuFrequencyMhz.HasValue && _cpuFrequencyMhz.Value > 0 ? Formatting.Frequency(_cpuFrequencyMhz) : null;
                string temp = _cpuTemp.HasValue ? Formatting.Temperature(_cpuTemp) : null;
                if (freq != null && temp != null) return freq + " · " + temp;
                if (freq != null) return freq + " · Temp. —";
                if (temp != null) return "Fréq. — · " + temp;
                return _tickCount < 2 ? "En cours de mesure…" : "Fréquence et température indisponibles";
            }
        }

        public string CpuToolTip
        {
            get
            {
                string temp = _cpuTemp.HasValue && !string.IsNullOrWhiteSpace(_cpuTempSource)
                    ? "Température : " + _cpuTempSource + "."
                    : "Température CPU indisponible (aucune valeur ACPI exploitable).";
                return "Charge globale du processeur (GetSystemTimes, " + Environment.ProcessorCount + " threads logiques). " + temp;
            }
        }

        public string RamValueText { get { return _memory != null && _memory.IsAvailable ? Formatting.Percent(_memory.UsagePercent, 0) : Formatting.Missing; } }
        public double RamBarValue { get { return _memory != null && _memory.IsAvailable ? _memory.UsagePercent : 0.0; } }
        public string RamSubText
        {
            get
            {
                if (_memory == null || !_memory.IsAvailable) return "Mémoire indisponible";
                return Formatting.MemoryCompact(_memory.UsedBytes) + " / " + Formatting.Bytes(_memory.TotalBytes, 1);
            }
        }
        public string RamToolTip { get { return "Mémoire physique utilisée / totale (GlobalMemoryStatusEx)."; } }

        public string GpuValueText { get { return _gpuMetrics.IsAvailable ? Formatting.Percent(_gpuMetrics.UsagePercent, 0) : Formatting.Missing; } }
        public double GpuBarValue { get { return _gpuMetrics.IsAvailable ? (_gpuMetrics.UsagePercent ?? 0.0) : 0.0; } }
        public string GpuSubText
        {
            get
            {
                if (!_gpuMetrics.IsAvailable) return "Capteur indisponible";
                var parts = new List<string>();
                if (_gpuMetrics.UsageSource == GpuSampler.GlobalUsageSource) parts.Add("Charge GPU globale");
                if (_gpuMetrics.MemoryUsedBytes.HasValue && _gpuMetrics.MemoryTotalBytes.HasValue)
                {
                    parts.Add(Formatting.Bytes(_gpuMetrics.MemoryUsedBytes, 1) + " / " + Formatting.Bytes(_gpuMetrics.MemoryTotalBytes, 1));
                }
                if (_gpuMetrics.TemperatureC.HasValue) parts.Add(Formatting.Temperature(_gpuMetrics.TemperatureC));
                if (parts.Count == 0) return _gpuMetrics.UsagePercent.HasValue ? "Source : " + _gpuMetrics.Source : "Mesure en cours…";
                return string.Join(" · ", parts);
            }
        }
        public string GpuToolTip
        {
            get
            {
                if (!_gpuMetrics.IsAvailable) return "Capteur GPU indisponible : " + (_gpuMetrics.UnavailableReason ?? "raison inconnue") + ".";
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(_gpuMetrics.Name)) parts.Add(_gpuMetrics.Name);
                if (!string.IsNullOrWhiteSpace(_gpuMetrics.Source)) parts.Add("capteurs " + _gpuMetrics.Source);
                if (!string.IsNullOrWhiteSpace(_gpuMetrics.UsageSource)) parts.Add("charge " + _gpuMetrics.UsageSource);
                if (_gpuMetrics.PowerWatts.HasValue) parts.Add("puissance " + Formatting.Number(_gpuMetrics.PowerWatts, 1) + " W");
                if (!string.IsNullOrWhiteSpace(_gpuMetrics.DriverVersion)) parts.Add("pilote " + _gpuMetrics.DriverVersion);
                return string.Join(" · ", parts);
            }
        }

        private BatteryState _battery = new BatteryState();
        public string BatteryValueText { get { return Formatting.Percent(_battery.Percent); } }
        public double BatteryBarValue { get { return _battery.Percent ?? 0; } }
        public string BatterySubText
        {
            get
            {
                if (!_battery.Percent.HasValue) return "Aucune batterie détectée";
                return _battery.Charging == true ? "En charge" : _battery.OnAc == true ? "Sur secteur"
                    : _battery.RemainingSeconds.HasValue ? "Autonomie " + Formatting.Uptime(TimeSpan.FromSeconds(_battery.RemainingSeconds.Value)) : "Sur batterie";
            }
        }

        public string DiskValueText { get { return Formatting.Percent(_disk.ActivePercent, 0); } }
        public double DiskBarValue { get { return _disk.ActivePercent ?? 0.0; } }
        public string DiskSubText
        {
            get
            {
                VolumeMetrics volume = FindPrimaryVolume(_disk.Volumes);
                if (volume == null) return _tickCount == 0 ? "Lecture des volumes…" : "Aucun volume fixe détecté";
                return volume.Name + " : " + Formatting.Bytes(volume.UsedBytes, 0) + " / " + Formatting.Bytes(volume.TotalBytes, 0) + " · " + Formatting.Percent(volume.UsedPercent, 0);
            }
        }
        public string DiskToolTip { get { return "Activité et débits agrégés des disques physiques (PDH). Capacités des volumes lues via DriveInfo."; } }

        private static VolumeMetrics FindPrimaryVolume(List<VolumeMetrics> volumes)
        {
            if (volumes == null || volumes.Count == 0) return null;
            string systemRoot;
            try { systemRoot = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\'); } catch { systemRoot = "C:"; }
            for (int i = 0; i < volumes.Count; i++)
            {
                if (string.Equals(volumes[i].Name, systemRoot, StringComparison.OrdinalIgnoreCase)) return volumes[i];
            }
            return volumes[0];
        }

        // ------------------------------------------------------------------
        // Graphiques
        // ------------------------------------------------------------------

        public IReadOnlyList<double?> CpuChartValues { get { return _cpuSeries; } }
        public bool CpuChartAvailable { get { return _cpuAvailable; } }
        public string CpuChartUnavailableText { get { return "Compteur CPU indisponible"; } }

        public IReadOnlyList<double?> RamChartValues { get { return _ramSeries; } }
        public bool RamChartAvailable { get { return _memory != null && _memory.IsAvailable; } }
        public string RamChartUnavailableText { get { return "Compteur mémoire indisponible"; } }

        public IReadOnlyList<double?> GpuChartValues { get { return _gpuSeries; } }
        public bool GpuChartAvailable { get { return _gpuMetrics.IsAvailable; } }
        public string GpuChartUnavailableText
        {
            get { return string.IsNullOrWhiteSpace(_gpuMetrics.UnavailableReason) ? "Capteur GPU indisponible" : _gpuMetrics.UnavailableReason; }
        }

        public IReadOnlyList<double?> DiskChartValues { get { return _diskSeries; } }
        public bool DiskChartAvailable
        {
            get { return _diskActiveEverAvailable || (_pdh.DiskCountersConfigured && _diskConsecutiveMisses < 3); }
        }
        public string DiskChartUnavailableText { get { return "Compteurs de performance disque indisponibles"; } }

        public string GpuChartSubtitle
        {
            get
            {
                string source = _gpuSeriesSource ?? "en attente de mesure";
                return "Utilisation GPU · " + source + " · 120 derniers échantillons";
            }
        }

        public string LastUpdateText { get { return _lastUpdateText; } }

        // ------------------------------------------------------------------
        // Processus (échantillonnés uniquement lorsque la page est visible)
        // ------------------------------------------------------------------

        public IReadOnlyList<ProcessRow> ProcessRows
        {
            get { return _processRows; }
            private set { _processRows = value ?? new List<ProcessRow>(); OnPropertyChanged(); }
        }

        public string ProcessSearch
        {
            get { return _processSearch; }
            set
            {
                string next = value ?? string.Empty;
                if (string.Equals(_processSearch, next, StringComparison.Ordinal)) return;
                _processSearch = next;
                OnPropertyChanged();
                ApplyProcessView();
            }
        }

        public string ProcessSummary
        {
            get { return _processSummary; }
            private set { _processSummary = value; OnPropertyChanged(); }
        }

        private void ApplyProcesses(IReadOnlyList<ProcessSample> samples)
        {
            _lastProcessSamples = samples != null ? new List<ProcessSample>(samples) : new List<ProcessSample>();
            ApplyProcessView();
        }

        private void ApplyProcessView()
        {
            List<ProcessSample> filtered = ProcessListFilter.Apply(_lastProcessSamples, _processSearch, DefaultMaxProcesses, _processSort);
            var rows = new List<ProcessRow>(filtered.Count);
            for (int i = 0; i < filtered.Count; i++) rows.Add(new ProcessRow(filtered[i]));
            ProcessRows = rows;

            int total = _lastProcessSamples.Count;
            int shown = rows.Count;
            string query = (_processSearch ?? string.Empty).Trim();
            if (total == 0)
            {
                ProcessSummary = "Lecture des processus…";
            }
            else if (query.Length == 0)
            {
                ProcessSummary = shown.ToString(System.Globalization.CultureInfo.InvariantCulture) + (shown > 1 ? " processus affichés" : " processus affiché") +
                    (total > shown ? " (top " + shown + " sur " + total + ")" : " sur " + total) + SortText;
            }
            else
            {
                ProcessSummary = shown + (shown > 1 ? " résultats" : " résultat") + " pour « " + query + " » sur " + total + " processus" + SortText;
            }
        }

        // ------------------------------------------------------------------
        // Historique et export
        // ------------------------------------------------------------------

        public string HistoryCountText
        {
            get
            {
                int count = _history.Count;
                return count + (count > 1 ? " mesures en mémoire" : " mesure en mémoire") + " · capacité " + HistoryCapacity + " · export CSV de toute la session";
            }
        }

        public bool HasHistory { get { return _history.Count > 0; } }
        public string HistoryStatusText { get { return _historyStatusText; } }
        public Brush HistoryStatusBrush { get { return _historyStatusBrush; } }

        public bool ExportHistory(string filePath)
        {
            try
            {
                SystemSnapshot[] snapshots = _history.ToArray();
                if (snapshots.Length == 0)
                {
                    SetHistoryStatus("Aucune mesure à exporter.", StatusErrorBrush);
                    return false;
                }
                CsvExporter.WriteFile(filePath, snapshots);
                SetHistoryStatus("Historique exporté : " + snapshots.Length + (snapshots.Length > 1 ? " mesures" : " mesure") + " → " + filePath, StatusSuccessBrush);
                return true;
            }
            catch (Exception ex)
            {
                SetHistoryStatus("Échec de l’export : " + ex.Message, StatusErrorBrush);
                return false;
            }
        }

        private void SetHistoryStatus(string text, Brush brush)
        {
            _historyStatusText = text;
            _historyStatusBrush = brush;
            OnPropertyChanged("HistoryStatusText");
            OnPropertyChanged("HistoryStatusBrush");
        }

        // ------------------------------------------------------------------
        // Matériel & système
        // ------------------------------------------------------------------

        public bool IsHardwareLoading { get { return _hardware == null; } }
        public bool IsHardwareLoaded { get { return _hardware != null; } }
        public string MachineTitle { get { return _machineTitle; } }
        public string MachineSubtitle { get { return _machineSubtitle; } }

        public HardwareCard CpuCard { get { return _cpuCard; } private set { if (SetProperty(ref _cpuCard, value)) { } } }
        public HardwareCard GpuCard { get { return _gpuCard; } private set { if (SetProperty(ref _gpuCard, value)) { } } }
        public HardwareCard MemoryCard { get { return _memoryCard; } private set { if (SetProperty(ref _memoryCard, value)) { } } }
        public HardwareCard StorageCard { get { return _storageCard; } private set { if (SetProperty(ref _storageCard, value)) { } } }
        public HardwareCard BoardCard { get { return _boardCard; } private set { if (SetProperty(ref _boardCard, value)) { } } }
        public HardwareCard SystemCard { get { return _systemCard; } private set { if (SetProperty(ref _systemCard, value)) { } } }
        public HardwareCard SensorsCard { get { return _sensorsCard; } private set { if (SetProperty(ref _sensorsCard, value)) { } } }

        private async void BeginHardwareLoad()
        {
            try
            {
                HardwareInfo info = await Task.Run(() => _hardwareProvider.LoadBase());
                if (_disposed) return;
                ApplyHardware(info);
                WmiEnrichment wmi = await Task.Run(() => _hardwareProvider.LoadWmiEnrichment());
                if (_disposed) return;
                _wmi = wmi;
                RefreshHardwareCards();
            }
            catch (Exception ex)
            {
                AppLog.Error("chargement matériel", ex);
                if (_disposed) return;
                if (_hardware == null)
                {
                    var fallback = new HardwareInfo();
                    fallback.CpuName = "Informations matérielles indisponibles";
                    fallback.LogicalProcessors = Environment.ProcessorCount;
                    fallback.OsProductName = "Windows";
                    fallback.OsArchitecture = Environment.Is64BitOperatingSystem ? "64 bits (x64)" : "32 bits";
                    fallback.MachineName = Environment.MachineName;
                    fallback.InstalledMemoryBytes = MemorySampler.GetTotalPhysicalMemory();
                    fallback.TotalMemoryBytes = fallback.InstalledMemoryBytes;
                    fallback.Volumes = VolumeReader.ReadVolumes();
                    _wmi = new WmiEnrichment();
                    ApplyHardware(fallback);
                }
            }
        }

        private void ApplyHardware(HardwareInfo info)
        {
            _hardware = info;
            _sensorsRefreshTicksRemaining = 3;
            UpdateMachineBadge(info);
            RefreshHardwareCards();
            OnPropertyChanged("IsHardwareLoading");
            OnPropertyChanged("IsHardwareLoaded");
        }

        private void UpdateMachineBadge(HardwareInfo info)
        {
            string product = CleanProductName(info.ProductName);
            string title;
            if (string.IsNullOrWhiteSpace(product)) title = "PC Windows";
            else if (product.IndexOf("ASUS", StringComparison.OrdinalIgnoreCase) >= 0) title = product;
            else title = Combine(info.Manufacturer, product, "PC Windows");
            _machineTitle = title;

            var parts = new List<string>();
            Match match = CpuShortRegex.Match(info.CpuName ?? string.Empty);
            if (match.Success) parts.Add(match.Value.ToUpperInvariant());
            GpuDeviceInfo gpu = null;
            for (int i = 0; i < info.Gpus.Count; i++)
            {
                if (info.Gpus[i].IsNvidia) { gpu = info.Gpus[i]; break; }
            }
            if (gpu == null && info.Gpus.Count > 0) gpu = info.Gpus[0];
            if (gpu != null)
            {
                string shortGpu = ShortenGpuName(gpu.Name);
                if (!string.IsNullOrWhiteSpace(shortGpu)) parts.Add(shortGpu);
            }
            _machineSubtitle = parts.Count > 0 ? string.Join(" · ", parts) : "Surveillance matérielle locale";
            OnPropertyChanged("MachineTitle");
            OnPropertyChanged("MachineSubtitle");
        }

        private static string CleanProductName(string product)
        {
            if (string.IsNullOrWhiteSpace(product)) return null;
            string result = product.Trim();
            int underscore = result.LastIndexOf('_');
            if (underscore > 0) result = result.Substring(0, underscore);
            return result.Trim();
        }

        private static string ShortenGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string result = Regex.Replace(name.Trim(), @"^(NVIDIA|AMD|Intel\(R\))\s+", string.Empty, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"^GeForce\s+", string.Empty, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\s+Graphics$", string.Empty, RegexOptions.IgnoreCase);
            result = result.Replace("(R)", string.Empty).Replace("(TM)", string.Empty).Trim();
            return result;
        }

        private static string Combine(params string[] parts)
        {
            var values = new List<string>();
            foreach (string part in parts) if (!string.IsNullOrWhiteSpace(part)) values.Add(part.Trim());
            return values.Count == 0 ? "Non disponible" : string.Join(" ", values);
        }

        private void RefreshHardwareCards()
        {
            HardwareInfo hw = _hardware;
            if (hw == null) return;
            CpuCard = new HardwareCard("Processeur", BuildCpuItems(hw));
            GpuCard = new HardwareCard("Cartes graphiques", BuildGpuItems(hw));
            MemoryCard = new HardwareCard("Mémoire", BuildMemoryItems(hw));
            StorageCard = new HardwareCard("Stockage", BuildStorageItems(hw));
            BoardCard = new HardwareCard("Carte mère & BIOS", BuildBoardItems(hw));
            SystemCard = new HardwareCard("Système", BuildSystemItems(hw));
            SensorsCard = new HardwareCard("Capteurs & sources", BuildSensorItems(hw));
        }

        private static List<InfoItem> BuildCpuItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            items.Add(new InfoItem("Modèle", hw.CpuName));
            items.Add(new InfoItem("Cœurs / threads", hw.PhysicalCores > 0
                ? hw.PhysicalCores + " cœurs / " + hw.LogicalProcessors + " threads"
                : hw.LogicalProcessors + " threads logiques"));
            items.Add(new InfoItem("Fréquence de base", Formatting.Frequency(hw.CpuBaseMhz)));
            items.Add(new InfoItem("Constructeur", hw.CpuVendor));
            items.Add(new InfoItem("Identifiant", hw.CpuIdentifier));
            return items;
        }

        private List<InfoItem> BuildGpuItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            if (hw.Gpus == null || hw.Gpus.Count == 0)
            {
                items.Add(new InfoItem("Cartes graphiques", "Aucune carte détectée dans le registre"));
            }
            else
            {
                foreach (GpuDeviceInfo gpu in hw.Gpus)
                {
                    var parts = new List<string>();
                    if (gpu.MemoryBytes.HasValue) parts.Add(Formatting.Bytes(gpu.MemoryBytes.Value, 0));
                    if (!string.IsNullOrWhiteSpace(gpu.DriverVersion)) parts.Add("pilote " + gpu.DriverVersion);
                    items.Add(new InfoItem(gpu.Name, parts.Count > 0 ? string.Join(" · ", parts) : "Détails non disponibles"));
                }
            }
            items.Add(new InfoItem("Surveillance active", _gpuSampler.IsAvailable
                ? _gpuSampler.DeviceName + " via " + _gpuSampler.SourceDescription
                : "Indisponible — " + _gpuSampler.InitializationNote));
            return items;
        }

        private List<InfoItem> BuildMemoryItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            items.Add(new InfoItem("Mémoire installée", Formatting.Bytes(hw.InstalledMemoryBytes, 1)));
            items.Add(new InfoItem("Mémoire utilisable", Formatting.Bytes(hw.TotalMemoryBytes, 1)));
            if (_wmi == null)
            {
                items.Add(new InfoItem("Barrettes", "Lecture des détails…"));
            }
            else if (_wmi.RamDetailsAvailable && _wmi.RamModules.Count > 0)
            {
                foreach (RamModuleInfo module in _wmi.RamModules)
                {
                    var parts = new List<string>();
                    parts.Add(Formatting.Bytes(module.CapacityBytes, 0));
                    if (module.SpeedMhz > 0) parts.Add(module.SpeedMhz + " MHz");
                    if (!string.IsNullOrWhiteSpace(module.Manufacturer)) parts.Add(module.Manufacturer);
                    if (!string.IsNullOrWhiteSpace(module.PartNumber)) parts.Add(module.PartNumber);
                    items.Add(new InfoItem(module.Locator, string.Join(" · ", parts)));
                }
            }
            else
            {
                items.Add(new InfoItem("Barrettes", "Détail non accessible (WMI refusé ou indisponible)"));
            }
            return items;
        }

        private List<InfoItem> BuildStorageItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            if (hw.Volumes == null || hw.Volumes.Count == 0)
            {
                items.Add(new InfoItem("Volumes", "Aucun volume fixe détecté"));
            }
            else
            {
                foreach (VolumeMetrics volume in hw.Volumes)
                {
                    string label = volume.Name;
                    if (!string.IsNullOrWhiteSpace(volume.Label)) label += " · " + volume.Label;
                    string value = Formatting.Bytes(volume.UsedBytes, 1) + " utilisés / " + Formatting.Bytes(volume.TotalBytes, 1) + " (" + Formatting.Percent(volume.UsedPercent, 0) + ")";
                    items.Add(new InfoItem(label, value));
                }
            }
            if (_wmi == null)
            {
                items.Add(new InfoItem("Disques physiques", "Lecture des détails…"));
            }
            else if (_wmi.DiskDetailsAvailable && _wmi.PhysicalDisks.Count > 0)
            {
                for (int i = 0; i < _wmi.PhysicalDisks.Count; i++)
                {
                    PhysicalDiskInfo disk = _wmi.PhysicalDisks[i];
                    var parts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(disk.Model)) parts.Add(disk.Model);
                    if (disk.SizeBytes > 0) parts.Add(Formatting.Bytes(disk.SizeBytes, 0));
                    if (!string.IsNullOrWhiteSpace(disk.InterfaceType)) parts.Add(disk.InterfaceType);
                    items.Add(new InfoItem("Disque " + (i + 1), parts.Count > 0 ? string.Join(" · ", parts) : "Détails non disponibles"));
                }
            }
            else
            {
                items.Add(new InfoItem("Disques physiques", "Modèle non accessible (WMI refusé ou indisponible)"));
            }
            return items;
        }

        private static List<InfoItem> BuildBoardItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            string product = CleanProductName(hw.ProductName);
            items.Add(new InfoItem("Ordinateur", Combine(hw.Manufacturer, product)));
            items.Add(new InfoItem("Carte mère", Combine(hw.BaseBoardManufacturer, hw.BaseBoardProduct)));
            items.Add(new InfoItem("BIOS", Combine(hw.BiosVendor, hw.BiosVersion)));
            items.Add(new InfoItem("Date du BIOS", hw.BiosReleaseDate));
            return items;
        }

        private static List<InfoItem> BuildSystemItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            items.Add(new InfoItem("Système", Combine(hw.OsProductName, hw.OsDisplayVersion)));
            items.Add(new InfoItem("Build", hw.OsBuild));
            items.Add(new InfoItem("Architecture", hw.OsArchitecture));
            items.Add(new InfoItem("Machine", hw.MachineName));
            string boot = hw.BootTime == DateTime.MinValue
                ? "Non disponible"
                : Formatting.DateTimeFr(hw.BootTime) + " · il y a " + Formatting.Uptime(DateTime.Now - hw.BootTime);
            items.Add(new InfoItem("Démarrage", boot));
            return items;
        }

        private List<InfoItem> BuildSensorItems(HardwareInfo hw)
        {
            var items = new List<InfoItem>();
            items.Add(new InfoItem("Processeur", "GetSystemTimes · fréquence effective via PDH Processor Information"));
            string cpuTemp;
            if (_cpuTemp.HasValue && !string.IsNullOrWhiteSpace(_cpuTempSource)) cpuTemp = _cpuTempSource;
            else if (_pdh.ThermalCounterConfigured) cpuTemp = _tickCount < 3 ? "Lecture en cours (PDH / ACPI)" : "Indisponible — aucune valeur ACPI exploitable";
            else cpuTemp = "Indisponible — compteur ACPI non exposé";
            items.Add(new InfoItem("Température CPU", cpuTemp));
            string gpuSensor;
            if (!_gpuSampler.IsAvailable) gpuSensor = "Indisponible — " + _gpuSampler.InitializationNote;
            else if (_gpuSampler.SourceDescription == "NVML") gpuSensor = _gpuSampler.DeviceName + " via NVML (VRAM, température, puissance, charge si exposée) ; repli charge GPU globale via PDH";
            else gpuSensor = _gpuSampler.DeviceName + " via PDH GPU Engine (charge uniquement, pas de température)";
            items.Add(new InfoItem("GPU", gpuSensor));
            items.Add(new InfoItem("Stockage", _pdh.DiskCountersConfigured ? "PDH PhysicalDisk (_Total) + DriveInfo" : "PDH indisponible — capacités via DriveInfo uniquement"));
            items.Add(new InfoItem("Processus", "API Win32 (EnumProcesses, GetProcessTimes, GetProcessMemoryInfo)"));
            string wmiText = _wmi == null ? "en cours de lecture…" : ((_wmi.RamDetailsAvailable || _wmi.DiskDetailsAvailable) ? "détails disponibles" : "non accessible dans ce contexte");
            items.Add(new InfoItem("Matériel", "Registre Windows + API natives · WMI " + wmiText));
            items.Add(new InfoItem("Règle", "Aucune valeur estimée : un capteur absent affiche — ou Indisponible et reste vide en CSV."));
            return items;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _started = false;
            _loopGeneration++;
            CancellationTokenSource cts = _loopCts;
            _loopCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                cts.Dispose();
            }
            _gpuSampler.Dispose();
            _pdh.Dispose();
        }
    }
}
