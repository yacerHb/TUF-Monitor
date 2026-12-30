using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TufMonitor.Views
{
    /// <summary>Notification discrète, sans prise de focus, en bas à droite. Trois au maximum à la fois.</summary>
    internal sealed class ToastWindow : Window
    {
        private static readonly List<ToastWindow> Open = new List<ToastWindow>();

        private ToastWindow(string title, string text, string category)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 320;
            FontFamily = new FontFamily("Segoe UI");

            var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            heading.SetResourceReference(TextBlock.ForegroundProperty, category == "alert" ? "AccentDangerBrush" : "AccentCyanBrush");
            var body = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            body.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var stack = new StackPanel();
            stack.Children.Add(heading);
            stack.Children.Add(body);
            var card = new Border { Child = stack, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(15, 12, 15, 13) };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Content = card;
            MouseLeftButtonUp += (s, e) => Close();
        }

        public static void Show(string title, string text, string category)
        {
            while (Open.Count >= 3) Open[0].Close();
            var toast = new ToastWindow(title, text, category);
            Open.Add(toast);
            toast.Closed += (s, e) => { Open.Remove(toast); Arrange(); };
            toast.Loaded += (s, e) =>
            {
                Arrange();
                toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            };
            toast.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Services.AppServices.Current.Config.Value.Notifications.Seconds) };
            timer.Tick += (s, e) => { timer.Stop(); toast.Close(); };
            timer.Start();
        }

        private static void Arrange()
        {
            Rect area = SystemParameters.WorkArea;
            double bottom = area.Bottom - 14;
            for (int i = Open.Count - 1; i >= 0; i--)
            {
                Open[i].Left = area.Right - Open[i].ActualWidth - 14;
                Open[i].Top = bottom - Open[i].ActualHeight;
                bottom -= Open[i].ActualHeight + 8;
            }
        }
    }
}
