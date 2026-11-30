using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal static class WinPreserveTheme
{
    internal static readonly Brush Ink = Color("#10243E");
    internal static readonly Brush Muted = Color("#4E6077");
    internal static readonly Brush Navy = Color("#003B5D");
    internal static readonly Brush DeepNavy = Color("#002E4A");
    internal static readonly Brush Blue = Color("#075BC8");
    internal static readonly Brush BlueInk = Color("#06459B");
    internal static readonly Brush Selected = Color("#D5E8FF");
    internal static readonly Brush Panel = Color("#F5F9FD");
    internal static readonly Brush Surface = Color("#EDF3FA");
    internal static readonly Brush Line = Color("#D8E3EF");
    internal static readonly Brush TableHeader = Color("#E5EDF7");

    internal static Brush Color(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    internal static void StyleButton(Button button, bool primary = false)
    {
        button.Foreground = primary ? Brushes.White : Ink;
        button.Background = primary ? Blue : Surface;
        button.BorderBrush = primary ? Blue : Line;
        button.BorderThickness = new Thickness(1);
        button.Padding = primary ? new Thickness(12, 6, 12, 6) : new Thickness(8, 3, 8, 3);
        button.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal;
        button.Template = RoundedTemplate(typeof(Button), 5, false);
    }

    internal static void HighlightRowButton(Button button, bool blue = false)
    {
        button.Background = new LinearGradientBrush(
            ((SolidColorBrush)Color(blue ? "#E5F2FF" : "#F9FBFE")).Color,
            ((SolidColorBrush)Color(blue ? "#B6D8FF" : "#DEE7F1")).Color,
            90);
        button.BorderBrush = Color(blue ? "#86B9F2" : "#AEBFD2");
        button.Foreground = blue ? BlueInk : Ink;
        button.FontWeight = FontWeights.SemiBold;
        button.Template = RoundedTemplate(typeof(Button), 5, false, .7);
    }

    internal static void StyleTabs(TabControl tabs)
    {
        tabs.Background = Panel;
        tabs.BorderBrush = Line;
        tabs.BorderThickness = new Thickness(0);
        var items = new Style(typeof(TabItem));
        items.Setters.Add(new Setter(Control.TemplateProperty, RoundedTemplate(typeof(TabItem), 5, true)));
        items.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 4, 14, 4)));
        items.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        items.Setters.Add(new Setter(Control.BackgroundProperty, Surface));
        items.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
        items.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        items.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 5, 4)));
        tabs.ItemContainerStyle = items;
    }

    private static ControlTemplate RoundedTemplate(System.Type type, double radius, bool tab, double disabledOpacity = .48)
    {
        var border = new FrameworkElementFactory(typeof(Border), "Chrome");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        if (tab) content.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        border.AppendChild(content);
        var template = new ControlTemplate(type) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .84, "Chrome"));
        template.Triggers.Add(hover);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderBrushProperty, Blue, "Chrome"));
        template.Triggers.Add(focus);
        if (tab)
        {
            var selected = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, Selected, "Chrome"));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, BlueInk));
            selected.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            template.Triggers.Add(selected);
        }
        else
        {
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, disabledOpacity, "Chrome"));
            template.Triggers.Add(disabled);
        }
        return template;
    }
}
