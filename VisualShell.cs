using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

internal sealed class ReportWindow : Window
{
    private static readonly Brush Navy = Brushes.MidnightBlue;
    private static readonly Brush Muted = Brushes.DimGray;
    private static readonly Brush Line = Brushes.Gainsboro;
    private ContentControl body;
    private Grid shell;
    private Button info;
    private TabControl dashboard;
    private readonly DispatcherTimer newsTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
    private readonly FeatureNews news;
    private TextBlock newsStatus;
    private FeatureNews.Result latestNews;
    private DateTime lastCheck;
    private bool checkingNews;
    private bool closed;

    [STAThread]
    private static void Main()
    {
        new Application().Run(new ReportWindow());
    }

    public ReportWindow()
    {
        Title = "WinPreserve";
        Width = 990;
        Height = 620;
        MinWidth = 440;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");
        Background = WinPreserveTheme.Surface;
        news = new FeatureNews(new HttpClientHandler { AllowAutoRedirect = false },
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinPreserve", "microsoft-feature-news.json"));
        BuildPage(false);
        newsTimer.Tick += CheckFeatureNews;
        Loaded += delegate
        {
            newsTimer.Start();
            CheckFeatureNews(null, EventArgs.Empty);
        };
        Closed += delegate
        {
            closed = true;
            newsTimer.Stop();
            news.Dispose();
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
        int build;
        string windows = Scan.WindowsLabel(out build);
        info = Button("ⓘ");
        var languageControls = LanguageControls();
        var header = new Grid { Margin = new Thickness(0, 0, 0, 13) };
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var version = Text(windows, 12, Brushes.White);
        version.VerticalAlignment = VerticalAlignment.Center;
        version.Margin = new Thickness(10, 0, 8, 0);
        controls.Children.Add(languageControls);
        controls.Children.Add(version);
        WinPreserveTheme.StyleButton(info);
        info.Background = WinPreserveTheme.DeepNavy;
        info.Foreground = Brushes.White;
        info.BorderBrush = WinPreserveTheme.Color("#50758B");
        AutomationProperties.SetName(info, Strings.Get("Acerca de WinPreserve"));
        info.Click += delegate
        {
            if (body.Content == dashboard)
                ShowAbout();
            else
                CloseAbout();
        };
        controls.Children.Add(info);
        Grid.SetColumn(controls, 1);
        header.Children.Add(controls);
        var brand = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(HeaderIcon("\uEA18", "WinPreserve", Brushes.White, 24));
        var tagline = Text(Strings.Get("Tu ordenador. Tus recursos. Tu privacidad."), 12, WinPreserveTheme.Color("#DFEFFF"));
        tagline.Margin = new Thickness(8, 0, 8, 0);
        tagline.VerticalAlignment = VerticalAlignment.Center;
        brand.Children.Add(tagline);
        header.Children.Add(brand);
        header.SizeChanged += delegate
        {
            bool compact = header.ActualWidth < 650;
            Grid.SetRow(controls, compact ? 1 : 0);
            Grid.SetColumn(controls, compact ? 0 : 1);
            Grid.SetColumnSpan(controls, compact ? 2 : 1);
            Grid.SetColumnSpan(brand, compact ? 2 : 1);
            controls.Margin = new Thickness(0, compact ? 4 : 0, 0, 0);
        };
        var headerFrame = new Border
        {
            Child = header, Padding = new Thickness(16, 8, 14, 0),
            CornerRadius = new CornerRadius(11, 11, 0, 0),
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#064665"),
                (Color)ColorConverter.ConvertFromString("#002D49"), 0)
        };

        var features = new ScrollViewer { Content = BuildFeatures(build), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (shell == null)
        {
            shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            dashboard = new TabControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            WinPreserveTheme.StyleTabs(dashboard);
            dashboard.Items.Add(new TabItem
            {
                Content = features, VerticalContentAlignment = VerticalAlignment.Stretch
            });
            dashboard.Items.Add(new TabItem
            {
                Content = new VisualOptimizationPanel(build), VerticalContentAlignment = VerticalAlignment.Stretch
            });
            dashboard.SelectedIndex = 0;
            body = new ContentControl
            {
                Content = dashboard, Margin = new Thickness(8, 6, 8, 7),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
            };
            Grid.SetRow(body, 1);
            shell.Children.Add(headerFrame);
            shell.Children.Add(body);
            var frame = Card(shell);
            frame.Margin = new Thickness(8);
            frame.Padding = new Thickness(0);
            frame.Background = WinPreserveTheme.Panel;
            Content = frame;
        }
        else
        {
            shell.Children.RemoveAt(0);
            shell.Children.Insert(0, headerFrame);
            ((TabItem)dashboard.Items[0]).Content = features;
            ((VisualOptimizationPanel)((TabItem)dashboard.Items[1]).Content).Relocalize();
        }
        ((TabItem)dashboard.Items[0]).Header = HeaderIcon("\uE80A", Strings.Get("Funcionalidades"), WinPreserveTheme.BlueInk, 12);
        ((TabItem)dashboard.Items[1]).Header = HeaderIcon("\uE713", Strings.Get("Optimización"), WinPreserveTheme.BlueInk, 12);
        if (showAbout)
            ShowAbout();
        if (focusLanguage)
            languageControls.Children[0].Focus();
    }

    private static StackPanel HeaderIcon(string symbol, string title, Brush color, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var icon = Text(symbol, size + 2, color);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 7, 0);
        row.Children.Add(icon);
        row.Children.Add(Text(title, size, color, true));
        return row;
    }

    private StackPanel LanguageControls()
    {
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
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
            if (languages.SelectedIndex < 0) return;
            string language = languages.SelectedIndex == 0 ? "es" : "en";
            if (language == Strings.Language) return;
            Strings.Language = language;
            BuildPage(body.Content != dashboard, true);
        };
        controls.Children.Add(languages);
        controls.Children.Add(RegionFlag.Create(Strings.Language));
        return controls;
    }

