using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.Controls;

/// <summary>WPF Gantt renderer with independent server lanes and time-proportional intervals.</summary>
public partial class GanttChartControl : UserControl
{
    private static readonly Color[] CustomerColors =
    [
        Color.FromRgb(82, 140, 205), Color.FromRgb(225, 155, 64), Color.FromRgb(83, 163, 128),
        Color.FromRgb(174, 111, 183), Color.FromRgb(211, 103, 104), Color.FromRgb(79, 164, 177),
        Color.FromRgb(150, 149, 83), Color.FromRgb(111, 127, 183)
    ];

    public static readonly DependencyProperty LanesProperty = DependencyProperty.Register(
        nameof(Lanes), typeof(IReadOnlyList<GanttLaneData>), typeof(GanttChartControl),
        new PropertyMetadata(Array.Empty<GanttLaneData>(), OnChartDataChanged));

    public static readonly DependencyProperty HorizonProperty = DependencyProperty.Register(
        nameof(Horizon), typeof(double), typeof(GanttChartControl), new PropertyMetadata(0d, OnChartDataChanged));

    public static readonly DependencyProperty TimeUnitProperty = DependencyProperty.Register(
        nameof(TimeUnit), typeof(string), typeof(GanttChartControl), new PropertyMetadata("simulation units", OnChartDataChanged));

    public GanttChartControl() => InitializeComponent();

    public IReadOnlyList<GanttLaneData> Lanes
    {
        get => (IReadOnlyList<GanttLaneData>)GetValue(LanesProperty);
        set => SetValue(LanesProperty, value);
    }

    public double Horizon
    {
        get => (double)GetValue(HorizonProperty);
        set => SetValue(HorizonProperty, value);
    }

    public string TimeUnit
    {
        get => (string)GetValue(TimeUnitProperty);
        set => SetValue(TimeUnitProperty, value);
    }

    private static void OnChartDataChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((GanttChartControl)sender).RenderChart();

    private void RenderChart()
    {
        if (Plot is null) return;
        Plot.Children.Clear();
        const double left = 68;
        const double top = 26;
        const double laneHeight = 42;
        const double barHeight = 23;
        double horizon = double.IsFinite(Horizon) ? Math.Max(0, Horizon) : 0;
        double pixelsPerTime = horizon > 1000 ? Math.Min(38, 40000 / horizon) : 38;
        double plotWidth = Math.Max(620, horizon * pixelsPerTime);
        double plotHeight = top + Math.Max(1, Lanes.Count) * laneHeight + 24;
        Plot.Width = left + plotWidth + 20;
        Plot.Height = plotHeight;

        AddText("Server", 4, 2, 58, 20, FontWeights.SemiBold);
        int divisions = horizon > 0 ? Math.Min(12, Math.Max(1, (int)Math.Ceiling(horizon))) : 1;
        for (int i = 0; i <= divisions; i++)
        {
            double time = divisions == 0 ? 0 : horizon * i / divisions;
            double x = left + (horizon > 0 ? time * pixelsPerTime : 0);
            AddLine(x, top - 4, x, plotHeight - 18, Color.FromRgb(232, 236, 240), 1);
            AddText(time.ToString("0.##"), x - 18, plotHeight - 17, 42, 16, FontWeights.Normal);
        }

        AddText($"Time ({TimeUnit})", left + Math.Max(0, plotWidth / 2 - 70), plotHeight - 2, 170, 18, FontWeights.SemiBold);
        for (int laneIndex = 0; laneIndex < Lanes.Count; laneIndex++)
        {
            GanttLaneData lane = Lanes[laneIndex];
            double y = top + laneIndex * laneHeight;
            AddText($"S{lane.ServerId}", 20, y + 4, 40, 20, FontWeights.SemiBold);
            AddLine(left, y + laneHeight - 1, left + plotWidth, y + laneHeight - 1, Color.FromRgb(235, 238, 241), 1);

            foreach (GanttIntervalData interval in lane.Intervals)
            {
                double x = left + interval.StartTime * pixelsPerTime;
                double width = Math.Max(1, interval.Duration * pixelsPerTime);
                var rectangle = new Rectangle
                {
                    Width = width,
                    Height = barHeight,
                    RadiusX = 3,
                    RadiusY = 3,
                    Fill = interval.IsIdle
                        ? new SolidColorBrush(Color.FromRgb(242, 244, 247))
                        : new SolidColorBrush(CustomerColors[(interval.CustomerId!.Value - 1) % CustomerColors.Length]),
                    Stroke = interval.WasTruncated
                        ? new SolidColorBrush(Color.FromRgb(183, 83, 50))
                        : new SolidColorBrush(interval.IsIdle ? Color.FromRgb(213, 218, 224) : Color.FromRgb(48, 58, 68)),
                    StrokeThickness = interval.WasTruncated ? 2 : 1,
                    StrokeDashArray = interval.WasTruncated ? new DoubleCollection([3, 2]) : null,
                    ToolTip = BuildTooltip(interval)
                };
                Plot.Children.Add(rectangle);
                Canvas.SetLeft(rectangle, x);
                Canvas.SetTop(rectangle, y + 4);

                if (!interval.IsIdle && width >= 28)
                {
                    var label = new TextBlock
                    {
                        Text = $"C{interval.CustomerId}",
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White,
                        IsHitTestVisible = false,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Width = Math.Max(0, width - 6)
                    };
                    Plot.Children.Add(label);
                    Canvas.SetLeft(label, x + 3);
                    Canvas.SetTop(label, y + 7);
                }
            }
        }
    }

    private static string BuildTooltip(GanttIntervalData interval) => interval.IsIdle
        ? $"Server {interval.ServerId}\nIdle\nStart: {interval.StartTime:G6}\nEnd: {interval.EndTime:G6}\nDuration: {interval.Duration:G6}"
        : $"Customer {interval.CustomerId}\nServer {interval.ServerId}\n" +
          (interval.Priority.HasValue ? $"Priority: {interval.Priority}\n" : string.Empty) +
          $"Start: {interval.StartTime:G6}\nEnd: {interval.EndTime:G6}\nDuration: {interval.Duration:G6}" +
          (interval.WasPreempted ? "\nService interrupted" : string.Empty) +
          (interval.WasTruncated ? "\nHorizon-truncated" : string.Empty);

    private void AddText(string text, double x, double y, double width, double height, FontWeight weight)
    {
        var label = new TextBlock
        {
            Text = text,
            Width = width,
            Height = height,
            FontSize = 11,
            FontWeight = weight,
            Foreground = new SolidColorBrush(Color.FromRgb(54, 62, 71)),
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false
        };
        Plot.Children.Add(label);
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
    }

    private void AddLine(double x1, double y1, double x2, double y2, Color color, double thickness)
    {
        var line = new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = new SolidColorBrush(color), StrokeThickness = thickness,
            IsHitTestVisible = false
        };
        Plot.Children.Add(line);
    }
}
