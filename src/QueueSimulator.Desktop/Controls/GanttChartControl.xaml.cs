using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Desktop.Controls;

/// <summary>WPF Gantt renderer with pinned server labels, horizontal panning/scrolling, zoom/fit, and time-proportional intervals.</summary>
public partial class GanttChartControl : UserControl
{
    private static readonly Color[] CustomerColors =
    [
        Color.FromRgb(59, 118, 184),   // Steel blue
        Color.FromRgb(194, 118, 32),   // Deep amber
        Color.FromRgb(56, 138, 102),   // Sage emerald
        Color.FromRgb(142, 86, 156),   // Muted plum
        Color.FromRgb(186, 76, 78),    // Terracotta rose
        Color.FromRgb(49, 134, 148),   // Teal slate
        Color.FromRgb(120, 122, 56),   // Olive ochre
        Color.FromRgb(88, 104, 168)    // Indigo slate
    ];

    private const double LeftMargin = 16;
    private const double RightMargin = 52;
    private const double TopHeaderHeight = 30;
    private const double LaneHeight = 52;
    private const double BarHeight = 34;
    private const double AxisHeight = 46;

    private double _zoomFactor = 1.0;
    private bool _fitToWidth;
    private bool _isDragging;
    private Point _dragStartPoint;
    private double _dragStartHorizontalOffset;

    public static readonly DependencyProperty LanesProperty = DependencyProperty.Register(
        nameof(Lanes), typeof(IReadOnlyList<GanttLaneData>), typeof(GanttChartControl),
        new PropertyMetadata(Array.Empty<GanttLaneData>(), OnChartDataChanged));

    public static readonly DependencyProperty HorizonProperty = DependencyProperty.Register(
        nameof(Horizon), typeof(double), typeof(GanttChartControl), new PropertyMetadata(0d, OnChartDataChanged));

    public static readonly DependencyProperty TimeUnitProperty = DependencyProperty.Register(
        nameof(TimeUnit), typeof(string), typeof(GanttChartControl), new PropertyMetadata("simulation units", OnChartDataChanged));

    public GanttChartControl()
    {
        InitializeComponent();
        RenderChart();
    }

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

