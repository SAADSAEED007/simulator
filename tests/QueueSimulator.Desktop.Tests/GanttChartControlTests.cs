using System.Windows;
using System.Windows.Controls;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Controls;

namespace QueueSimulator.Desktop.Tests;

public sealed class GanttChartControlTests
{
    [Fact]
    public void LongHorizon_ExpandsPlotWidthAndKeepsLabelsInsidePlotBounds()
    {
        RunInSta(() =>
        {
            var control = new GanttChartControl
            {
                Width = 800,
                Height = 400,
                Horizon = 200,
                TimeUnit = "minutes",
                Lanes =
                [
                    new GanttLaneData(1,
                    [
                        new GanttIntervalData(1, 1, 0, 15, null, false, false, false),
                        new GanttIntervalData(1, null, 15, 22, null, true, false, false),
                        new GanttIntervalData(1, 2, 22, 180, 1, false, true, false)
                    ])
                ]
            };

            control.Measure(new Size(800, 400));
            control.Arrange(new Rect(0, 0, 800, 400));
            control.UpdateLayout();

            var plot = (Canvas)control.FindName("Plot");
            var laneHeaderCanvas = (Canvas)control.FindName("LaneHeaderCanvas");
            var timelineScroller = (ScrollViewer)control.FindName("TimelineScroller");

            Assert.True(plot.Width > 800, $"Expected scrollable plot width > 800, got {plot.Width}.");
            Assert.True(timelineScroller.ScrollableWidth > 0, "Expected horizontal scrollbar range to be positive.");
            Assert.Equal(72, laneHeaderCanvas.Width);
            Assert.Equal(plot.Height, laneHeaderCanvas.Height);

            foreach (UIElement child in plot.Children)
            {
                if (child is TextBlock text)
                {
                    double height = double.IsNaN(text.Height) ? text.ActualHeight : text.Height;
                    double bottom = Canvas.GetTop(text) + height;
                    Assert.True(bottom <= plot.Height + 0.01,
                        $"Text '{text.Text}' bottom ({bottom}) exceeded Plot.Height ({plot.Height}).");
                }
            }

            var fitButton = FindButtonByContent(control, "Fit");
            Assert.NotNull(fitButton);
            fitButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            control.UpdateLayout();

            Assert.True(plot.Width <= 800, $"Expected fit plot width <= 800, got {plot.Width}.");
        });
    }

    [Fact]
    public void DataControlsScrollBarStyle_AllowsFullWidthHorizontalScrollBar()
    {
        RunInSta(() =>
        {
            if (Application.Current is null)
            {
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            }

            Application.ResourceAssembly ??= typeof(GanttChartControl).Assembly;

            var designTokens = (ResourceDictionary)Application.LoadComponent(
                new Uri("/QueueSimulator.Desktop;component/Resources/DesignTokens.xaml", UriKind.Relative));
            Application.Current!.Resources.MergedDictionaries.Add(designTokens);
            var dataControls = (ResourceDictionary)Application.LoadComponent(
                new Uri("/QueueSimulator.Desktop;component/Resources/DataControls.xaml", UriKind.Relative));

            var scrollBar = new System.Windows.Controls.Primitives.ScrollBar
            {
                Orientation = Orientation.Horizontal,
                Width = double.NaN
            };
            scrollBar.Resources.MergedDictionaries.Add(designTokens);
            scrollBar.Resources.MergedDictionaries.Add(dataControls);
            scrollBar.Style = (Style)dataControls[typeof(System.Windows.Controls.Primitives.ScrollBar)];

            scrollBar.Measure(new Size(600, 40));
            scrollBar.Arrange(new Rect(0, 0, 600, 40));

            Assert.Equal(600, scrollBar.ActualWidth, 1);
            Assert.Equal(12, scrollBar.ActualHeight, 1);
        });
    }

