using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

internal sealed partial class VisualOptimizationPanel
{
    private sealed class Measurement
    {
        internal OptimizationMetrics Metrics;
        internal int SampleCount;
    }

    private WrapPanel chartCards;
    private Button earlierMeasurements;
    private Button laterMeasurements;
    private TextBlock chartNote;
    private Border performanceCard;
    private TextBlock comparisonNote;
    private Run comparisonArrow;
    private int firstVisibleMeasurement;

    private TextBlock BuildComparisonNote()
    {
        comparisonNote = Text(Local("Diferencias entre mediciones del equipo.", "Differences between system measurements."));
        comparisonNote.Foreground = Muted;
        comparisonNote.Margin = new Thickness(0, 4, 0, 0);
        comparisonNote.Visibility = Visibility.Collapsed;
        comparisonArrow = new Run("\u00A0\u00A0\u00A0\u2192");
        comparisonNote.Inlines.Add(comparisonArrow);
        return comparisonNote;
    }

    private void ShowComparisonNote()
    {
        if (comparisonNote.Visibility == Visibility.Visible)
            return;

        comparisonNote.Visibility = Visibility.Visible;
        var pulse = new ObjectAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(5),
            FillBehavior = FillBehavior.Stop
        };
        for (int i = 0; i < 10; i++)
            pulse.KeyFrames.Add(new DiscreteObjectKeyFrame(i % 2 == 0 ? FontWeights.Normal : FontWeights.Bold,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 500))));
        comparisonArrow.BeginAnimation(TextElement.FontWeightProperty, pulse);
    }

    private void BuildChartCarousel()
    {
        var heading = Text(Local("Resumen del análisis", "Analysis summary"));
        heading.FontWeight = FontWeights.SemiBold;
        heading.FontSize = 15;
        heading.Foreground = WinPreserveTheme.BlueInk;
        charts.Children.Add(heading);

        var summary = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        performanceCard = new Border
        {
            Width = 143, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(5, 0, 0, 4),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
            Visibility = Visibility.Collapsed
        };
        DockPanel.SetDock(performanceCard, Dock.Right);
        summary.Children.Add(performanceCard);
        var carousel = new DockPanel();
        earlierMeasurements = CarouselButton("‹", Local("Ver mediciones anteriores", "Show earlier measurements"), -1);
        laterMeasurements = CarouselButton("›", Local("Ver mediciones posteriores", "Show later measurements"), 1);
        carousel.Children.Add(earlierMeasurements);
        DockPanel.SetDock(laterMeasurements, Dock.Right);
        carousel.Children.Add(laterMeasurements);
        chartCards = new WrapPanel();
        Grid.SetIsSharedSizeScope(chartCards, true);
        chartCards.SizeChanged += delegate { SizeChartCards(); };
        carousel.Children.Add(chartCards);
        summary.Children.Add(carousel);
        charts.Children.Add(summary);
        charts.SizeChanged += delegate { SizePerformanceCard(); };
        chartNote = Text("");
        chartNote.Foreground = Muted;
        charts.Children.Add(chartNote);
    }

    private Button CarouselButton(string symbol, string label, int direction)
    {
        var button = new Button
        {
            Content = symbol, Width = 20, Height = 28, FontSize = 18, Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center, Background = Brushes.White, BorderBrush = Brushes.Gainsboro,
            ToolTip = label, Visibility = Visibility.Hidden
        };
        WinPreserveTheme.StyleButton(button);
        button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, label);
        button.Click += delegate
        {
            firstVisibleMeasurement = Math.Max(0, Math.Min(firstVisibleMeasurement + direction, measurements.Count - 2));
            DrawCharts();
        };
        return button;
    }

    private void DrawCharts()
    {
        if (chartCards == null)
            BuildChartCarousel();
        chartCards.Children.Clear();
        int end = Math.Min(firstVisibleMeasurement + 2, measurements.Count);
        for (int index = firstVisibleMeasurement; index < end; index++)
        {
            string title = index == 0 ? Local("Estado inicial", "Initial state") :
                string.Format(Local("Tras el cambio {0}", "After change {0}"), index);
            var reference = index == firstVisibleMeasurement ? null : measurements[index - 1].Metrics;
            chartCards.Children.Add(MetricCard(title, measurements[index], reference));
        }
        earlierMeasurements.Visibility = firstVisibleMeasurement > 0 ? Visibility.Visible : Visibility.Hidden;
        laterMeasurements.Visibility = end < measurements.Count ? Visibility.Visible : Visibility.Hidden;
        chartNote.Text = Local("Abre Configuración desde una fila para comparar.", "Open Settings from a row to compare.");
        chartNote.Visibility = measurements.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (measurements.Count >= 2)
            ShowComparisonNote();
        UpdatePerformanceCard(end);
        charts.Visibility = Visibility.Visible;
        SizeChartCards();
    }

    private void SizePerformanceCard()
    {
        performanceCard.Visibility = performanceCard.Child != null && charts.ActualWidth >= 535
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePerformanceCard(int end)
    {
        performanceCard.Child = null;
        if (end < 2 || !measurements[end - 1].Metrics.CpuPercent.HasValue ||
            !measurements[end - 2].Metrics.CpuPercent.HasValue)
        {
            SizePerformanceCard();
            return;
        }

        double previous = measurements[end - 2].Metrics.CpuPercent.Value;
        double current = measurements[end - 1].Metrics.CpuPercent.Value;
        double delta = Math.Round(current - previous, 1);
        Brush accent = delta < 0 ? Green : delta > 0 ? Copper : WinPreserveTheme.BlueInk;
        performanceCard.BorderBrush = delta < 0 ? WinPreserveTheme.Color("#CAE8D8") : WinPreserveTheme.Line;
        performanceCard.Background = delta < 0 ? WinPreserveTheme.Color("#EDF9F3") :
            delta > 0 ? CopperBackground : WinPreserveTheme.Surface;
        var content = new StackPanel();
        var title = Text(Local("Variación de CPU", "CPU change"));
        title.Foreground = accent;
        title.FontWeight = FontWeights.SemiBold;
        content.Children.Add(title);
        var value = Text(delta.ToString("+0.#;-0.#;0", CultureInfo.CurrentCulture) + " pp");
        value.Foreground = accent;
        value.FontWeight = FontWeights.Bold;
        value.FontSize = 23;
        content.Children.Add(value);
        var readings = Text(FormatMetric(previous, "%") + " → " + FormatMetric(current, "%"));
        readings.Foreground = accent;
        readings.FontSize = 11;
        content.Children.Add(readings);

        var recent = new List<double>();
        int start = Math.Max(0, end - 8);
        for (int index = start; index < end; index++)
        {
            double? reading = measurements[index].Metrics.CpuPercent;
            if (!reading.HasValue)
                recent.Clear();
            else
                recent.Add(reading.Value);
        }
        if (recent.Count >= 2)
        {
            double minimum = recent.Min();
            double range = Math.Max(1, recent.Max() - minimum);
            var plot = new Canvas
            {
                Width = 120, Height = 35, ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 0),
                ToolTip = Local("Uso de CPU en las últimas mediciones.", "CPU usage in recent measurements.")
            };
            var trend = new Polyline { Stroke = accent, StrokeThickness = 1.5 };
            for (int i = 0; i < recent.Count; i++)
                trend.Points.Add(new Point(1 + 118.0 * i / (recent.Count - 1), 29 - 24 * (recent[i] - minimum) / range));
            var area = new Polygon();
            area.Points.Add(new Point(1, 34));
            foreach (Point point in trend.Points) area.Points.Add(point);
            area.Points.Add(new Point(119, 34));
            Color tint = ((SolidColorBrush)accent).Color;
            area.Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(58, tint.R, tint.G, tint.B),
                System.Windows.Media.Color.FromArgb(0, tint.R, tint.G, tint.B), 90);
            plot.Children.Add(area);
            plot.Children.Add(trend);
            content.Children.Add(plot);
        }
        performanceCard.Child = content;
        SizePerformanceCard();
    }

    private void SizeChartCards()
    {
        if (chartCards == null || chartCards.ActualWidth <= 0)
            return;

        const double maximum = 330;
        const double spacing = 5;
        int columns = chartCards.Children.Count == 2 ? 2 : 1;
        double width = Math.Floor(Math.Min(maximum, chartCards.ActualWidth / columns - spacing));
        if (width <= 0)
            return;

        foreach (Border card in chartCards.Children)
        {
            card.Width = width;
            var content = (Grid)card.Child;
            var body = (DockPanel)content.Children[2];
            var gauge = (Grid)body.Children[0];
            gauge.Visibility = width < 152 ? Visibility.Collapsed : Visibility.Visible;
            gauge.LayoutTransform = width < 240 ? new ScaleTransform(.74, .74) : Transform.Identity;
        }
    }

    private Border MetricCard(string title, Measurement measurement, OptimizationMetrics reference)
    {
        var metrics = measurement.Metrics;
        int sampleCount = measurement.SampleCount;
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = "ChartTitle" });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = "ChartSampling" });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = "ChartMetrics" });
        var heading = Text(title);
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 0, 0, 2);
        content.Children.Add(heading);
        var sampling = Text(sampleCount < OptimizationMetrics.SampleSeconds
            ? string.Format(Local("Midiendo… {0}/{1} s", "Measuring… {0}/{1} s"), sampleCount, OptimizationMetrics.SampleSeconds)
            : string.Format(Local("Media de {0} s", "{0}-second average"), OptimizationMetrics.SampleSeconds));
        sampling.Foreground = Muted;
        Grid.SetRow(sampling, 1);
        content.Children.Add(sampling);

        var body = new DockPanel();
        var gauge = CpuGauge(metrics.CpuPercent, reference != null ? Green : WinPreserveTheme.Color("#E18A06"));
        gauge.Margin = new Thickness(0, 0, 7, 0);
        body.Children.Add(gauge);
        var values = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        values.Children.Add(MetricLine("CPU", metrics.CpuPercent, "%", reference == null ? null : metrics.CpuPercent - reference.CpuPercent, "pp"));
        values.Children.Add(MetricLine("RAM", metrics.RamPercent, "%", reference == null ? null : metrics.RamMb - reference.RamMb, "MiB"));
        values.Children.Add(MetricLine(Local("Disco", "Disk"), metrics.DiskMbPerSecond, "MB/s",
            reference == null ? null : metrics.DiskMbPerSecond - reference.DiskMbPerSecond, "MB/s"));
        values.Children.Add(MetricLine(Local("Red", "Network"), metrics.NetworkMbps, "Mbps",
            reference == null ? null : metrics.NetworkMbps - reference.NetworkMbps, "Mbps"));
        body.Children.Add(values);
        Grid.SetRow(body, 2);
        content.Children.Add(body);

        return new Border
        {
            Width = 210, Margin = new Thickness(0, 0, 5, 4), Padding = new Thickness(7),
            BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
            Background = WinPreserveTheme.Panel, Child = content
        };
    }

    private static TextBlock MetricLine(string name, double? value, string unit, double? delta, string deltaUnit)
    {
        string line = name + "  " + FormatMetric(value, unit);
        if (delta.HasValue)
        {
            double rounded = Math.Round(delta.Value, deltaUnit == "MiB" ? 0 : 1);
            line += "  (" + rounded.ToString("+0.#;-0.#;0", CultureInfo.CurrentCulture) + " " + deltaUnit + ")";
        }
        var text = Text(line);
        text.Margin = new Thickness(0, 2, 0, 2);
        return text;
    }

    private static string FormatMetric(double? value, string unit)
    {
        return value.HasValue ? value.Value.ToString("0.#", CultureInfo.CurrentCulture) + " " + unit : "—";
    }

    private static Grid CpuGauge(double? value, Brush accent)
    {
        var gauge = new Grid { Width = 92, Height = 92 };
        gauge.Children.Add(new Ellipse { Stroke = Brushes.Gainsboro, StrokeThickness = 8 });
        if (value.HasValue && value.Value >= 100)
            gauge.Children.Add(new Ellipse { Stroke = accent, StrokeThickness = 8 });
        else if (value.HasValue && value.Value > 0)
        {
            double angle = value.Value / 100 * 2 * Math.PI;
            var end = new Point(46 + 42 * Math.Sin(angle), 46 - 42 * Math.Cos(angle));
            var arc = new PathFigure { StartPoint = new Point(46, 4) };
            arc.Segments.Add(new ArcSegment(end, new Size(42, 42), 0, value.Value > 50, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(arc);
            gauge.Children.Add(new Path { Data = geometry, Stroke = accent, StrokeThickness = 8 });
        }
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        center.Children.Add(new TextBlock { Text = "CPU", HorizontalAlignment = HorizontalAlignment.Center, Foreground = Muted });
        center.Children.Add(new TextBlock { Text = FormatMetric(value, "%"), FontSize = 19, FontWeight = FontWeights.SemiBold });
        gauge.Children.Add(center);
        AutomationProperties.SetName(gauge, "CPU " + FormatMetric(value, "%"));
        return gauge;
    }
}
