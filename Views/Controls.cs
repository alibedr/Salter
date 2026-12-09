using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Salter.Views
{
    /// <summary>24×24 çizgi ikon. Rengi üstteki denetimin yazı renginden (Foreground) alır.</summary>
    public sealed class Icon : FrameworkElement
    {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            "Data", typeof(Geometry), typeof(Icon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
            "Size", typeof(double), typeof(Icon),
            new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            "StrokeThickness", typeof(double), typeof(Icon),
            new FrameworkPropertyMetadata(2.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
            typeof(Icon), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public Geometry Data
        {
            get { return (Geometry)GetValue(DataProperty); }
            set { SetValue(DataProperty, value); }
        }

        public double Size
        {
            get { return (double)GetValue(SizeProperty); }
            set { SetValue(SizeProperty, value); }
        }

        public double StrokeThickness
        {
            get { return (double)GetValue(StrokeThicknessProperty); }
            set { SetValue(StrokeThicknessProperty, value); }
        }

        public Brush Foreground
        {
            get { return (Brush)GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            return new System.Windows.Size(Size, Size);
        }

        protected override void OnRender(DrawingContext dc)
        {
            Geometry data = Data;
            if (data == null) return;
            var pen = new Pen(Foreground, StrokeThickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            double scale = Size / 24.0;
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(null, pen, data);
            dc.Pop();
        }
    }

    /// <summary>Mini çizgi grafik (son ölçümler). Değerler değişince yeniden çizilir.</summary>
    public sealed class Sparkline : FrameworkElement
    {
        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
            "Values", typeof(IList<double>), typeof(Sparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            "Stroke", typeof(Brush), typeof(Sparkline),
            new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            "Fill", typeof(Brush), typeof(Sparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            "StrokeThickness", typeof(double), typeof(Sparkline),
            new FrameworkPropertyMetadata(1.75, FrameworkPropertyMetadataOptions.AffectsRender));

        public IList<double> Values
        {
            get { return (IList<double>)GetValue(ValuesProperty); }
            set { SetValue(ValuesProperty, value); }
        }

        public Brush Stroke
        {
            get { return (Brush)GetValue(StrokeProperty); }
            set { SetValue(StrokeProperty, value); }
        }

        public Brush Fill
        {
            get { return (Brush)GetValue(FillProperty); }
            set { SetValue(FillProperty, value); }
        }

        public double StrokeThickness
        {
            get { return (double)GetValue(StrokeThicknessProperty); }
            set { SetValue(StrokeThicknessProperty, value); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0) return;
            IList<double> values = Values;
            var pen = new Pen(Stroke, StrokeThickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            double pad = StrokeThickness + 1;

            if (values == null || values.Count < 2 || values.All(v => v <= 0))
            {
                // Veri yok ya da çıkış kapalı: tabanda düz çizgi
                dc.DrawLine(pen, new Point(0, height - pad), new Point(width, height - pad));
                return;
            }

            double min = values.Min() * 0.9;
            double max = values.Max() * 1.05;
            double span = max - min;
            if (span <= 0) span = 1;
            var points = new Point[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                double x = i * width / (values.Count - 1);
                double y = height - pad - (values[i] - min) / span * (height - 2 * pad);
                points[i] = new Point(x, y);
            }

            if (Fill != null)
            {
                var area = new StreamGeometry();
                using (StreamGeometryContext ctx = area.Open())
                {
                    ctx.BeginFigure(new Point(0, height), true, true);
                    ctx.PolyLineTo(points, false, false);
                    ctx.LineTo(new Point(width, height), false, false);
                }
                area.Freeze();
                dc.DrawGeometry(Fill, null, area);
            }

            var line = new StreamGeometry();
            using (StreamGeometryContext ctx = line.Open())
            {
                ctx.BeginFigure(points[0], false, false);
                ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
            }
            line.Freeze();
            dc.DrawGeometry(null, pen, line);
        }
    }

    /// <summary>
    /// Duyarlı ızgara: genişliğe sığdığı kadar sütun (en az MinItemWidth, en çok MaxColumns), eşit sütun genişliği,
    /// her satır en uzun öğesi kadar. 16 çıkış geniş pencerede 4×4 dizilir.
    /// </summary>
    public sealed class ResponsiveGrid : Panel
    {
        public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
            "MinItemWidth", typeof(double), typeof(ResponsiveGrid),
            new FrameworkPropertyMetadata(260.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
            "MaxColumns", typeof(int), typeof(ResponsiveGrid),
            new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
            "Spacing", typeof(double), typeof(ResponsiveGrid),
            new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinItemWidth
        {
            get { return (double)GetValue(MinItemWidthProperty); }
            set { SetValue(MinItemWidthProperty, value); }
        }

        public int MaxColumns
        {
            get { return (int)GetValue(MaxColumnsProperty); }
            set { SetValue(MaxColumnsProperty, value); }
        }

        public double Spacing
        {
            get { return (double)GetValue(SpacingProperty); }
            set { SetValue(SpacingProperty, value); }
        }

        public static readonly DependencyProperty BalancedProperty = DependencyProperty.Register(
            "Balanced", typeof(bool), typeof(ResponsiveGrid),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

        /// <summary>Satırları dengeler (özet kartları için); çıkış ızgarasında kapalı.</summary>
        public bool Balanced
        {
            get { return (bool)GetValue(BalancedProperty); }
            set { SetValue(BalancedProperty, value); }
        }

        private int _columns = 1;
        private double _itemWidth;
        private readonly List<double> _rowHeights = new List<double>();

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = double.IsInfinity(availableSize.Width) ? MinItemWidth * MaxColumns + Spacing * (MaxColumns - 1) : availableSize.Width;
            // Sütun sayısı genişliğe bağlı: filtreyle az kart kalınca kartlar dev gibi uzamaz
            _columns = Math.Max(1, Math.Min(Math.Max(1, MaxColumns), (int)Math.Floor((width + Spacing) / (MinItemWidth + Spacing))));
            if (Balanced)
            {
                // Son satırda tek başına kart kalmasın: 5 kart 4 sütuna sığıyorsa 4+1 yerine 3+2
                int count = 0;
                foreach (UIElement child in InternalChildren) if (child.Visibility != Visibility.Collapsed) count++;
                if (count > _columns)
                {
                    int rows = (count + _columns - 1) / _columns;
                    _columns = (count + rows - 1) / rows;
                }
            }
            _itemWidth = Math.Max(0, (width - Spacing * (_columns - 1)) / _columns);

            _rowHeights.Clear();
            int index = 0;
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed) continue;
                child.Measure(new Size(_itemWidth, double.PositiveInfinity));
                int row = index / _columns;
                if (_rowHeights.Count <= row) _rowHeights.Add(0);
                _rowHeights[row] = Math.Max(_rowHeights[row], child.DesiredSize.Height);
                index++;
            }
            double height = _rowHeights.Sum() + Spacing * Math.Max(0, _rowHeights.Count - 1);
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _itemWidth = Math.Max(0, (finalSize.Width - Spacing * (_columns - 1)) / _columns);
            int index = 0;
            double y = 0;
            int currentRow = 0;
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed) continue;
                int row = index / _columns;
                int column = index % _columns;
                if (row != currentRow)
                {
                    y += _rowHeights[currentRow] + Spacing;
                    currentRow = row;
                }
                double rowHeight = row < _rowHeights.Count ? _rowHeights[row] : child.DesiredSize.Height;
                child.Arrange(new Rect(column * (_itemWidth + Spacing), y, _itemWidth, rowHeight));
                index++;
            }
            return finalSize;
        }
    }

    /// <summary>Ekli özellikler: görünür olunca odak alma ve PasswordBox bağlama.</summary>
    public static class Ui
    {
        public static readonly DependencyProperty FocusOnVisibleProperty = DependencyProperty.RegisterAttached(
            "FocusOnVisible", typeof(bool), typeof(Ui), new PropertyMetadata(false, OnFocusOnVisibleChanged));

        public static bool GetFocusOnVisible(DependencyObject d) { return (bool)d.GetValue(FocusOnVisibleProperty); }
        public static void SetFocusOnVisible(DependencyObject d, bool value) { d.SetValue(FocusOnVisibleProperty, value); }

        private static void OnFocusOnVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var element = d as UIElement;
            if (element == null) return;
            element.IsVisibleChanged -= FocusWhenVisible;
            if ((bool)e.NewValue) element.IsVisibleChanged += FocusWhenVisible;
        }

        private static void FocusWhenVisible(object sender, DependencyPropertyChangedEventArgs e)
        {
            var element = (UIElement)sender;
            if (!(bool)e.NewValue) return;
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => element.Focus()));
        }

        /// <summary>PasswordBox'ın şifresini görünüm modelindeki bir metne iki yönlü bağlar.</summary>
        public static readonly DependencyProperty BoundPasswordProperty = DependencyProperty.RegisterAttached(
            "BoundPassword", typeof(string), typeof(Ui),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundPasswordChanged));

        public static string GetBoundPassword(DependencyObject d) { return (string)d.GetValue(BoundPasswordProperty); }
        public static void SetBoundPassword(DependencyObject d, string value) { d.SetValue(BoundPasswordProperty, value); }

        private static readonly DependencyProperty UpdatingProperty = DependencyProperty.RegisterAttached(
            "Updating", typeof(bool), typeof(Ui), new PropertyMetadata(false));

        private static void OnBoundPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var box = d as PasswordBox;
            if (box == null) return;
            box.PasswordChanged -= PasswordChanged;
            if (!(bool)box.GetValue(UpdatingProperty))
            {
                string value = (string)e.NewValue ?? "";
                if (box.Password != value) box.Password = value;
            }
            box.PasswordChanged += PasswordChanged;
        }

        private static void PasswordChanged(object sender, RoutedEventArgs e)
        {
            var box = (PasswordBox)sender;
            box.SetValue(UpdatingProperty, true);
            SetBoundPassword(box, box.Password);
            box.SetValue(UpdatingProperty, false);
        }
    }
}