    private static Button? FindButtonByContent(DependencyObject parent, string content)
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is Button button && Equals(button.Content, content))
            {
                return button;
            }

            Button? nested = FindButtonByContent(child, content);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    [Fact]
    public void EmptyLanes_ShowsEmptyStateOverlay()
    {
        RunInSta(() =>
        {
            var control = new GanttChartControl
            {
                Width = 800,
                Height = 300,
                Horizon = 0,
                Lanes = []
            };

            control.Measure(new Size(800, 300));
            control.Arrange(new Rect(0, 0, 800, 300));
            control.UpdateLayout();

            var emptyStateText = (TextBlock)control.FindName("EmptyStateText");
            Assert.Equal(Visibility.Visible, emptyStateText.Visibility);
        });
    }

    [Fact]
    public void ServiceBlocks_KeepConsistentCustomerColorsAndDistinguishInterruptedFromTruncated()
    {
        RunInSta(() =>
        {
            GanttLaneData[] lanes =
            [
                new GanttLaneData(1,
                [
                    new GanttIntervalData(1, 1, 0, 2, 3, false, true, false),
                    new GanttIntervalData(1, 2, 2, 3, 2, false, true, false),
                    new GanttIntervalData(1, 2, 6, 9, 2, false, false, false),
                    new GanttIntervalData(1, 1, 9, 15, 3, false, false, true)
                ])
            ];

            var control = new GanttChartControl
            {
                Width = 900,
                Height = 400,
                Horizon = 15,
                TimeUnit = "minutes",
                Lanes = lanes
            };

            control.Measure(new Size(900, 400));
            control.Arrange(new Rect(0, 0, 900, 400));
            control.UpdateLayout();

            var plot = (Canvas)control.FindName("Plot");
            var intervalBars = plot.Children
                .OfType<System.Windows.Shapes.Rectangle>()
                .Where(rect => rect.ToolTip is string)
                .ToArray();

            Assert.Equal(4, intervalBars.Length);
            Assert.All(intervalBars, rect => Assert.Equal(34, rect.Height, 1));

            // Customer C1 [0,2] and C1 [9,15] keep identical fill color
            var c1FirstFill = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[0].Fill);
            var c1ResumedFill = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[3].Fill);
            Assert.Equal(c1FirstFill.Color, c1ResumedFill.Color);

            // Customer C2 [2,3] and C2 [6,9] keep identical fill color
            var c2FirstFill = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[1].Fill);
            var c2ResumedFill = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[2].Fill);
            Assert.Equal(c2FirstFill.Color, c2ResumedFill.Color);

            // Interrupted [0,2] and truncated [9,15] use distinct stroke colors and tooltip status
            var interruptedStroke = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[0].Stroke);
            var truncatedStroke = Assert.IsType<System.Windows.Media.SolidColorBrush>(intervalBars[3].Stroke);
            Assert.NotEqual(interruptedStroke.Color, truncatedStroke.Color);
            Assert.Contains("Interrupted", (string)intervalBars[0].ToolTip);
            Assert.Contains("Horizon-truncated", (string)intervalBars[3].ToolTip);
        });
    }

    [Fact]
    public void ZoomAndFit_PreserveIntervalProportionsWithoutMutatingLanes()
    {
        RunInSta(() =>
        {
            GanttLaneData[] lanes =
            [
                new GanttLaneData(1,
                [
                    new GanttIntervalData(1, 1, 0, 4, null, false, false, false),
                    new GanttIntervalData(1, null, 4, 5, null, true, false, false),
                    new GanttIntervalData(1, 4, 5, 6, null, false, false, false)
                ]),
                new GanttLaneData(2,
                [
                    new GanttIntervalData(2, 2, 0, 3, null, false, false, false),
                    new GanttIntervalData(2, 3, 3, 5, null, false, false, false),
                    new GanttIntervalData(2, null, 5, 6, null, true, false, false)
                ])
            ];

            var control = new GanttChartControl
            {
                Width = 800,
                Height = 400,
                Horizon = 6,
                TimeUnit = "minutes",
                Lanes = lanes
            };

            control.Measure(new Size(800, 400));
            control.Arrange(new Rect(0, 0, 800, 400));
            control.UpdateLayout();

            var plot = (Canvas)control.FindName("Plot");
            var timelineScroller = (ScrollViewer)control.FindName("TimelineScroller");

            var zoomInButton = FindButtonByContent(control, "+");
            Assert.NotNull(zoomInButton);
            zoomInButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            zoomInButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            control.UpdateLayout();

            var zoomedBars = plot.Children
                .OfType<System.Windows.Shapes.Rectangle>()
                .Where(rect => rect.ToolTip is string)
                .ToArray();

            // Ratio of [0,4] to [5,6] must remain 4:1 regardless of zoom
            Assert.Equal(4.0, zoomedBars[0].Width / zoomedBars[2].Width, 3);
            Assert.Equal(6, control.Horizon);
            Assert.Equal(2, control.Lanes.Count);

            var fitButton = FindButtonByContent(control, "Fit");
            Assert.NotNull(fitButton);
            fitButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            control.UpdateLayout();

            Assert.Equal(0, timelineScroller.ScrollableWidth, 1);
            var fittedBars = plot.Children
                .OfType<System.Windows.Shapes.Rectangle>()
                .Where(rect => rect.ToolTip is string)
                .ToArray();
            Assert.Equal(4.0, fittedBars[0].Width / fittedBars[2].Width, 3);
        });
    }

    private static void RunInSta(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                exception = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            throw new AggregateException(exception);
        }
    }
}

