using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wattson.Desktop;

public partial class Badge : Window
{
    public Badge() => InitializeComponent();

    internal void UpdateReading(double? value, bool expanded)
    {
        Reading.Text = Flyout.Format(value) + " W";
        Indicator.Visibility = expanded ? Visibility.Visible : Visibility.Hidden;
        Indicator.Background = (Brush)FindResource(value.HasValue ? "Signal" : "Muted");
        BoltIcon.Fill = (Brush)FindResource(value.HasValue ? "Gold" : "Muted");
    }
}

public partial class Flyout : Window
{
    public Flyout() => InitializeComponent();

    internal static string Format(double? value) => value is double watts
        ? Math.Round(watts, MidpointRounding.AwayFromZero).ToString("0")
        : "—";

    internal void UpdateReading(MinuteHistory history, string status, string detail)
    {
        Status.Text = status;
        Dot.Fill = (Brush)FindResource(history.Current.HasValue ? "Signal" : "Muted");
        Power.Text = Format(history.Current);
        Mean.Text = Format(history.Average) + " W";
        Maximum.Text = Format(history.Peak) + " W";
        Hint.Visibility = history.Current.HasValue ? Visibility.Collapsed : Visibility.Visible;
        Hint.Text = detail;
        Graph.History = history;
        Graph.InvalidateVisual();
    }
}

public sealed class Trend : FrameworkElement
{
    internal MinuteHistory? History { get; set; }
    private static readonly Pen GridLine = new(new SolidColorBrush(Color.FromRgb(47, 62, 72)), 1)
        { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
    private static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(113, 239, 211));
    private static readonly Pen Line = new(Mint, 2.2)
        { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private static readonly Brush Fill = new LinearGradientBrush(Color.FromArgb(76, 99, 246, 207),
        Color.FromArgb(0, 99, 246, 207), 90);

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        foreach (var y in new[] { 7.0, height / 2, height - 7 })
            dc.DrawLine(GridLine, new Point(0, y), new Point(width, y));
        if (History is not { Count: > 0 } history) return;

        // 以最后一秒为右沿，启动不足一分钟时左侧留空。至少留 30 W 量程抑制噪声。
        var samples = history.Samples;
        var high = history.Peak!.Value;
        var low = samples.Min(p => p.Watts);
        var range = Math.Max(30, (high - low) * 1.4);
        var mid = (high + low) / 2;
        var points = samples.Select(p => new Point(
            width - 1 - (samples[^1].Second - p.Second) * (width - 2) / 60.0,
            height / 2 - (p.Watts - mid) * (height - 16) / range)).ToArray();

        int start = 0;
        for (int end = 0; end < points.Length; ++end)
        {
            if (end + 1 < points.Length && samples[end + 1].Second - samples[end].Second <= 2) continue;
            if (end > start)
            {
                var path = new StreamGeometry();
                using (var context = path.Open())
                {
                    context.BeginFigure(new Point(points[start].X, height), true, false);
                    context.LineTo(points[start], false, false);
                    for (int i = start + 1; i <= end; ++i) context.LineTo(points[i], true, false);
                    context.LineTo(new Point(points[end].X, height), false, false);
                }
                path.Freeze();
                dc.DrawGeometry(Fill, Line, path);
            }
            start = end + 1;
        }
        dc.DrawEllipse(Mint, new Pen(new SolidColorBrush(Color.FromRgb(19, 31, 40)), 1.5), points[^1], 3.8, 3.8);
    }
}
