using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

internal static class RegionFlag
{
    public static FrameworkElement Create(RegionInfo region)
    {
        string code = region.TwoLetterISORegionName;
        var canvas = new Canvas { Width = 24, Height = 16, ClipToBounds = true };
        FrameworkElement flag = canvas;
        switch (code)
        {
            case "BE": Stripes(canvas, true, "#171717", "#FDDA24", "#EF3340"); break;
            case "FR": Stripes(canvas, true, "#0055A4", "#FFFFFF", "#EF4135"); break;
            case "IT": Stripes(canvas, true, "#009246", "#FFFFFF", "#CE2B37"); break;
            case "IE": Stripes(canvas, true, "#169B62", "#FFFFFF", "#FF883E"); break;
            case "DE": Stripes(canvas, false, "#171717", "#DD0000", "#FFCE00"); break;
            case "NL": Stripes(canvas, false, "#AE1C28", "#FFFFFF", "#21468B"); break;
            case "ES":
                Block(canvas, "#AA151B", 0, 0, 24, 16);
                Block(canvas, "#F1BF00", 0, 4, 24, 8);
                break;
            case "GB":
                Block(canvas, "#012169", 0, 0, 24, 16);
                Diagonals(canvas, Brushes.White, 4);
                Diagonals(canvas, Brushes.Crimson, 1.4);
                Block(canvas, "#FFFFFF", 9, 0, 6, 16);
                Block(canvas, "#FFFFFF", 0, 5, 24, 6);
                Block(canvas, "#C8102E", 10.5, 0, 3, 16);
                Block(canvas, "#C8102E", 0, 6.5, 24, 3);
                break;
            case "US":
                for (int i = 0; i < 13; i++)
                    Block(canvas, i % 2 == 0 ? "#B31942" : "#FFFFFF", 0, i * 16.0 / 13, 24, 16.0 / 13);
                Block(canvas, "#0A3161", 0, 0, 10, 16.0 * 7 / 13);
                for (int row = 0; row < 5; row++)
                    for (int column = 0; column < 6; column++)
                        Block(canvas, "#FFFFFF", .65 + column * 1.55, .65 + row * 1.55, .55, .55);
                break;
            default:
                flag = new TextBlock { Text = code, FontWeight = FontWeights.SemiBold, Foreground = Brushes.MidnightBlue };
                break;
        }

        var badge = new Border
        {
            Child = flag,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            BorderBrush = Brushes.Gainsboro,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(2),
            ToolTip = string.Format(Strings.Get("Región del sistema: {0}"), Strings.Language == "en" ? region.EnglishName : region.NativeName)
        };
        AutomationProperties.SetName(badge, (string)badge.ToolTip);
        return badge;
    }

    private static void Stripes(Canvas canvas, bool vertical, params string[] colors)
    {
        for (int i = 0; i < colors.Length; i++)
        {
            double width = vertical ? canvas.Width / colors.Length : canvas.Width;
            double height = vertical ? canvas.Height : canvas.Height / colors.Length;
            Block(canvas, colors[i], vertical ? i * width : 0, vertical ? 0 : i * height, width, height);
        }
    }

    private static void Diagonals(Canvas canvas, Brush brush, double width)
    {
        canvas.Children.Add(new Line { X2 = 24, Y2 = 16, Stroke = brush, StrokeThickness = width });
        canvas.Children.Add(new Line { X1 = 24, Y2 = 16, Stroke = brush, StrokeThickness = width });
    }

    private static void Block(Canvas canvas, string color, double x, double y, double width, double height)
    {
        var block = new Rectangle
        {
            Width = width, Height = height, Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color))
        };
        Canvas.SetLeft(block, x);
        Canvas.SetTop(block, y);
        canvas.Children.Add(block);
    }
}