    private Border BuildFeatures(int build)
    {
        var module = new WordPadModule();
        var state = module.Detect(build);
        newsStatus = Text("", 13, WinPreserveTheme.Muted);
        var sources = new WrapPanel { Margin = new Thickness(0, 11, 0, 0) };
        AddSource(sources, "Funciones en desuso", FeatureNews.DeprecatedUrl);
        AddSource(sources, "Funciones retiradas", FeatureNews.RemovedUrl);
        var page = BuildFeaturesView(module, state, () => module.Open(this), newsStatus, sources);
        UpdateNewsStatus();
        return page;
    }

    internal static Border BuildFeaturesView(WordPadModule module, FeatureState state, Action openOptions,
        TextBlock status, WrapPanel sources)
    {
        var page = new StackPanel();
        page.Children.Add(Text(Strings.Get("Funcionalidades"), 24, Navy, true));
        var metrics = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = 3, Margin = new Thickness(0, 14, 0, 14)
        };
        metrics.SizeChanged += delegate { metrics.Columns = metrics.ActualWidth < 540 ? 1 : 3; };
        metrics.Children.Add(FeatureMetric("\uEA18", Strings.Get("Amenazadas"),
            state == FeatureState.Threatened ? "1" : "0", "#A6530D", "#FFE9C8", "#FBF5EC", "#EFE1CE"));
        metrics.Children.Add(FeatureMetric("\uE74D", Strings.Get("Eliminadas"),
            state == FeatureState.Removed ? "1" : "0", "#A62931", "#F8DDE1", "#FCF2F5", "#EEDFE6"));
        metrics.Children.Add(FeatureMetric("\uE73E", Strings.Get("Con solución"),
            state == FeatureState.Unknown ? "0" : "1", "#186537", "#D8F0E1", "#EDF8F4", "#D5E9DF"));
        page.Children.Add(metrics);
        if (state != FeatureState.Unknown)
        {
            var row = new DockPanel();
            var options = Button(Strings.Get(module.ActionLabel));
            WinPreserveTheme.StyleButton(options);
            WinPreserveTheme.HighlightRowButton(options, blue: true);
            options.Padding = new Thickness(17, 5, 17, 5);
            options.VerticalAlignment = VerticalAlignment.Center;
            options.Margin = new Thickness(8, 0, 0, 0);
            options.Click += delegate { openOptions(); };
            DockPanel.SetDock(options, Dock.Right);
            row.Children.Add(options);

            var moduleIcon = FeatureIcon("\uE8A5", WinPreserveTheme.BlueInk,
                WinPreserveTheme.TableHeader, 52, 30);
            moduleIcon.Margin = new Thickness(0, 0, 14, 0);
            row.Children.Add(moduleIcon);
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(Text(module.Name, 16, WinPreserveTheme.Ink, true));
            lines.Children.Add(Text(module.Description, 13, WinPreserveTheme.Muted));
            lines.Children.Add(Text(module.DescribeState(state), 13, WinPreserveTheme.BlueInk));
            row.Children.Add(new Border
            {
                Child = lines, BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(13, 0, 0, 0)
            });

            var moduleCard = FeatureCard(row, WinPreserveTheme.Panel, WinPreserveTheme.Line, 14);
            moduleCard.Margin = new Thickness(0, 0, 0, 18);
            page.Children.Add(moduleCard);
        }

