using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TufMonitor.Monitoring;

namespace TufMonitor.Views
{
    public partial class AsusControlPanel : UserControl
    {
        private readonly AsusHardware _hardware = new AsusHardware(new AsusWmi());
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        private bool _busy;
        private AsusState _state;
        private BatteryState _battery;

        public AsusControlPanel()
        {
            InitializeComponent();
            _timer.Tick += async (sender, args) => await RefreshAsync(null);
        }

        private bool CanRefresh()
        {
            var window = Window.GetWindow(this);
            return IsLoaded && IsVisible && window != null && window.IsVisible;
        }

        private async void Panel_Loaded(object sender, RoutedEventArgs e)
        {
            if (CanRefresh()) await RefreshAsync(null);
        }

        private void Panel_Unloaded(object sender, RoutedEventArgs e) { _timer.Stop(); }

        private async void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!CanRefresh()) { _timer.Stop(); return; }
            await RefreshAsync(null);
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) { await RefreshAsync(null); }

        private static string Raw(uint? raw) { return raw.HasValue ? "0x" + raw.Value.ToString("X8") : "non lu"; }
        private static string Rpm(int? rpm) { return rpm.HasValue ? rpm.Value.ToString("N0", CultureInfo.CurrentCulture) : "—"; }
        private static string ProfileName(int? value)
        {
            switch (value)
            {
                case 0: return "Performance";
                case 1: return "Turbo";
                case 2: return "Silencieux";
                default: return "Indisponible";
            }
        }

        private void SetButtons()
        {
            RefreshButton.IsEnabled = !_busy;
            ProfileButtons.IsEnabled = !_busy && _state != null && _state.Profile.HasValue;
            TurboButton.IsEnabled = _battery != null && _battery.OnAc == true;
            ChargeButtons.IsEnabled = !_busy && _state != null && _state.ChargeLimit.HasValue;
            KeyboardButtons.IsEnabled = !_busy && _state != null && _state.Keyboard.HasValue;
        }

        private void Render()
        {
            ProfileText.Text = ProfileName(_state.Profile);
            ProfileNote.Text = _state.Profile.HasValue
                ? "Mode lu via ASUS WMI. Turbo uniquement sur secteur. Le firmware reste responsable de la ventilation."
                : "Profil complet non confirmé par ASUS WMI. " + (_state.FanMode.HasValue
                    ? "Mode ventilation ancien : " + ProfileName(_state.FanMode) + " (lecture seule)."
                    : "Aucune commande de profil ne sera envoyée.");
            CpuFanText.Text = Rpm(_state.CpuRpm);
            GpuFanText.Text = Rpm(_state.GpuRpm);
            ChargeText.Text = "Limite de charge : " + (_state.ChargeLimit.HasValue ? _state.ChargeLimit + " %" : "indisponible via WMI");
            KeyboardText.Text = _state.Keyboard.HasValue ? "Niveau actuel : " + _state.Keyboard + " / 3" : "Commande non confirmée par le firmware.";
            BatteryText.Text = _battery.Percent.HasValue ? _battery.Percent + " %" : "—";
            BatteryDetails.Text = _battery.OnAc == true ? "Sur secteur" : (_battery.OnAc == false ? "Sur batterie" : "Alimentation inconnue");
            if (_battery.Charging == true) BatteryDetails.Text += " · En charge";
            if (_battery.RemainingSeconds.HasValue)
                BatteryDetails.Text += " · Autonomie estimée Windows : " + TimeSpan.FromSeconds(_battery.RemainingSeconds.Value).ToString(@"h\h\ mm\m");
            BatteryHealthText.Text = _battery.HealthPercent.HasValue
                ? string.Format("Santé estimée : {0:F1} % · {1:F1} / {2:F1} Wh", _battery.HealthPercent.Value, _battery.FullMwh.Value / 1000.0, _battery.DesignMwh.Value / 1000.0)
                : "Santé : indisponible (capacités non exposées ou batterie non identifiée)";
            RawText.Text = "Profil : " + Raw(_state.ProfileRaw) + "  |  Ventilation : " + Raw(_state.FanModeRaw) +
                "\nCPU : " + Raw(_state.CpuFanRaw) + "  |  GPU : " + Raw(_state.GpuFanRaw) +
                "\nCharge : " + Raw(_state.ChargeRaw) + "  |  Clavier : " + Raw(_state.KeyboardRaw);
        }

        private async Task RefreshAsync(Func<AsusChangeResult> action)
        {
            if (_busy || !CanRefresh()) return;
            _busy = true;
            _timer.Stop();
            SetButtons();
            StatusText.Text = action == null ? "Lecture des capteurs…" : "Vérification et application…";
            try
            {
                var response = await Task.Run(() =>
                {
                    AsusChangeResult? result = action == null ? (AsusChangeResult?)null : action();
                    return Tuple.Create(_hardware.Read(), BatteryReader.Read(), result);
                });
                _state = response.Item1;
                _battery = response.Item2;
                Render();
                if (response.Item3.HasValue)
                {
                    switch (response.Item3.Value)
                    {
                        case AsusChangeResult.Confirmed: StatusText.Text = "État demandé confirmé par le firmware."; break;
                        case AsusChangeResult.Unsupported: StatusText.Text = "Fonction non confirmée ; aucune écriture effectuée."; break;
                        case AsusChangeResult.Refused: StatusText.Text = "Commande refusée par le firmware ou incompatible."; break;
                        default: StatusText.Text = "Commande envoyée, mais résultat non confirmé. Vérifiez le matériel."; break;
                    }
                }
                else StatusText.Text = "Dernière lecture : " + DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception ex) { _state = null; StatusText.Text = "Lecture indisponible : " + ex.Message; }
            finally
            {
                _busy = false;
                SetButtons();
                if (CanRefresh()) _timer.Start();
            }
        }

        private static int TagValue(object sender) { return int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture); }

        private async void Profile_Click(object sender, RoutedEventArgs e)
        {
            int value = TagValue(sender);
            await RefreshAsync(() => _hardware.SetProfile(value, value != 1 || BatteryReader.Read().OnAc == true));
        }
        private async void Charge_Click(object sender, RoutedEventArgs e)
        {
            int value = TagValue(sender);
            await RefreshAsync(() => _hardware.SetChargeLimit(value));
        }
        private async void Keyboard_Click(object sender, RoutedEventArgs e)
        {
            int value = TagValue(sender);
            await RefreshAsync(() => _hardware.SetKeyboard(value));
        }
    }
}
