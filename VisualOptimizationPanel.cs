using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

internal sealed partial class VisualOptimizationPanel : Grid
{
    private static readonly Brush Green = Color("#25643D");
    private static readonly Brush Copper = Color("#8A461F");
    private static readonly Brush GreenBackground = Color("#E6F3EA");
    private static readonly Brush CopperBackground = Color("#F8EDE4");
    private static readonly Brush Muted = WinPreserveTheme.Muted;
    private readonly TabControl tabs = new TabControl
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private readonly StackPanel charts = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 5) };
    private readonly StackPanel essentialRows = new StackPanel();
    private readonly StackPanel advancedRows = new StackPanel();
    private DockPanel essentialTable;
    private DockPanel advancedTable;
    private bool compactRows;
    private readonly TextBlock analysisComplete;
    private readonly TextBlock analysisStatus;
    private readonly Button analyze;
    private readonly int windowsBuild;
    private readonly Action<string> openSettings;
    private readonly OptimizationAnalysis.ReadValue readValue;
    private readonly OptimizationAnalysis.ReadSubkeys readSubkeys;
    private readonly Func<Action<OptimizationMetrics>, Task> sampleMetrics;
    private readonly Func<OptimizationAnalysis.Result> readTipsOnScreen;
    private readonly Dictionary<string, OptimizationAnalysis.Result> lastResolvedResults =
        new Dictionary<string, OptimizationAnalysis.Result>();
    private readonly Dictionary<string, int> lastSubsettings = new Dictionary<string, int>();
    private readonly List<Measurement> measurements = new List<Measurement>();
    private int progressVersion;
    private int measuredProgressVersion;
    private bool measuring;
    private Dictionary<string, OptimizationAnalysis.Result> observations;
    private Window hostWindow;
    private readonly DispatcherTimer settingsPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    private SettingsVisit settingsVisit;
    private bool readingTipsDuringVisit;
    private Dictionary<string, string> lastMicrophonePermissions;

    private sealed class SettingsVisit
    {
        internal Dictionary<string, OptimizationAnalysis.Result> Before;
        internal Dictionary<string, int> SubsettingsBefore;
        internal Dictionary<string, string> MicrophoneBefore;
        internal OptimizationAnalysis.Result? FirstTipsOnScreen;
        internal OptimizationAnalysis.Result? LastTipsOnScreen;
        internal DateTime ScreenPollingEnds;
        internal bool Returning;
    }
    private OptimizationAnalysis.Result? lastTipsRegistryState;
    private OptimizationAnalysis.Result? lastTipsScreenState;

    public VisualOptimizationPanel(int windowsBuild)
        : this(windowsBuild, OpenSettings, OptimizationAnalysis.ReadRegistryValue, OptimizationMetrics.Sample)
    {
    }

    internal VisualOptimizationPanel(int windowsBuild, Action<string> openSettings,
        OptimizationAnalysis.ReadValue readValue, Func<Action<OptimizationMetrics>, Task> sampleMetrics,
        Func<OptimizationAnalysis.Result> readTipsOnScreen = null, OptimizationAnalysis.ReadSubkeys readSubkeys = null)
    {
        this.windowsBuild = windowsBuild;
        this.openSettings = openSettings;
        this.readValue = readValue;
        this.readSubkeys = readSubkeys ?? OptimizationAnalysis.ReadRegistrySubkeys;
        this.sampleMetrics = sampleMetrics;
        this.readTipsOnScreen = readTipsOnScreen ?? OptimizationScreenReader.ObserveTipsOnScreen;
        Margin = new Thickness(12, 6, 12, 8);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 250 });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var introduction = new StackPanel { Margin = new Thickness(0, 1, 10, 0) };
        header.Children.Add(introduction);
        Grid.SetColumn(charts, 1);
        header.Children.Add(charts);
        var fixedHeader = new ScrollViewer
        {
            Content = new Border
            {
                Child = header, BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(1),
                Background = WinPreserveTheme.Panel, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 7)
            },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        SizeChanged += delegate
        {
            fixedHeader.MaxHeight = Math.Max(0, ActualHeight - 85);
            bool compact = ActualWidth < 740;
            if (compact != compactRows)
            {
                compactRows = compact;
                RefreshRows();
            }
        };
        Children.Add(fixedHeader);

        var title = Text(Strings.Get("Optimización del sistema"));
        title.FontSize = 20;
        title.FontWeight = FontWeights.SemiBold;
        introduction.Children.Add(title);
        var explanation = Text(Local("Análisis de solo lectura. Mide el estado actual del equipo.",
            "Read-only analysis. Measures current system activity."));
        explanation.FontSize = 11;
        explanation.Foreground = Muted;
        explanation.Margin = new Thickness(0, 3, 0, 5);
        introduction.Children.Add(explanation);

        analyze = Button("▶  " + Strings.Get("Analizar equipo"));
        WinPreserveTheme.StyleButton(analyze, primary: true);
        analyze.HorizontalAlignment = HorizontalAlignment.Left;
        analyze.Click += async delegate { await Analyze(); };
        introduction.Children.Add(analyze);
        analysisComplete = Text(Local("✓  Análisis completado.", "✓  Analysis complete."));
        analysisComplete.FontWeight = FontWeights.SemiBold;
        analysisComplete.Foreground = Green;
        analysisComplete.Margin = new Thickness(0, 7, 0, 0);
        analysisComplete.Visibility = Visibility.Collapsed;
        introduction.Children.Add(analysisComplete);
        analysisStatus = Text(Strings.Get("Análisis sin iniciar"));
        analysisStatus.FontSize = 11;
        analysisStatus.Margin = new Thickness(0, 3, 0, 0);
        introduction.Children.Add(analysisStatus);
        introduction.Children.Add(BuildComparisonNote());

        WinPreserveTheme.StyleTabs(tabs);
        tabs.Margin = new Thickness(0, 5, 0, 0);
        essentialTable = RowsTable(essentialRows);
        advancedTable = RowsTable(advancedRows);
        tabs.Items.Add(new TabItem { Header = Local("Esencial", "Essential"), Content = essentialTable,
            VerticalContentAlignment = VerticalAlignment.Stretch });
        tabs.Items.Add(new TabItem { Header = Local("Avanzadas", "Advanced"), Content = advancedTable,
            VerticalContentAlignment = VerticalAlignment.Stretch });
        Grid.SetRow(tabs, 1);
        Children.Add(tabs);
        settingsPoll.Tick += ObserveSettingsScreen;
        Loaded += delegate
        {
            hostWindow = Window.GetWindow(this);
            if (hostWindow != null) hostWindow.Activated += ReturnedFromSettings;
        };
        Unloaded += delegate
        {
            if (hostWindow != null) hostWindow.Activated -= ReturnedFromSettings;
            hostWindow = null;
            settingsPoll.Stop();
            settingsVisit = null;
        };
        RefreshRows();
    }

    private async Task Analyze()
    {
        observations = ReadSettingsSnapshot();
        TrackSubsettingChanges();
        var microphone = ReadMicrophonePermissions();
        bool microphoneChanged = OptimizationAnalysis.MicrophonePermissionsChanged(lastMicrophonePermissions, microphone);
        lastMicrophonePermissions = microphone;
        ShowAnalysisSummary();
        if (microphoneChanged) ShowMicrophoneChange();
        RefreshRows();
        await UpdateCharts();
    }

    private Dictionary<string, string> ReadMicrophonePermissions()
    {
        return OptimizationAnalysis.ObserveMicrophonePermissions(windowsBuild, readValue, readSubkeys);
    }

    private void ShowMicrophoneChange()
    {
        progressVersion++;
        analysisStatus.Text += "\n" + Local("Cambios en permisos de micrófono por aplicación.",
            "Microphone app permissions changed.");
    }

    private async Task UpdateCharts()
    {
        if (TrackResolvedResults()) progressVersion++;

        if (measuring || (measurements.Count != 0 && progressVersion == measuredProgressVersion))
            return;

        measuring = true;
        analyze.IsEnabled = false;
        try
        {
            do
            {
                int version = progressVersion;
                var samples = new List<OptimizationMetrics>(OptimizationMetrics.SampleSeconds);
                var measurement = new Measurement();
                await sampleMetrics(sample =>
                {
                    samples.Add(sample);
                    measurement.Metrics = OptimizationMetrics.Average(samples);
                    measurement.SampleCount = samples.Count;
                    if (samples.Count == 1)
                    {
                        measurements.Add(measurement);
                        firstVisibleMeasurement = Math.Max(0, measurements.Count - 2);
                    }
                    DrawCharts();
                });
                measuredProgressVersion = version;
            }
            while (progressVersion != measuredProgressVersion);
        }
        finally
        {
            measuring = false;
            analyze.IsEnabled = true;
        }
    }

    private bool TrackResolvedResults()
    {
        bool changed = false;
        foreach (var observation in observations)
        {
            if (!IsResolved(observation.Value))
                continue;

            OptimizationAnalysis.Result previous;
            if (lastResolvedResults.TryGetValue(observation.Key, out previous) && previous != observation.Value)
                changed = true;
            lastResolvedResults[observation.Key] = observation.Value;
        }
        return changed;
    }

    private bool TrackSubsettingChanges()
    {
        bool changed = false;
        foreach (var entry in OptimizationAnalysis.ObserveSubsettings(windowsBuild, readValue))
        {
            int previous;
            if (lastSubsettings.TryGetValue(entry.Key, out previous) && previous != entry.Value)
                changed = true;
            lastSubsettings[entry.Key] = entry.Value;
        }
        if (changed) progressVersion++;
        return changed;
    }

    private void ShowAnalysisSummary()
    {
        analysisComplete.Visibility = Visibility.Visible;
        int confirmed = 0;
        foreach (var result in observations.Values)
            if (result == OptimizationAnalysis.Result.Optimized || result == OptimizationAnalysis.Result.Optimizable)
                confirmed++;
        analysisStatus.Text = string.Format(Local("Estado determinado en {0} de {1} ajustes.",
            "Status determined for {0} of {1} settings."), confirmed, Options.Length);
    }

    private void RefreshRows()
    {
        essentialTable.Children.RemoveAt(0);
        advancedTable.Children.RemoveAt(0);
        essentialTable.Children.Insert(0, TableHeading());
        advancedTable.Children.Insert(0, TableHeading());
        essentialRows.Children.Clear();
        advancedRows.Children.Clear();
        foreach (Option option in Options)
        {
            var group = option.Impact == null ? essentialRows : advancedRows;
            group.Children.Add(CreateRow(option));
        }
    }

    private DockPanel RowsTable(StackPanel rows)
    {
        var table = new DockPanel { Background = WinPreserveTheme.Panel };
        table.Children.Add(TableHeading());
        table.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Visible });
        return table;
    }

    private Grid TableColumns()
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = compactRows ? new GridLength(1, GridUnitType.Star) : new GridLength(225) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = compactRows ? GridLength.Auto : new GridLength(120) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = compactRows ? new GridLength(0) : new GridLength(284) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = compactRows ? new GridLength(0) : new GridLength(1, GridUnitType.Star) });
        return row;
    }

    private Border TableHeading()
    {
        var row = TableColumns();
        AddTableLabel(row, 0, Local("Opción", "Option"));
        AddTableLabel(row, 1, Local("Estado", "Status"));
        if (!compactRows)
        {
            AddTableLabel(row, 2, Local("Acciones", "Actions"));
            AddTableLabel(row, 3, Local("Descripción", "Description"));
        }
        var header = new Border
        {
            Child = row, Background = WinPreserveTheme.TableHeader, CornerRadius = new CornerRadius(6, 6, 0, 0),
            Padding = new Thickness(9, 4, 9 + SystemParameters.VerticalScrollBarWidth, 4)
        };
        DockPanel.SetDock(header, Dock.Top);
        return header;
    }

    private static void AddTableLabel(Grid row, int column, string label)
    {
        var text = Text(label);
        text.FontWeight = FontWeights.SemiBold;
        Grid.SetColumn(text, column);
        row.Children.Add(text);
    }

    private Border CreateRow(Option option)
    {
        string name = Local(option.Name, option.NameEn);
        var display = OptionDisplays[option.Id];
        string description = Local(display.Description, display.DescriptionEn);
        var result = observations == null ? OptimizationAnalysis.Result.Unknown : observations[option.Id];
        bool optimized = result == OptimizationAnalysis.Result.Optimized;
        bool optimizable = result == OptimizationAnalysis.Result.Optimizable;
        var row = TableColumns();
        var identity = new DockPanel { Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        var icon = Text(display.Icon);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.Foreground = WinPreserveTheme.BlueInk;
        icon.FontSize = 15;
        icon.Width = 26;
        icon.VerticalAlignment = VerticalAlignment.Center;
        identity.Children.Add(icon);
        var title = Text(name);
        title.FontWeight = FontWeights.SemiBold;
        identity.Children.Add(title);
        row.Children.Add(identity);

        var badge = Text(optimized ? Local("Optimizada", "Optimized") :
            optimizable ? Local("Optimizable", "Can be optimized") : StatusLabel(result));
        var stateInk = optimized ? Green : optimizable ? Copper : Muted;
        badge.Foreground = stateInk;
        badge.FontWeight = FontWeights.SemiBold;
        badge.FontSize = 11;
        var badgeContent = new DockPanel();
        badgeContent.Children.Add(new Ellipse
        {
            Width = 6, Height = 6, Fill = stateInk, Margin = new Thickness(0, 0, 5, 0)
        });
        badgeContent.Children.Add(badge);
        var seal = new Border
        {
            Child = badgeContent, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 4, 0),
            Background = optimized ? GreenBackground : optimizable ? CopperBackground : WinPreserveTheme.TableHeader,
            Padding = new Thickness(6, 2, 6, 2), MaxWidth = 135
        };
        Grid.SetColumn(seal, 1);
        row.Children.Add(seal);

        if (!compactRows)
        {
            var detail = Text(description);
            detail.FontSize = 11;
            detail.Foreground = Muted;
            detail.VerticalAlignment = VerticalAlignment.Center;
            detail.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(detail, 3);
            row.Children.Add(detail);
        }

        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var optimize = RowButton(Local("Optimizar", "Optimize"), name);
        WinPreserveTheme.HighlightRowButton(optimize, blue: true);
        optimize.IsEnabled = false;
        ToolTipService.SetShowOnDisabled(optimize, true);
        optimize.ToolTip = Local("Para cambiar el ajuste, usa Configuración.", "To change the setting, use Settings.");
        actions.Children.Add(optimize);

        var settings = RowButton(Local("Configuración", "Settings"), name);
        WinPreserveTheme.HighlightRowButton(settings);
        settings.Click += delegate { Navigate(option, name, checkOnReturn: true); };
        actions.Children.Add(settings);

        if (observations != null && (result == OptimizationAnalysis.Result.Unknown ||
            (option.Id == "tips" && IsResolved(result))) && OptimizationScreenReader.Supports(option.Id))
        {
            var verify = RowButton(Local("Leer en pantalla", "Read on screen"), name);
            WinPreserveTheme.HighlightRowButton(verify);
            verify.Click += async delegate { await VerifyOnScreen(option, name); };
            actions.Children.Add(verify);
        }
        else
        {
            var restore = RowButton(Local("Restaurar", "Restore"), name);
            restore.IsEnabled = false;
            actions.Children.Add(restore);
        }
        var info = RowButton("ⓘ", name);
        AutomationProperties.SetName(info, Local("Información", "Information") + " · " + name);
        info.ToolTip = description;
        info.Click += delegate
        {
            string message = option.Impact == null ? description : description + "\n\n" + Local(option.Impact, option.ImpactEn);
            MessageBox.Show(message, name, MessageBoxButton.OK, MessageBoxImage.Information);
        };
        info.Background = Brushes.Transparent;
        info.BorderThickness = new Thickness(0);
        actions.Children.Add(info);
        if (compactRows)
        {
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            actions.Margin = new Thickness(26, 4, 0, 0);
            Grid.SetRow(actions, 1);
            Grid.SetColumnSpan(actions, 2);
        }
        else
            Grid.SetColumn(actions, 2);
        row.Children.Add(actions);
        return new Border
        {
            Child = row, Background = WinPreserveTheme.Panel,
            BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(9, 3, 9, 3), MinHeight = 29
        };
    }

    private async Task VerifyOnScreen(Option option, string name)
    {
        var current = observations;
        string instructions = Local(
            "Cuando se abra la página, sitúa el foco en el control del ajuste con Tab. Tienes 30 segundos.",
            "When the page opens, use Tab to focus the setting control. You have 30 seconds.");
        if (MessageBox.Show(instructions, name, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
            return;

        Navigate(option, name);
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (ReferenceEquals(observations, current) && IsLoaded && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500);
            var result = await Task.Run(() => OptimizationScreenReader.Observe(option.Id));
            if (!ReferenceEquals(observations, current) || !IsLoaded)
                return;
            if (result == OptimizationAnalysis.Result.Unknown)
                continue;
            if (option.Id == "tips" && IsResolved(result))
            {
                var registry = OptimizationAnalysis.Observe(option.Id, windowsBuild, readValue);
                if (registry == OptimizationAnalysis.Result.Managed)
                    result = registry;
                else
                    RecordTipsScreenState(registry, result);
            }
            current[option.Id] = result;
            ShowAnalysisSummary();
            RefreshRows();
            await UpdateCharts();
            return;
        }

        if (ReferenceEquals(observations, current) && IsLoaded)
            analysisStatus.Text = Local("No se encontró el control compatible en pantalla.",
                "A supported control was not found on screen.");
    }

    private string StatusLabel(OptimizationAnalysis.Result result)
    {
        if (observations == null) return Local("Sin analizar", "Not analyzed");
        if (result == OptimizationAnalysis.Result.Managed) return Local("Con directiva", "Policy detected");
        if (result == OptimizationAnalysis.Result.Unavailable) return Local("Lectura no disponible", "Read unavailable");
        if (result == OptimizationAnalysis.Result.PerApp) return Local("Se configura por aplicación", "Configured per app");
        return Local("No verificado", "Unverified");
    }

    private async void ObserveSettingsScreen(object sender, EventArgs args)
    {
        var visit = settingsVisit;
        if (visit == null || visit.Returning || DateTime.UtcNow >= visit.ScreenPollingEnds)
        {
            settingsPoll.Stop();
            return;
        }
        if (readingTipsDuringVisit)
            return;

        readingTipsDuringVisit = true;
        try
        {
            var result = await Task.Run(readTipsOnScreen);
            if (ReferenceEquals(settingsVisit, visit) && IsResolved(result))
            {
                if (!visit.FirstTipsOnScreen.HasValue) visit.FirstTipsOnScreen = result;
                visit.LastTipsOnScreen = result;
            }
        }
        finally
        {
            readingTipsDuringVisit = false;
        }
    }

    private async void ReturnedFromSettings(object sender, EventArgs args)
    {
        await FinishSettingsVisit();
    }

    private async Task FinishSettingsVisit()
    {
        var visit = settingsVisit;
        if (visit == null || visit.Returning)
            return;

        visit.Returning = true;
        settingsPoll.Stop();
        await Task.Delay(600);
        if (!ReferenceEquals(settingsVisit, visit) || observations == null)
            return;

        settingsVisit = null;
        var returned = ReadSettingsSnapshot();
        var returnedSubsettings = OptimizationAnalysis.ObserveSubsettings(windowsBuild, readValue);
        bool changed = false;
        bool statusChanged = false;
        foreach (Option option in Options)
        {
            var before = visit.Before[option.Id];
            var after = returned[option.Id];
            if (option.Id == "tips" && after != OptimizationAnalysis.Result.Managed &&
                visit.FirstTipsOnScreen.HasValue && visit.LastTipsOnScreen.HasValue)
            {
                var registry = OptimizationAnalysis.Observe(option.Id, windowsBuild, readValue);
                if (registry == OptimizationAnalysis.Result.Managed)
                    after = registry;
                else if (visit.FirstTipsOnScreen != visit.LastTipsOnScreen || before == after)
                {
                    before = visit.FirstTipsOnScreen.Value;
                    after = visit.LastTipsOnScreen.Value;
                    RecordTipsScreenState(registry, after);
                }
            }

            if (IsResolved(before) && IsResolved(after) && before != after)
                changed = true;

            if (observations[option.Id] != after &&
                (after != OptimizationAnalysis.Result.Unknown || !OptimizationScreenReader.Supports(option.Id)))
            {
                observations[option.Id] = after;
                statusChanged = true;
            }
        }

        foreach (var entry in returnedSubsettings)
        {
            int before;
            if (visit.SubsettingsBefore.TryGetValue(entry.Key, out before) && before != entry.Value)
                changed = true;
            lastSubsettings[entry.Key] = entry.Value;
        }
        var microphone = ReadMicrophonePermissions();
        bool microphoneChanged = OptimizationAnalysis.MicrophonePermissionsChanged(visit.MicrophoneBefore, microphone);
        lastMicrophonePermissions = microphone;
        if (statusChanged || microphoneChanged)
        {
            ShowAnalysisSummary();
            if (microphoneChanged) ShowMicrophoneChange();
            if (statusChanged) RefreshRows();
        }
        if (changed || microphoneChanged)
        {
            if (changed) progressVersion++;
            await UpdateCharts();
        }
        else
            TrackResolvedResults();
    }

    private Dictionary<string, OptimizationAnalysis.Result> ReadSettingsSnapshot()
    {
        var snapshot = new Dictionary<string, OptimizationAnalysis.Result>();
        foreach (Option option in Options)
            snapshot.Add(option.Id, ReadSetting(option));
        return snapshot;
    }

    private OptimizationAnalysis.Result ReadSetting(Option option)
    {
        var result = OptimizationAnalysis.Observe(option.Id, windowsBuild, readValue);
        if (option.Id != "tips")
            return result;
        if (lastTipsScreenState.HasValue && result == lastTipsRegistryState)
            return lastTipsScreenState.Value;
        lastTipsScreenState = null;
        return result;
    }

    private void RecordTipsScreenState(OptimizationAnalysis.Result registry, OptimizationAnalysis.Result screen)
    {
        lastTipsRegistryState = registry;
        lastTipsScreenState = screen;
    }

    private static bool IsResolved(OptimizationAnalysis.Result result)
    {
        return result == OptimizationAnalysis.Result.Optimized || result == OptimizationAnalysis.Result.Optimizable;
    }

    private void Navigate(Option option, string name, bool checkOnReturn = false)
    {
        string page = option.Settings;
        string guidance = null;
        switch (option.Id)
        {
            case "recall":
                guidance = Local("En Privacidad y seguridad, elige Recall e instantáneas si aparece en tu equipo.",
                    "In Privacy & security, select Recall & snapshots if it is available on your PC.");
                break;
            case "bing":
                guidance = Local("Busca la opción de resultados web. Su disponibilidad depende de la versión y la región.",
                    "Look for the web results option. Availability depends on your version and region.");
                break;
            case "background-apps":
                if (windowsBuild < 22000)
                    page = "privacy-backgroundapps";
                else
                    guidance = Local("En Aplicaciones instaladas, abre las opciones avanzadas de la aplicación que quieras ajustar.",
                        "In Installed apps, open Advanced options for the app you want to configure.");
                break;
            case "widgets":
                if (windowsBuild < 22000)
                    guidance = Local("En Windows 10, usa el menú contextual de la barra de tareas y elige Noticias e intereses.",
                        "On Windows 10, use the taskbar context menu and select News and interests.");
                break;
        }
        if (guidance != null)
            MessageBox.Show(guidance, name, MessageBoxButton.OK, MessageBoxImage.Information);

        var previousVisit = settingsVisit;
        bool beginVisit = checkOnReturn && observations != null;
        if (beginVisit)
        {
            settingsVisit = new SettingsVisit
            {
                Before = ReadSettingsSnapshot(),
                SubsettingsBefore = OptimizationAnalysis.ObserveSubsettings(windowsBuild, readValue),
                MicrophoneBefore = ReadMicrophonePermissions(),
                ScreenPollingEnds = DateTime.UtcNow.AddMinutes(5)
            };
        }

        try
        {
            openSettings(page.StartsWith("edge://", StringComparison.Ordinal) ? page : "ms-settings:" + page);
            if (beginVisit && settingsVisit != null && !settingsVisit.Returning)
                settingsPoll.Start();
        }
        catch (Win32Exception)
        {
            if (beginVisit) settingsVisit = previousVisit;
            MessageBox.Show(Local("No se pudo abrir la página de configuración.",
                "Could not open the settings page."), name, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static void OpenSettings(string destination)
    {
        var launch = destination.StartsWith("edge://", StringComparison.Ordinal)
            ? new ProcessStartInfo("msedge.exe", destination)
            : new ProcessStartInfo(destination);
        launch.UseShellExecute = true;
        Process.Start(launch);
    }

    private static string Local(string spanish, string english)
    {
        return Strings.Language == "es" ? spanish : english;
    }

    private static TextBlock Text(string text)
    {
        return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = WinPreserveTheme.Ink };
    }

    private static Button Button(string text)
    {
        return new Button { Content = text, Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 3) };
    }

    private static Button RowButton(string text, string name)
    {
        var button = Button(text);
        WinPreserveTheme.StyleButton(button);
        button.FontSize = 11;
        button.Padding = new Thickness(6, 3, 6, 3);
        button.Margin = new Thickness(0, 0, 4, 0);
        AutomationProperties.SetName(button, text + " · " + name);
        return button;
    }

    private static Brush Color(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
