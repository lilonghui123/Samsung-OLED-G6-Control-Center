using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;
using SamsungOLEDG6.App.Localization;

namespace SamsungOLEDG6.App.Controls;

/// <summary>极简实时折线图：数据来自本机真实采样（亮度百分比），无任何模拟曲线。</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IEnumerable), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnValuesChanged));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FixedMaximumProperty = DependencyProperty.Register(
        nameof(FixedMaximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public Sparkline()
    {
        IsHitTestVisible = false;
        MinHeight = 60;
    }

    public IEnumerable? Values
    {
        get => (IEnumerable?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double FixedMaximum
    {
        get => (double)GetValue(FixedMaximumProperty);
        set => SetValue(FixedMaximumProperty, value);
    }

    private static void OnValuesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Sparkline chart) return;
        if (e.OldValue is INotifyCollectionChanged oldCol) oldCol.CollectionChanged -= chart.OnCollectionChanged;
        if (e.NewValue is INotifyCollectionChanged newCol) newCol.CollectionChanged += chart.OnCollectionChanged;
        chart.InvalidateVisual();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 4 || height <= 4) return;

        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x12, 0x16, 0x1E)), null,
            new Rect(0, 0, width, height), 8, 8);

        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 1);
        for (var i = 1; i < 4; i++)
        {
            var y = height * i / 4.0;
            dc.DrawLine(gridPen, new Point(8, y), new Point(width - 8, y));
        }

        var values = new List<double>();
        if (Values is not null)
        {
            foreach (var item in Values)
            {
                if (item is double d) values.Add(d);
                else if (item is IConvertible c) values.Add(c.ToDouble(null));
            }
        }

        if (values.Count < 2)
        {
            if (values.Count == 1)
            {
                // 只有一个真实采样时只画一个点，不连成直线，避免伪造走势
                var max1 = Math.Max(FixedMaximum, values[0]);
                var y1 = height - 8 - values[0] / max1 * (height - 16);
                dc.DrawEllipse(Stroke ?? Brushes.DodgerBlue, null, new Point(width - 14, y1), 3.5, 3.5);
                var single = new FormattedText($"首个采样 {values[0]:F0}%（30 秒间隔累积）",
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei UI"), 11,
                    new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), 1.0);
                dc.DrawText(single, new Point(14, height / 2 - 8));
                return;
            }

            var text = new FormattedText(LocalizationService.Instance.T("等待真实采样…"), System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 11,
                new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), 1.0);
            dc.DrawText(text, new Point(14, height / 2 - 8));
            return;
        }

        var max = Math.Max(FixedMaximum, values.Max());
        var stepX = (width - 16) / Math.Max(1, values.Count - 1);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var firstY = height - 8 - values[0] / max * (height - 16);
            ctx.BeginFigure(new Point(8, firstY), false, false);
            for (var i = 1; i < values.Count; i++)
            {
                var x = 8 + i * stepX;
                var y = height - 8 - values[i] / max * (height - 16);
                ctx.LineTo(new Point(x, y), true, false);
            }
        }

        geometry.Freeze();
        var stroke = Stroke ?? Brushes.DodgerBlue;
        dc.DrawGeometry(null, new Pen(stroke, 2) { LineJoin = PenLineJoin.Round }, geometry);

        var fill = new StreamGeometry();
        using (var ctx = fill.Open())
        {
            var firstY = height - 8 - values[0] / max * (height - 16);
            ctx.BeginFigure(new Point(8, height - 6), true, true);
            ctx.LineTo(new Point(8, firstY), true, false);
            for (var i = 1; i < values.Count; i++)
            {
                var x = 8 + i * stepX;
                var y = height - 8 - values[i] / max * (height - 16);
                ctx.LineTo(new Point(x, y), true, false);
            }

            ctx.LineTo(new Point(8 + (values.Count - 1) * stepX, height - 6), true, false);
        }

        fill.Freeze();
        var gradient = new LinearGradientBrush(
            Color.FromArgb(0x55, 0x3B, 0x82, 0xF6),
            Color.FromArgb(0x00, 0x3B, 0x82, 0xF6), 90);
        dc.DrawGeometry(gradient, null, fill);
    }
}
