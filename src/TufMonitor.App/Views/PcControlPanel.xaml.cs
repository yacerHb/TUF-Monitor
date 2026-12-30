using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    public partial class PcControlPanel : UserControl
    {
        private readonly IWindowsControlService _service = new WindowsControlService();
        private AudioState _audio;
        private bool _busy;

        public PcControlPanel()
        {
            InitializeComponent();
        }

        private async void Panel_Loaded(object sender, RoutedEventArgs e)
        {
            if (IsVisible) await RefreshAsync();
        }

        private async void Panel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsLoaded && IsVisible) await RefreshAsync();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

        private async Task RefreshAsync()
        {
            await RunAsync(null, true);
        }

        // Les accès potentiellement lents WMI/COM ne bloquent pas le dispatcher.
        private async Task RunAsync(Func<string> action, bool refresh = false)
        {
            if (_busy) return;
            _busy = true;
            ActionsRoot.IsEnabled = false;
            RefreshControlsButton.IsEnabled = false;
            ControlStatus.Text = action == null ? L.T("Lecture des réglages…") : L.T("Demande en cours…");
            try
            {
                string message = action == null ? L.T("Réglages actualisés.") : await Task.Run(action);
                if (refresh)
                {
                    AudioState audio = await Task.Run(() => _service.ReadAudio());
                    BrightnessState brightness = await Task.Run(() => _service.ReadBrightness());
                    UpdateReadings(audio, brightness);
                }
                ControlStatus.Text = message;
                ControlStatus.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
            }
            catch (Exception ex)
            {
                ControlStatus.Text = L.T("Action non confirmée : ") + ex.Message;
                ControlStatus.Foreground = (System.Windows.Media.Brush)FindResource("AccentDangerBrush");
            }
            finally
            {
                ActionsRoot.IsEnabled = true;
                RefreshControlsButton.IsEnabled = true;
                _busy = false;
            }
        }

        private void UpdateReadings(AudioState audio, BrightnessState brightness)
        {
            _audio = audio;
            VolumeSlider.IsEnabled = VolumeApply.IsEnabled = MuteButton.IsEnabled = audio.IsAvailable;
            if (audio.IsAvailable)
            {
                VolumeSlider.Value = audio.Volume.Value;
                MuteButton.Content = audio.Muted.Value ? L.T("Rétablir le son") : L.T("Couper le son");
                AudioReading.Text = L.T("Volume actuel : ") + audio.Volume.Value + " %"
                    + (audio.Muted.Value ? " · Muet" : "");
                AudioReading.ToolTip = null;
            }
            else
            {
                AudioReading.Text = L.T("Sortie audio non disponible.");
                AudioReading.ToolTip = audio.UnavailableReason;
            }

            BrightnessSlider.IsEnabled = BrightnessApply.IsEnabled = brightness.IsAvailable;
            if (brightness.IsAvailable)
            {
                BrightnessSlider.Value = Math.Max(5, brightness.Percent.Value);
                BrightnessReading.Text = L.T("Luminosité actuelle : ") + brightness.Percent.Value + " %";
                BrightnessReading.ToolTip = null;
            }
            else
            {
                BrightnessReading.Text = L.T("Réglage non disponible pour cet écran.");
                BrightnessReading.ToolTip = brightness.UnavailableReason;
            }
        }

        private async void VolumeApply_Click(object sender, RoutedEventArgs e)
        {
            if (!VolumeSlider.IsEnabled) return;
            int value = ControlPolicy.VolumePercent(VolumeSlider.Value);
            await RunAsync(() => { _service.SetVolume(value); return L.T("Volume demandé ; valeur relue ci-dessous."); }, true);
        }

        private async void Mute_Click(object sender, RoutedEventArgs e)
        {
            if (_audio == null || !_audio.IsAvailable) return;
            bool next = !_audio.Muted.Value;
            await RunAsync(() => { _service.SetMute(next); return L.T("État audio actualisé."); }, true);
        }

        private async void BrightnessApply_Click(object sender, RoutedEventArgs e)
        {
            if (!BrightnessSlider.IsEnabled) return;
            int value = ControlPolicy.BrightnessPercent(BrightnessSlider.Value);
            await RunAsync(() => { _service.SetBrightness(value); return L.T("Luminosité demandée ; valeur relue ci-dessous."); }, true);
        }

        private static bool TryTag<T>(object sender, out T action) where T : struct
        {
            action = default(T);
            var button = sender as FrameworkElement;
            return button != null && Enum.TryParse(Convert.ToString(button.Tag), out action) && Enum.IsDefined(typeof(T), action);
        }

        private async void Media_Click(object sender, RoutedEventArgs e)
        {
            MediaAction action;
            if (!TryTag(sender, out action)) return;
            await RunAsync(() => { _service.SendMedia(action); return L.T("Touche multimédia transmise à Windows."); });
        }

        private async void Launch_Click(object sender, RoutedEventArgs e)
        {
            LocalApp app;
            if (!TryTag(sender, out app)) return;
            await RunAsync(() => { _service.Launch(app); return L.T("Demande de lancement envoyée."); });
        }

        private async void Power_Click(object sender, RoutedEventArgs e)
        {
            PowerAction action;
            if (_busy || !TryTag(sender, out action)) return;
            bool confirmed = !ControlPolicy.PowerRequiresConfirmation(action);
            if (!confirmed)
            {
                string label = action == PowerAction.Sleep ? L.T("mettre en veille") : action == PowerAction.Restart ? L.T("redémarrer") : L.T("arrêter");
                confirmed = MessageBox.Show(Window.GetWindow(this),
                    L.T("Voulez-vous vraiment ") + label + L.T(" ce PC ? Enregistrez d'abord les documents ouverts."),
                    L.T("Confirmer l'action d'alimentation"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) == MessageBoxResult.Yes;
                if (!confirmed)
                {
                    ControlStatus.Text = L.T("Action annulée.");
                    return;
                }
            }
            await RunAsync(() =>
            {
                bool requested = ControlPolicy.TryRequestPower(_service, action, confirmed);
                return requested ? L.T("Demande d'alimentation envoyée à Windows.") : L.T("Action annulée.");
            });
        }
    }
}