        var news = new StackPanel();
        var heading = Text(Strings.Get("Novedades de Microsoft"), 20, Navy, true);
        heading.Margin = new Thickness(0, 0, 0, 4);
        news.Children.Add(heading);
        news.Children.Add(status);
        news.Children.Add(sources);
        page.Children.Add(FeatureCard(news, WinPreserveTheme.Panel, WinPreserveTheme.Line, 16));

        var result = FeatureCard(page, WinPreserveTheme.Surface, WinPreserveTheme.Line, 16);
        result.Margin = new Thickness(0, 4, 0, 0);
        return result;
    }

    private static Border FeatureMetric(string icon, string label, string value, string ink, string tile,
        string background, string outline)
    {
        Brush color = WinPreserveTheme.Color(ink);
        var row = new DockPanel();
        var symbol = FeatureIcon(icon, color, WinPreserveTheme.Color(tile), 45, 23);
        symbol.Margin = new Thickness(0, 0, 14, 0);
        row.Children.Add(symbol);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Text(label, 13, WinPreserveTheme.Ink, true));
        copy.Children.Add(Text(value, 29, color, true));
        row.Children.Add(copy);
        var card = FeatureCard(row, WinPreserveTheme.Color(background), WinPreserveTheme.Color(outline), 12);
        card.Margin = new Thickness(0, 0, 8, 7);
        return card;
    }

    private static Border FeatureIcon(string glyph, Brush foreground, Brush background, double size, double fontSize)
    {
        var icon = Text(glyph, fontSize, foreground);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Child = icon, Width = size, Height = size, Background = background,
            CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Border FeatureCard(UIElement content, Brush background, Brush outline, double padding)
    {
        return new Border
        {
            Child = content, Background = background, BorderBrush = outline, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(padding)
        };
    }

    private async void CheckFeatureNews(object sender, EventArgs args)
    {
        if (closed || checkingNews)
            return;
        checkingNews = true;
        UpdateNewsStatus();
        try { latestNews = await news.CheckAsync(); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            latestNews = new FeatureNews.Result();
        }
        finally
        {
            checkingNews = false;
            if (!closed)
            {
                lastCheck = DateTime.Now;
                UpdateNewsStatus();
            }
        }
    }

    private void UpdateNewsStatus()
    {
        if (checkingNews || latestNews == null)
        {
            newsStatus.Text = Strings.Get("Comprobando fuentes oficiales…");
            return;
        }
        var culture = CultureInfo.GetCultureInfo(Strings.Language);
        string state = Strings.Get(latestNews.Successful == 0 ? "No se pudieron consultar las fuentes oficiales." :
            latestNews.Successful == 1 ? "Solo se pudo consultar una de las dos fuentes oficiales." : "Fuentes oficiales comprobadas.");
        newsStatus.Text = state + " " + string.Format(culture, Strings.Get("Última revisión: {0:t}."), lastCheck);
        if (latestNews.LastChange.HasValue)
            newsStatus.Text += Environment.NewLine + string.Format(culture,
                Strings.Get("Cambio en la documentación detectado el {0:g}. Consulta las fuentes para ver qué cambió."),
                latestNews.LastChange.Value.ToLocalTime());
    }

    private void AddSource(Panel panel, string caption, string url)
    {
        var button = Button(Strings.Get(caption));
        WinPreserveTheme.StyleButton(button);
        WinPreserveTheme.HighlightRowButton(button);
        button.Foreground = WinPreserveTheme.BlueInk;
        button.Padding = new Thickness(14, 5, 14, 5);
        button.Margin = new Thickness(0, 0, 8, 6);
        button.Click += delegate
        {
            try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } }
            catch (System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, Strings.Get("No se pudo abrir el navegador."), Title);
            }
        };
        panel.Children.Add(button);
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

        var intro = Text(Strings.Get("Funcionalidades consulta las fuentes de Microsoft mientras la aplicación está abierta."), 16, Muted);
        intro.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(intro);
        var close = Button(Strings.Get("Cerrar"));
        close.Margin = new Thickness(0, 12, 0, 0);
        close.Click += delegate { CloseAbout(); };
        page.Children.Add(close);
        body.Content = new ScrollViewer { Content = Card(page), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        dismiss.Focus();
    }

    private void CloseAbout()
    {
        body.Content = dashboard;
        info.Focus();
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

    private static TextBlock Text(string value, double size, Brush color, bool bold = false)
    {
        return new TextBlock
        {
            Text = value, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
    }
}
