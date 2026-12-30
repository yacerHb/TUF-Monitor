using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TufMonitor.Controls
{
    /// <summary>Graphique linéaire sombre dessiné sur mesure (DrawingContext) : aucun moteur de graphiques externe.</summary>
    public sealed class LineChart : FrameworkElement
    {
        private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139)));
        private static readonly Brush MessageBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(34, 130, 146, 168))), 1.0));
        private static readonly Pen VerticalGridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(20, 130, 146, 168))), 1.0));

        public static readonly DependencyProperty MinimalProperty = DependencyProperty.Register(
            "Minimal", typeof(bool), typeof(LineChart), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        /// <summary>Sans grille ni graduation, pour les widgets.</summary>
        public bool Minimal { get { return (bool)GetValue(MinimalProperty); } set { SetValue(MinimalProperty, value); } }
        private static readonly Typeface LabelTypeface = new Typeface("Segoe UI");
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
            "Values", typeof(IReadOnlyList<double?>), typeof(LineChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
            "Accent", typeof(Brush), typeof(LineChart),
            new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty IsAvailableProperty = DependencyProperty.Register(
            "IsAvailable", typeof(bool), typeof(LineChart),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty UnavailableTextProperty = DependencyProperty.Register(
            "UnavailableText", typeof(string), typeof(LineChart),
            new FrameworkPropertyMetadata("Capteur indisponible", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
            "Capacity", typeof(int), typeof(LineChart),
            new FrameworkPropertyMetadata(120, FrameworkPropertyMetadataOptions.AffectsRender));

        public IReadOnlyList<double?> Values
        {
            get { return (IReadOnlyList<double?>)GetValue(ValuesProperty); }
            set { SetValue(ValuesProperty, value); }
        }

        public Brush Accent
        {
            get { return (Brush)GetValue(AccentProperty); }
            set { SetValue(AccentProperty, value); }
        }

        public bool IsAvailable
        {
            get { return (bool)GetValue(IsAvailableProperty); }
            set { SetValue(IsAvailableProperty, value); }
        }

        public string UnavailableText
        {
            get { return (string)GetValue(UnavailableTextProperty); }
            set { SetValue(UnavailableTextProperty, value); }
        }

        public int Capacity
        {
            get { return (int)GetValue(CapacityProperty); }
            set { SetValue(CapacityProperty, value); }
        }

        public LineChart()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private static Pen FreezePen(Pen pen)
        {
            pen.Freeze();
            return pen;
        }

        private static bool IsFinite(double? value)
        {
            return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width < 40.0 || height < (Minimal ? 12.0 : 40.0)) return;

            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            double left = Minimal ? 0.0 : 30.0;
            double right = width - 8.0;
            double top = Minimal ? 3.0 : 8.0;
            double bottom = height - (Minimal ? 3.0 : 8.0);
            if (right - left < 20.0 || bottom - top < 6.0) return;

            // Grille horizontale (0, 25, 50, 75, 100) et verticale discrète.
            for (int i = 0; !Minimal && i < 5; i++)
            {
                double y = top + (bottom - top) * i / 4.0;
                dc.DrawLine(GridPen, new Point(left, y), new Point(right, y));
            }
            for (int i = 1; !Minimal && i < 4; i++)
            {
                double x = left + (right - left) * i / 4.0;
                dc.DrawLine(VerticalGridPen, new Point(x, top), new Point(x, bottom));
            }
            if (!Minimal)
            {
            DrawText(dc, "100", new Point(left - 6.0, top - 2.0), 9.5, LabelBrush, dpi, TextAlignment.Right);
            DrawText(dc, "50", new Point(left - 6.0, (top + bottom) / 2.0 - 6.0), 9.5, LabelBrush, dpi, TextAlignment.Right);
            DrawText(dc, "0", new Point(left - 6.0, bottom - 10.0), 9.5, LabelBrush, dpi, TextAlignment.Right);
            }

            if (!IsAvailable)
            {
                DrawMessage(dc, string.IsNullOrWhiteSpace(UnavailableText) ? Services.L.T("Capteur indisponible") : UnavailableText, width, height, dpi);
                return;
            }

            IReadOnlyList<double?> values = Values;
            if (values == null || values.Count == 0)
            {
                DrawMessage(dc, Services.L.T("Collecte en cours…"), width, height, dpi);
                return;
            }

            int capacity = Math.Max(2, Capacity);
            int skip = Math.Max(0, values.Count - capacity);
            int count = Math.Min(values.Count, capacity);
            var points = new Point[count];
            var valid = new bool[count];
            double plotWidth = right - left;
            double plotHeight = bottom - top;
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                double? raw = values[skip + i];
                if (!IsFinite(raw)) continue;
                double v = raw.Value;
                if (v < 0.0) v = 0.0;
                if (v > 100.0) v = 100.0;
                double x = left + plotWidth * i / (capacity - 1);
                double y = bottom - plotHeight * v / 100.0;
                points[i] = new Point(x, y);
                valid[i] = true;
                any = true;
            }
            if (!any)
            {
                DrawMessage(dc, Services.L.T("Collecte en cours…"), width, height, dpi);
                return;
            }

            var lineGeometry = new StreamGeometry();
            var areaGeometry = new StreamGeometry();
            using (StreamGeometryContext line = lineGeometry.Open())
            using (StreamGeometryContext area = areaGeometry.Open())
            {
                int index = 0;
                while (index < count)
                {
                    while (index < count && !valid[index]) index++;
                    int start = index;
                    if (start >= count) break;
                    while (index < count && valid[index]) index++;
                    int end = index - 1;
                    line.BeginFigure(points[start], false, false);
                    for (int k = start + 1; k <= end; k++) line.LineTo(points[k], true, true);
                    if (end > start)
                    {
                        area.BeginFigure(new Point(points[start].X, bottom), true, true);
                        for (int k = start; k <= end; k++) area.LineTo(points[k], true, true);
                        area.LineTo(new Point(points[end].X, bottom), true, true);
                    }
                }
            }
            lineGeometry.Freeze();
            areaGeometry.Freeze();

            Brush accent = Accent ?? Brushes.DeepSkyBlue;
            var solid = accent as SolidColorBrush;
            Color accentColor = solid != null ? solid.Color : Color.FromRgb(34, 211, 238);
            var fill = new LinearGradientBrush(
                Color.FromArgb(72, accentColor.R, accentColor.G, accentColor.B),
                Color.FromArgb(2, accentColor.R, accentColor.G, accentColor.B),
                90.0);
            fill.Freeze();
            dc.DrawGeometry(fill, null, areaGeometry);

            var linePen = new Pen(accent, 1.8);
            linePen.LineJoin = PenLineJoin.Round;
            linePen.StartLineCap = PenLineCap.Round;
            linePen.EndLineCap = PenLineCap.Round;
            linePen.Freeze();
            dc.DrawGeometry(null, linePen, lineGeometry);

            // Point courant : halo discret + point net.
            int last = count - 1;
            while (last >= 0 && !valid[last]) last--;
            if (last >= 0)
            {
                Point lastPoint = points[last];
                var halo = new SolidColorBrush(Color.FromArgb(50, accentColor.R, accentColor.G, accentColor.B));
                halo.Freeze();
                dc.DrawEllipse(halo, null, lastPoint, 7.5, 7.5);
                dc.DrawEllipse(accent, null, lastPoint, 3.1, 3.1);
                dc.DrawEllipse(Brushes.White, null, lastPoint, 1.25, 1.25);
            }
        }

        private static void DrawText(DrawingContext dc, string text, Point origin, double size, Brush brush, double dpi, TextAlignment alignment)
        {
            var formatted = new FormattedText(text, Fr, FlowDirection.LeftToRight, LabelTypeface, size, brush, dpi);
            formatted.TextAlignment = alignment;
            dc.DrawText(formatted, origin);
        }

        private static void DrawMessage(DrawingContext dc, string text, double width, double height, double dpi)
        {
            var formatted = new FormattedText(text, Fr, FlowDirection.LeftToRight, LabelTypeface, 12.0, MessageBrush, dpi);
            double x = Math.Max(0.0, (width - formatted.Width) / 2.0);
            double y = Math.Max(0.0, (height - formatted.Height) / 2.0);
            dc.DrawText(formatted, new Point(x, y));
        }
    }
}
