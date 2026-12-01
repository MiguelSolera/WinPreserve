using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class ReportWindow : Window
{
    private static readonly Brush Navy = Brushes.MidnightBlue;
    private static readonly Brush Muted = Brushes.DimGray;
    private static readonly Brush Line = Brushes.Gainsboro;
    private ContentControl body;
    private Button info;
    private TabControl dashboard;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0)
        {
            OptimizationConsole.Run(args);
            return;
        }
        new Application().Run(new ReportWindow());
    }

    public ReportWindow()
    {
        Title = "WinPreserve";
        Width = 790;
        Height = 620;
        MinWidth = 440;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");
        Background = Brushes.WhiteSmoke;
        BuildPage(false);
        Activated += delegate
        {
            var optimization = dashboard.SelectedContent as OptimizationPanel;
            if (optimization != null && body.Content == dashboard)
                optimization.Refresh();
        };
        PreviewKeyDown += delegate(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape && body.Content != dashboard)
            {
                CloseAbout();
                args.Handled = true;
            }
        };
    }

    private void BuildPage(bool showAbout, bool focusLanguage = false)
    {
        int selectedTab = dashboard == null ? 0 : dashboard.SelectedIndex;
        int build;
        string windows = Scan.WindowsLabel(out build);
        var page = new StackPanel();
        body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        info = Button("ⓘ");
        var languageControls = LanguageControls();
        page.Children.Add(languageControls);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var version = Text(windows, 14, Navy);
        version.VerticalAlignment = VerticalAlignment.Center;
        version.Margin = new Thickness(0, 0, 10, 0);
        controls.Children.Add(version);
        AutomationProperties.SetName(info, Strings.Get("Acerca de WinPreserve"));
        info.Click += delegate
        {
            if (body.Content == dashboard)
                ShowAbout();
            else
                CloseAbout();
        };
        controls.Children.Add(info);
        DockPanel.SetDock(controls, Dock.Right);
        header.Children.Add(controls);
        header.Children.Add(IconRow("\uEA18", Text("WinPreserve", 26, Brushes.Black, true),
            Text(Strings.Get("Tu ordenador. Tus recursos. Tu privacidad."), 14, Muted)));
        page.Children.Add(header);

        dashboard = new TabControl();
        dashboard.Items.Add(new TabItem
        {
            Header = Strings.Get("Funcionalidades"),
            Content = BuildDashboard(build, new IFeatureModule[] { new WordPadModule() })
        });
        dashboard.Items.Add(new TabItem
        {
            Header = Strings.Get("Optimización"),
            Content = new OptimizationPanel(build)
        });
        dashboard.SelectedIndex = selectedTab;
        body.Content = dashboard;
        page.Children.Add(body);
        Content = new ScrollViewer
        {
            Padding = new Thickness(12),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = Card(page)
        };
        if (showAbout)
            ShowAbout();
        if (focusLanguage)
            languageControls.Children[0].Focus();
    }

    private StackPanel LanguageControls()
    {
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 0, 9)
        };
        var languages = new ComboBox
        {
            MinWidth = 100,
            ItemsSource = new[] { "Español", "English" },
            SelectedIndex = Strings.Language == "es" ? 0 : 1
        };
        AutomationProperties.SetName(languages, Strings.Get("Idioma de WinPreserve"));
        languages.SelectionChanged += delegate
        {
            Strings.Language = languages.SelectedIndex == 0 ? "es" : "en";
            BuildPage(body.Content != dashboard, true);
        };
        controls.Children.Add(languages);
        controls.Children.Add(RegionFlag.Create(RegionInfo.CurrentRegion));
        return controls;
    }

    private StackPanel BuildDashboard(int build, IFeatureModule[] modules)
    {
        var results = modules.Select(module => new { Module = module, State = module.Detect(build) }).ToArray();
        var page = new StackPanel();
        page.Children.Add(Divider());
        var metrics = new UniformGrid { Columns = 3, Margin = new Thickness(0, 18, 0, 18) };
        AddMetric(metrics, Strings.Get("Amenazadas"), results.Count(item => item.State == FeatureState.Threatened), Brushes.SaddleBrown);
        AddMetric(metrics, Strings.Get("Eliminadas"), results.Count(item => item.State == FeatureState.Removed), Brushes.Firebrick);
        AddMetric(metrics, Strings.Get("Con solución"), results.Count(item => !string.IsNullOrEmpty(item.Module.ActionLabel)), Brushes.DarkGreen);
        page.Children.Add(metrics);
        page.Children.Add(Divider());

        foreach (var item in results)
        {
            var row = new DockPanel { Margin = new Thickness(0, 19, 0, 19) };
            if (!string.IsNullOrEmpty(item.Module.ActionLabel))
            {
                var action = Button(item.Module.ActionLabel);
                action.Margin = new Thickness(8, 0, 0, 0);
                action.VerticalAlignment = VerticalAlignment.Center;
                action.Click += delegate { item.Module.Open(this); };
                DockPanel.SetDock(action, Dock.Right);
                row.Children.Add(action);
            }
            var details = IconRow("\uE8A5", Text(item.Module.Name, 17, Brushes.Black, true),
                Text(item.Module.Description, 14, Muted));
            var color = item.State == FeatureState.Removed ? Brushes.Firebrick :
                item.State == FeatureState.Threatened ? Brushes.SaddleBrown : Muted;
            details.Children.Add(DockedStatus(item.Module.DescribeState(item.State), color));
            row.Children.Add(details);
            page.Children.Add(row);
            page.Children.Add(Divider());
        }

        var footer = Text(Strings.Get("Código abierto · impulsado por la comunidad"), 14, Muted);
        footer.Margin = new Thickness(0, 16, 0, 0);
        page.Children.Add(footer);
        return page;
    }

    private void ShowAbout()
    {
        var page = new StackPanel();
        var heading = new DockPanel();
        var dismiss = Button("×");
        AutomationProperties.SetName(dismiss, Strings.Get("Cerrar información"));
        dismiss.Click += delegate { CloseAbout(); };
        DockPanel.SetDock(dismiss, Dock.Right);
        heading.Children.Add(dismiss);
        heading.Children.Add(Text(Strings.Get("Acerca de WinPreserve"), 20, Brushes.Black, true));
        page.Children.Add(heading);

        var intro = Text(Strings.Get("WinPreserve es un proyecto de código abierto para conservar funcionalidades que Windows retira."), 16, Brushes.Black);
        intro.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(intro);
        AddPrinciple(page, "\uE721", Strings.Get("Detectar"), Strings.Get("Identificar funcionalidades amenazadas."));
        AddPrinciple(page, "\uEA18", Strings.Get("Preservar"), Strings.Get("Conservar las que puedan mantenerse legal y técnicamente."));
        AddPrinciple(page, "\uE777", Strings.Get("Restaurar"), Strings.Get("Recuperar funcionalidades sin comprometer la seguridad del sistema."));
        AddPrinciple(page, "\uE8AB", Strings.Get("Sustituir"), Strings.Get("Ofrecer alternativas de código abierto."));
        var divider = Divider();
        divider.Margin = new Thickness(0, 16, 0, 12);
        page.Children.Add(divider);
        page.Children.Add(Text(Strings.Get("La evolución de Windows no debería implicar una pérdida de funcionalidad."), 16, Navy, true));
        var close = Button(Strings.Get("Cerrar"));
        close.Margin = new Thickness(0, 12, 0, 0);
        close.Click += delegate { CloseAbout(); };
        page.Children.Add(close);
        body.Content = Card(page);
        dismiss.Focus();
    }

    private void CloseAbout()
    {
        body.Content = dashboard;
        info.Focus();
    }

    private static TextBlock DockedStatus(string value, Brush color)
    {
        var status = Text(value, 14, color);
        status.Margin = new Thickness(32, 4, 0, 0);
        return status;
    }

    private static void AddMetric(Panel panel, string label, int count, Brush color)
    {
        var metric = new StackPanel();
        metric.Children.Add(Text(count.ToString(), 25, color, true));
        metric.Children.Add(Text(label, 14, Muted));
        panel.Children.Add(metric);
    }

    private static void AddPrinciple(Panel panel, string icon, string title, string description)
    {
        var row = IconRow(icon, Text(title, 16, Brushes.Black, true), Text(description, 15, Brushes.Black));
        row.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(row);
    }

    private static StackPanel IconRow(string glyph, params TextBlock[] lines)
    {
        var list = new StackPanel();
        var row = new DockPanel();
        var icon = Text(glyph, 20, Navy);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.Width = 32;
        icon.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(icon);
        var copy = new StackPanel();
        foreach (var line in lines)
            copy.Children.Add(line);
        row.Children.Add(copy);
        list.Children.Add(row);
        return list;
    }

    private static Button Button(string label)
    {
        return new Button
        {
            Content = label, Foreground = Navy, Background = Brushes.White,
            BorderBrush = Line, Padding = new Thickness(10, 5, 10, 5), FontSize = 14
        };
    }

    private static Border Card(UIElement child)
    {
        return new Border
        {
            Child = child, Padding = new Thickness(16), Background = Brushes.White,
            BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13)
        };
    }

    private static Border Divider()
    {
        return new Border { Height = 1, Background = Line };
    }

    private static TextBlock Text(string value, double size, Brush color, bool bold = false)
    {
        return new TextBlock
        {
            Text = value, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
    }
}