    private void OnControlSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_fitToWidth || Lanes.Count > 0)
        {
            RenderChart();
        }
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e)
    {
        if (_fitToWidth)
        {
            _zoomFactor = GetCurrentEffectivePixelsPerTime() / GetBasePixelsPerTime();
            _fitToWidth = false;
        }

        _zoomFactor = Math.Min(16.0, _zoomFactor * 1.4);
        RenderChart();
    }

    private void OnZoomOutClick(object sender, RoutedEventArgs e)
    {
        if (_fitToWidth)
        {
            _zoomFactor = GetCurrentEffectivePixelsPerTime() / GetBasePixelsPerTime();
            _fitToWidth = false;
        }

        _zoomFactor = Math.Max(0.05, _zoomFactor / 1.4);
        RenderChart();
    }

    private void OnFitClick(object sender, RoutedEventArgs e)
    {
        _fitToWidth = true;
        TimelineScroller.ScrollToHorizontalOffset(0);
        RenderChart();
    }

    private void OnTimelineScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (Math.Abs(e.VerticalChange) > 0.1)
        {
            LaneHeaderScroller.ScrollToVerticalOffset(e.VerticalOffset);
        }
    }

    private void OnTimelinePreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (e.Delta > 0)
            {
                OnZoomInClick(sender, e);
            }
            else
            {
                OnZoomOutClick(sender, e);
            }

            e.Handled = true;
            return;
        }

        if (TimelineScroller.ScrollableWidth > 0)
        {
            double step = -e.Delta * 0.8;
            double targetOffset = Math.Clamp(
                TimelineScroller.HorizontalOffset + step,
                0,
                TimelineScroller.ScrollableWidth);
            TimelineScroller.ScrollToHorizontalOffset(targetOffset);
            e.Handled = true;
        }
    }

    private void OnPlotMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (TimelineScroller.ScrollableWidth <= 0)
        {
            return;
        }

        _isDragging = true;
        _dragStartPoint = e.GetPosition(TimelineScroller);
        _dragStartHorizontalOffset = TimelineScroller.HorizontalOffset;
        Plot.CaptureMouse();
    }

    private void OnPlotMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        Point current = e.GetPosition(TimelineScroller);
        double deltaX = current.X - _dragStartPoint.X;
        double targetOffset = Math.Clamp(
            _dragStartHorizontalOffset - deltaX,
            0,
            TimelineScroller.ScrollableWidth);
        TimelineScroller.ScrollToHorizontalOffset(targetOffset);
    }

    private void OnPlotMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            Plot.ReleaseMouseCapture();
        }
    }

    private void OnPlotLostCapture(object sender, MouseEventArgs e) => _isDragging = false;

    private double GetSafeHorizon() => double.IsFinite(Horizon) ? Math.Max(0, Horizon) : 0;

    private double GetBasePixelsPerTime()
    {
        double horizon = GetSafeHorizon();
        return horizon > 1000 ? Math.Min(38.0, 40000.0 / horizon) : 38.0;
    }

    private double GetCurrentEffectivePixelsPerTime()
    {
        double horizon = GetSafeHorizon();
        if (_fitToWidth && horizon > 0)
        {
            double viewportWidth = GetEffectiveViewportWidth();
            double usableWidth = Math.Max(120, viewportWidth - LeftMargin - RightMargin);
            return Math.Clamp(usableWidth / horizon, 0.05, 400.0);
        }

        return Math.Clamp(GetBasePixelsPerTime() * _zoomFactor, 0.05, 400.0);
    }

    private double GetEffectiveViewportWidth()
    {
        if (TimelineScroller.ViewportWidth > 0)
        {
            return TimelineScroller.ViewportWidth;
        }

        if (ActualWidth > 74)
        {
            return ActualWidth - 74;
        }

        return 620;
    }

    private void RenderChart()
    {
        if (Plot is null || LaneHeaderCanvas is null)
        {
            return;
        }

        Plot.Children.Clear();
        LaneHeaderCanvas.Children.Clear();

        IReadOnlyList<GanttLaneData> lanes = Lanes ?? [];
        double horizon = GetSafeHorizon();
        bool hasContent = lanes.Count > 0 && (horizon > 0 || lanes.Any(l => l.Intervals.Count > 0));

        EmptyStateText.Visibility = hasContent ? Visibility.Collapsed : Visibility.Visible;
        if (!hasContent)
        {
            LaneHeaderCanvas.Width = 72;
            LaneHeaderCanvas.Height = 110;
            Plot.Width = Math.Max(300, GetEffectiveViewportWidth());
            Plot.Height = 110;
            ScaleLabel.Text = "No data";
            FooterHint.Text = "Run a simulation to view server intervals.";
            return;
        }

        double pixelsPerTime = GetCurrentEffectivePixelsPerTime();
        double horizonWidth = horizon * pixelsPerTime;
        double viewportWidth = GetEffectiveViewportWidth();

        double lanesHeight = lanes.Count * LaneHeight;
        double totalHeight = TopHeaderHeight + lanesHeight + AxisHeight;
        double plotWidth = _fitToWidth
            ? viewportWidth
            : Math.Max(viewportWidth, LeftMargin + horizonWidth + RightMargin);

        LaneHeaderCanvas.Width = 72;
        LaneHeaderCanvas.Height = totalHeight;
        Plot.Width = plotWidth;
        Plot.Height = totalHeight;

        ScaleLabel.Text = _fitToWidth
            ? $"Fit ({pixelsPerTime:0.##} px/unit)"
            : $"Scale: {pixelsPerTime:0.##} px/unit";
        FooterHint.Text = $"Observation range: 0 to {horizon:0.##} {TimeUnit}  |  Drag horizontally, use the scrollbar, or scroll mouse wheel to pan; Ctrl + wheel to zoom.";

        // Sticky Left Header & Lane Divider
        AddHeaderText("Server", 6, 6, 60, 20, FontWeights.SemiBold);
        AddHeaderLine(0, TopHeaderHeight - 1, 72, TopHeaderHeight - 1, Color.FromRgb(226, 232, 240), 1);

        // Top & Baseline Plot Boundaries
        AddPlotLine(LeftMargin, TopHeaderHeight - 1, plotWidth, TopHeaderHeight - 1, Color.FromRgb(226, 232, 240), 1);
        AddPlotLine(LeftMargin, TopHeaderHeight + lanesHeight, plotWidth, TopHeaderHeight + lanesHeight, Color.FromRgb(203, 213, 225), 1);

        // Time Gridlines and Non-Overlapping Axis Ticks
        double tickStep = CalculateNiceStep(horizon, Math.Max(2, horizonWidth / 95.0));
        if (horizon > 0 && tickStep > 0)
        {
            double lastTickX = double.NegativeInfinity;
            double endX = LeftMargin + horizon * pixelsPerTime;

            for (double time = 0; time <= horizon + tickStep * 1e-9; time += tickStep)
            {
                double clampedTime = Math.Min(time, horizon);
                double x = LeftMargin + clampedTime * pixelsPerTime;
                AddPlotLine(x, TopHeaderHeight - 4, x, TopHeaderHeight + lanesHeight + 4, Color.FromRgb(232, 236, 242), 1);

                bool isLastAndCloseToEnd = horizon - clampedTime > tickStep * 0.1 && (endX - x) < 54;
                if (!isLastAndCloseToEnd && (x - lastTickX) >= 50)
                {
                    AddPlotText(clampedTime.ToString("0.##", CultureInfo.InvariantCulture), x - 26, TopHeaderHeight + lanesHeight + 6, 52, 16, FontWeights.Normal, TextAlignment.Center, Color.FromRgb(51, 65, 85));
                    lastTickX = x;
                }
            }

            if ((endX - lastTickX) >= 46)
            {
                AddPlotLine(endX, TopHeaderHeight - 4, endX, TopHeaderHeight + lanesHeight + 5, Color.FromRgb(148, 163, 184), 1);
                AddPlotText(horizon.ToString("0.##", CultureInfo.InvariantCulture), endX - 26, TopHeaderHeight + lanesHeight + 6, 52, 16, FontWeights.SemiBold, TextAlignment.Center, Color.FromRgb(15, 23, 42));
            }
        }
        else
        {
            AddPlotLine(LeftMargin, TopHeaderHeight - 4, LeftMargin, TopHeaderHeight + lanesHeight + 4, Color.FromRgb(232, 236, 242), 1);
            AddPlotText("0", LeftMargin - 18, TopHeaderHeight + lanesHeight + 6, 36, 16, FontWeights.Normal, TextAlignment.Center, Color.FromRgb(51, 65, 85));
        }

        // Axis Title inside Plot.Height
        double axisTitleX = horizonWidth > viewportWidth
            ? LeftMargin
            : LeftMargin + Math.Max(0, horizonWidth / 2 - 120);
        AddPlotText(
            $"Time ({TimeUnit})",
            axisTitleX,
            TopHeaderHeight + lanesHeight + 25,
            240,
            18,
            FontWeights.SemiBold,
            horizonWidth > viewportWidth ? TextAlignment.Left : TextAlignment.Center,
            Color.FromRgb(30, 41, 59));

        double barTopOffset = (LaneHeight - BarHeight) / 2;

        for (int laneIndex = 0; laneIndex < lanes.Count; laneIndex++)
        {
            GanttLaneData lane = lanes[laneIndex];
            double y = TopHeaderHeight + laneIndex * LaneHeight;

            AddHeaderText($"S{lane.ServerId}", 6, y + (LaneHeight - 18) / 2, 60, 20, FontWeights.SemiBold);
            AddHeaderLine(0, y + LaneHeight - 1, 72, y + LaneHeight - 1, Color.FromRgb(235, 238, 241), 1);
            AddPlotLine(LeftMargin, y + LaneHeight - 1, plotWidth, y + LaneHeight - 1, Color.FromRgb(235, 238, 241), 1);

            foreach (GanttIntervalData interval in lane.Intervals)
            {
                double x = LeftMargin + interval.StartTime * pixelsPerTime;
                double proportionalWidth = interval.Duration * pixelsPerTime;
                double width = Math.Max(1.0, proportionalWidth);

                Brush fillBrush;
                Brush strokeBrush;
                double strokeThickness;
                DoubleCollection? strokeDash;

                if (interval.IsIdle)
                {
                    fillBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                    strokeBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
                    strokeThickness = 1;
                    strokeDash = null;
                }
                else
                {
                    fillBrush = new SolidColorBrush(CustomerColors[(interval.CustomerId!.Value - 1) % CustomerColors.Length]);
                    if (interval.WasTruncated)
                    {
                        strokeBrush = new SolidColorBrush(Color.FromRgb(185, 28, 28));
                        strokeThickness = 2.2;
                        strokeDash = new DoubleCollection([2, 2]);
                    }
                    else if (interval.WasPreempted)
                    {
                        strokeBrush = new SolidColorBrush(Color.FromRgb(217, 119, 6));
                        strokeThickness = 2.0;
                        strokeDash = new DoubleCollection([5, 2]);
                    }
                    else
                    {
                        strokeBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                        strokeThickness = 1.0;
                        strokeDash = null;
                    }
                }

                var rectangle = new Rectangle
                {
                    Width = width,
                    Height = BarHeight,
                    RadiusX = 3,
                    RadiusY = 3,
                    Fill = fillBrush,
                    Stroke = strokeBrush,
                    StrokeThickness = strokeThickness,
                    StrokeDashArray = strokeDash,
                    ToolTip = BuildTooltip(interval, TimeUnit)
                };

                Plot.Children.Add(rectangle);
                Canvas.SetLeft(rectangle, x);
                Canvas.SetTop(rectangle, y + barTopOffset);

                // Distinct visual marker on right edge for interrupted vs truncated intervals when wide enough
                if (!interval.IsIdle && interval.WasPreempted && !interval.WasTruncated && proportionalWidth >= 10)
                {
                    var interruptMarker = new Rectangle
                    {
                        Width = 3,
                        Height = BarHeight - 4,
                        Fill = new SolidColorBrush(Color.FromRgb(253, 224, 71)),
                        IsHitTestVisible = false
                    };
                    Plot.Children.Add(interruptMarker);
                    Canvas.SetLeft(interruptMarker, x + width - 4);
                    Canvas.SetTop(interruptMarker, y + barTopOffset + 2);
                }

                // Render label only when it fits comfortably inside the proportional bar width
                string? blockLabel = interval.IsIdle ? "Idle" : $"C{interval.CustomerId}";
                Color labelColor = interval.IsIdle ? Color.FromRgb(100, 116, 139) : Colors.White;
                double fontSize = interval.IsIdle ? 11 : 12;
                FontWeight fontWeight = interval.IsIdle ? FontWeights.Medium : FontWeights.SemiBold;

                if (CanFitLabel(blockLabel, fontSize, fontWeight, proportionalWidth - 8))
                {
                    var label = new TextBlock
                    {
                        Text = blockLabel,
                        FontSize = fontSize,
                        FontWeight = fontWeight,
                        Foreground = new SolidColorBrush(labelColor),
                        TextAlignment = TextAlignment.Center,
                        IsHitTestVisible = false,
                        TextTrimming = TextTrimming.None,
                        Width = Math.Max(0, proportionalWidth - 6)
                    };
                    Plot.Children.Add(label);
                    Canvas.SetLeft(label, x + 3);
                    Canvas.SetTop(label, y + barTopOffset + (BarHeight - (fontSize + 5)) / 2);
                }
            }
        }
    }

    private bool CanFitLabel(string text, double fontSize, FontWeight weight, double maxWidth)
    {
        if (maxWidth <= 8)
        {
            return false;
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            Brushes.Black,
            dpi);

        return formatted.Width + 2 <= maxWidth;
    }

    private static double CalculateNiceStep(double range, double targetTicks)
    {
        if (range <= 0 || targetTicks <= 0)
        {
            return 1;
        }

        double roughStep = range / targetTicks;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(roughStep)));
        double normalized = roughStep / magnitude;

        double niceNormalized = normalized switch
        {
            <= 1.0 => 1.0,
            <= 2.0 => 2.0,
            <= 5.0 => 5.0,
            _ => 10.0
        };

        return niceNormalized * magnitude;
    }

    private static string BuildTooltip(GanttIntervalData interval, string timeUnit)
    {
        string status = interval.IsIdle
            ? "Idle"
            : interval.WasTruncated
                ? "Horizon-truncated (simulation ended before completion)"
                : interval.WasPreempted
                    ? "Interrupted (preempted)"
                    : "Completed service segment";

        return interval.IsIdle
            ? $"Server: S{interval.ServerId}\nStatus: {status}\nStart: {interval.StartTime:G6} {timeUnit}\nEnd: {interval.EndTime:G6} {timeUnit}\nDuration: {interval.Duration:G6} {timeUnit}"
            : $"Customer: C{interval.CustomerId}\nServer: S{interval.ServerId}\n" +
              (interval.Priority.HasValue ? $"Priority: {interval.Priority}\n" : string.Empty) +
              $"Status: {status}\n" +
              $"Start: {interval.StartTime:G6} {timeUnit}\n" +
              $"End: {interval.EndTime:G6} {timeUnit}\n" +
              $"Duration: {interval.Duration:G6} {timeUnit}";
    }

    private void AddHeaderText(string text, double x, double y, double width, double height, FontWeight weight)
    {
        var label = CreateLabel(text, width, height, weight, TextAlignment.Center, Color.FromRgb(30, 41, 59));
        LaneHeaderCanvas.Children.Add(label);
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
    }

    private void AddHeaderLine(double x1, double y1, double x2, double y2, Color color, double thickness)
    {
        var line = CreateLine(x1, y1, x2, y2, color, thickness);
        LaneHeaderCanvas.Children.Add(line);
    }

    private void AddPlotText(string text, double x, double y, double width, double height, FontWeight weight, TextAlignment alignment, Color color)
    {
        var label = CreateLabel(text, width, height, weight, alignment, color);
        Plot.Children.Add(label);
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
    }

    private void AddPlotLine(double x1, double y1, double x2, double y2, Color color, double thickness)
    {
        var line = CreateLine(x1, y1, x2, y2, color, thickness);
        Plot.Children.Add(line);
    }

    private static TextBlock CreateLabel(string text, double width, double height, FontWeight weight, TextAlignment alignment, Color color) => new()
    {
        Text = text,
        Width = width,
        Height = height,
        FontSize = 11.5,
        FontWeight = weight,
        Foreground = new SolidColorBrush(color),
        TextAlignment = alignment,
        IsHitTestVisible = false
    };

    private static Line CreateLine(double x1, double y1, double x2, double y2, Color color, double thickness) => new()
    {
        X1 = x1,
        Y1 = y1,
        X2 = x2,
        Y2 = y2,
        Stroke = new SolidColorBrush(color),
        StrokeThickness = thickness,
        IsHitTestVisible = false
    };
}
