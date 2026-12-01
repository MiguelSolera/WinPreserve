using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

internal sealed class OptimizationPanel : StackPanel
{
    private enum ViewMode { All, Sections, Custom }
    private static readonly Brush Ink = ColorBrush("#151515");
    private static readonly Brush Muted = ColorBrush("#616161");
    private static readonly Brush Blue = ColorBrush("#18386F");
    private static readonly Brush Accent = ColorBrush("#2463F5");
    private static readonly Brush Outline = ColorBrush("#E2E2E2");
    private static readonly Brush Selected = ColorBrush("#F1F1F1");
    private static readonly Brush Success = ColorBrush("#00712C");
    private readonly StackPanel content = new StackPanel();
    private readonly TextBlock status = Text("");
    private readonly TextBlock count = Text("");
    private readonly TextBlock resultLabel = Text("");
    private readonly TextBlock resultMark = Glyph("\uE73E", 21, Success);
    private readonly TextBlock resultChevron = Glyph("\uE70D", 14, Muted);
    private readonly StackPanel resultDetails = new StackPanel { Visibility = Visibility.Collapsed };
    private readonly Button restoreAll = Pill(IconLabel("\uE777", "Restaurar configuración", 16, Muted), Brushes.Transparent, Muted, 8);
    private readonly Button share = Secondary("\uE72D", "Compartir compatibilidad");
    private readonly Dictionary<ViewMode, Button> modes = new Dictionary<ViewMode, Button>();
    private readonly Dictionary<OptimizationRule, StartupChanges.Observation> states =
        new Dictionary<OptimizationRule, StartupChanges.Observation>();
    private readonly Dictionary<string, CompatibilityEvidence> evidence = new Dictionary<string, CompatibilityEvidence>();
    private readonly int windowsBuild;
    private ViewMode mode;
    private readonly HashSet<string> collapsed = new HashSet<string>();
    private bool resultsExpanded;
    private bool analyzing;
    private bool analysisAuthorized;
    private sealed class AnalysisResult
    {
        public readonly Dictionary<OptimizationRule, StartupChanges.Observation> States =
            new Dictionary<OptimizationRule, StartupChanges.Observation>();
        public readonly List<OptimizationRule> Failures = new List<OptimizationRule>();
    }

    public OptimizationPanel(int windowsBuild)
    {
        this.windowsBuild = windowsBuild;
        Margin = new Thickness(18, 10, 18, 18);
        var title = Text("Optimización del sistema");
        title.FontWeight = FontWeights.SemiBold;
        title.FontSize = 25;
        Children.Add(title);
        var analyze = Pill(IconLabel("\uE721", "Analizar equipo", 22, Brushes.White), Blue, Brushes.White, 14);
        analyze.HorizontalContentAlignment = HorizontalAlignment.Center;
        analyze.Padding = new Thickness(18, 14, 18, 14);
        analyze.MinHeight = 66;
        analyze.Margin = new Thickness(0, 16, 0, 5);
        System.Windows.Automation.AutomationProperties.SetName(analyze, Strings.Get("Analizar equipo"));
        Children.Add(analyze);
        var analysisFeedback = Text("Pulsa Analizar equipo para autorizar una comprobación local de solo lectura.");
        analysisFeedback.Foreground = Muted;
        analysisFeedback.Margin = new Thickness(0, 0, 0, 8);
        var analysisProgress = new ProgressBar { Height = 5, Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8) };
        Children.Add(analysisFeedback);
        Children.Add(analysisProgress);

        var result = new DockPanel();
        DockPanel.SetDock(resultChevron, Dock.Right);
        result.Children.Add(resultChevron);
        resultMark.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(resultMark, Dock.Right);
        result.Children.Add(resultMark);
        var summary = new StackPanel();
        var summaryTitle = Text("Resultado del análisis");
        summaryTitle.Foreground = Muted;
        summaryTitle.FontSize = 15;
        summary.Children.Add(summaryTitle);
        var numbers = new StackPanel { Orientation = Orientation.Horizontal };
        count.Foreground = Accent;
        count.FontSize = 28;
        count.FontWeight = FontWeights.SemiBold;
        count.Margin = new Thickness(0, 0, 9, 0);
        resultLabel.FontSize = 18;
        resultLabel.FontWeight = FontWeights.SemiBold;
        resultLabel.VerticalAlignment = VerticalAlignment.Center;
        numbers.Children.Add(count);
        numbers.Children.Add(resultLabel);
        summary.Children.Add(numbers);
        result.Children.Add(summary);
        var resultButton = Pill(result, Selected, Ink, 10);
        resultButton.Padding = new Thickness(12, 9, 12, 9);
        System.Windows.Automation.AutomationProperties.SetName(resultButton, Strings.Get("Resultado del análisis"));
        resultButton.Click += delegate
        {
            resultsExpanded = !resultsExpanded;
            resultDetails.Visibility = resultsExpanded ? Visibility.Visible : Visibility.Collapsed;
            resultChevron.Text = resultsExpanded ? "\uE70E" : "\uE70D";
        };
        Children.Add(resultButton);
        Children.Add(resultDetails);

        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 16) };
        AddMode(actions, ViewMode.All, "Optimizar todo");
        AddMode(actions, ViewMode.Sections, "Por secciones");
        AddMode(actions, ViewMode.Custom, "Personalizada");
        Children.Add(actions);
        status.Foreground = Muted;
        Children.Add(status);
        Children.Add(content);
        restoreAll.HorizontalAlignment = HorizontalAlignment.Left;
        restoreAll.Margin = new Thickness(0, 14, 0, 0);
        Children.Add(restoreAll);
        share.HorizontalAlignment = HorizontalAlignment.Left;
        share.Click += delegate { PreviewCompatibility(); };
        Children.Add(share);
        var protection = Text("Seguridad, actualizaciones y recuperación excluidas de la optimización.");
        protection.Foreground = Muted;
        protection.Margin = new Thickness(0, 8, 0, 0);
        Children.Add(protection);

        restoreAll.Click += delegate { RunChanges(OptimizationCatalog.Rules, true); };
        analyze.Click += async delegate { await AnalyzeWithFeedback(analyze, analysisFeedback, analysisProgress); };
        Loaded += delegate { Refresh(); };
        DisplayAnalysis(new AnalysisResult());
    }

    private void AddMode(Panel row, ViewMode value, string label)
    {
        var button = Pill(Strings.Get(label), Brushes.Transparent, Muted, 6);
        button.Margin = new Thickness(0, 0, 4, 0);
        button.FontSize = 15;
        button.Click += delegate { mode = value; DisplayAnalysis(lastAnalysis); };
        modes.Add(value, button);
        row.Children.Add(button);
    }

    internal void Refresh()
    {
        if (analysisAuthorized && !analyzing)
            DisplayAnalysis(ReadAnalysis());
    }

    private AnalysisResult lastAnalysis;

    private async Task AnalyzeWithFeedback(Button button, TextBlock feedback, ProgressBar progressBar)
    {
        if (analyzing)
            return;
        analysisAuthorized = true;
        analyzing = true;
        IsEnabled = false;
        button.Content = IconLabel("\uE721", "Analizando…", 22, Brushes.White);
        var timer = Stopwatch.StartNew();
        int total = OptimizationCatalog.Rules.Length;
        progressBar.Maximum = Math.Max(1, total);
        progressBar.Value = 0;
        progressBar.Visibility = Visibility.Visible;
        feedback.Text = string.Format(Strings.Get("{0} de {1} comprobaciones"), 0, total);
        var progress = new Progress<int>(checkedCount =>
        {
            if (!analyzing)
                return;
            progressBar.Value = checkedCount;
            feedback.Text = string.Format(Strings.Get("{0} de {1} comprobaciones"), checkedCount, total);
        });
        try
        {
            var result = await Task.Run(() => ReadAnalysis(progress));
            DisplayAnalysis(result);
            int checkedCount = ReviewedRules().Count();
            feedback.Text = string.Format(Strings.Get(result.Failures.Count == 0 ?
                "Análisis completado en {0:0.0} s · {1} ajustes comprobados" :
                "Análisis parcial en {0:0.0} s · {1} ajustes comprobados"), timer.Elapsed.TotalSeconds, checkedCount);
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            feedback.Text = Strings.Get("No se pudo completar el análisis.");
        }
        finally
        {
            analyzing = false;
            IsEnabled = true;
            progressBar.Visibility = Visibility.Collapsed;
            button.Content = IconLabel("\uE721", "Analizar equipo", 22, Brushes.White);
        }
    }

    private static AnalysisResult ReadAnalysis(IProgress<int> progress = null)
    {
        var result = new AnalysisResult();
        foreach (var rule in OptimizationCatalog.Rules)
        {
            try { result.States[rule] = rule.Observe(); }
            catch (Exception error)
            {
                Trace.TraceError(error.ToString());
                result.States[rule] = new StartupChanges.Observation();
                result.Failures.Add(rule);
            }
            if (progress != null)
                progress.Report(result.States.Count);
        }
        return result;
    }

    private void DisplayAnalysis(AnalysisResult result)
    {
        lastAnalysis = result;
        states.Clear();
        foreach (var state in result.States)
        {
            states[state.Key] = state.Value;
            if (state.Value.Known && (state.Key.CanApply || state.Key.IsReadOnly || state.Value.Changed))
                AddEvidence(state.Key, CompatibilityEvidence.Detected);
        }
        share.IsEnabled = evidence.Count != 0;
        restoreAll.IsEnabled = analysisAuthorized;
        var availableRules = Available(OptimizationCatalog.Rules).ToArray();
        int available = availableRules.Length;
        var reviewed = ReviewedRules().ToArray();
        var sections = OptimizationCatalog.Candidates.GroupBy(candidate => candidate.Section).ToArray();
        count.Text = analysisAuthorized ? (available > 0 ? available : reviewed.Length).ToString() : "";
        resultLabel.Text = Strings.Get(!analysisAuthorized ? "Análisis sin iniciar" :
            available > 0 ? (available == 1 ? "mejora disponible" : "mejoras disponibles") :
            reviewed.Length == 1 ? "ajuste comprobado" : "ajustes comprobados");
        resultMark.Visibility = reviewed.Length > 0 && result.Failures.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderResultDetails(availableRules.Concat(reviewed).Distinct().ToArray());
        status.Text = result.Failures.Count > 0
            ? Strings.Get("No se pudieron comprobar todas las opciones.") + " " + string.Join(", ", result.Failures.Select(rule => rule.DisplayTitle))
            : "";

        foreach (var item in modes)
        {
            item.Value.Background = item.Key == mode ? Selected : Brushes.Transparent;
            item.Value.Foreground = item.Key == mode ? Ink : Muted;
        }
        content.Children.Clear();
        if (mode == ViewMode.All)
        {
            content.Children.Add(Overview(available));
            return;
        }

        foreach (var section in sections)
        {
            var rules = OptimizationCatalog.Rules.Where(rule => section.Any(candidate => candidate.Id == rule.CandidateId)).ToArray();
            var applicable = Available(rules).ToArray();
            var heading = new DockPanel();
            if (mode == ViewMode.Sections && applicable.Length > 0)
            {
                var action = Button("Optimizar sección");
                action.Click += delegate { PickBatch(Available(rules)); };
                DockPanel.SetDock(action, Dock.Right);
                heading.Children.Add(action);
            }
            var title = Text(section.Key);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.FontWeight = FontWeights.SemiBold;
            heading.Children.Add(title);
            if (mode == ViewMode.Sections)
            {
                content.Children.Add(Card(heading, 10));
                continue;
            }

            var rows = new StackPanel();
            foreach (var rule in rules.Where(IsKnown))
                AddRule(rows, rule);
            if (rows.Children.Count == 0)
            {
                content.Children.Add(Card(heading, 10));
                continue;
            }
            string key = section.Key;
            var expander = new Expander { Header = heading, Content = rows, IsExpanded = !collapsed.Contains(key),
                Margin = new Thickness(0, 6, 0, 0) };
            expander.Expanded += delegate { collapsed.Remove(key); };
            expander.Collapsed += delegate { collapsed.Add(key); };
            content.Children.Add(expander);
        }
    }

    private void RenderResultDetails(OptimizationRule[] rules)
    {
        resultDetails.Children.Clear();
        if (rules.Length == 0)
        {
            var message = Text(analysisAuthorized ? "No hay mejoras recomendadas." : "Análisis sin iniciar");
            message.Foreground = Muted;
            resultDetails.Children.Add(Card(message, 12));
            return;
        }
        foreach (var rule in rules)
        {
            AddRule(resultDetails, rule, "Actualizar");
        }
    }

    private Border Overview(int available)
    {
        var body = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var icon = Glyph("\uE945", 25, Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border
        {
            Width = 50, Height = 50, Background = ColorBrush("#F7F8FA"), CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 10, 0), Child = icon
        };
        header.Children.Add(badge);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = Text("Optimización completa");
        title.FontSize = 18;
        title.FontWeight = FontWeights.SemiBold;
        copy.Children.Add(title);
        var lead = Text(!analysisAuthorized ? "Análisis sin iniciar" : available == 0 ? "No hay mejoras recomendadas." :
            available == 1 ? "Revisa la mejora recomendada." : string.Format(Strings.Get("Revisa las {0} mejoras recomendadas."), available));
        lead.Foreground = Muted;
        lead.FontSize = 15;
        lead.Margin = new Thickness(0, 3, 0, 0);
        copy.Children.Add(lead);
        header.Children.Add(copy);
        body.Children.Add(header);
        var apply = Pill(Strings.Get("Aplicar optimizaciones"), ColorBrush("#101010"), Brushes.White, 22);
        apply.MinHeight = 42;
        apply.FontSize = 15;
        apply.HorizontalContentAlignment = HorizontalAlignment.Center;
        apply.IsEnabled = available > 0;
        apply.Click += delegate { PickBatch(Available(OptimizationCatalog.Rules)); };
        body.Children.Add(apply);
        return Card(body, 16);
    }

    private void AddRule(Panel rows, OptimizationRule rule, string applyLabel = "Optimizar")
    {
        var card = new StackPanel();
        var state = states[rule];
        var header = new DockPanel();
        var badge = IconLabel(state.Recommended ? "\uE7BA" : "\uE73E",
            state.Recommended ? "Optimización recomendada" : "Correcto", 13,
            state.Recommended ? ColorBrush("#9D5900") : Success);
        badge.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(badge, Dock.Right);
        header.Children.Add(badge);
        var title = Text(rule.DisplayTitle);
        title.FontWeight = FontWeights.SemiBold;
        header.Children.Add(title);
        card.Children.Add(header);
        var description = Text(rule.DisplayDescription);
        description.Foreground = Muted;
        description.Margin = new Thickness(0, 7, 0, 0);
        card.Children.Add(description);
        var actions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        if (rule.CanApply && state.Recommended)
        {
            var change = Pill(Strings.Get(applyLabel), Blue, Brushes.White, 7);
            change.Margin = new Thickness(0, 0, 8, 6);
            change.Click += delegate { RunChanges(new[] { rule }, false); };
            actions.Children.Add(change);
            var shell = Secondary("\uE756", "PowerShell");
            shell.Click += delegate { OptimizationConsole.ShowCommand(Window.GetWindow(this), rule); };
            actions.Children.Add(shell);
        }
        var settings = Secondary("\uE8A7", "Ir a configuración");
        settings.Click += delegate { OpenSettings(rule.SettingsUri, rule.SettingsPath); };
        actions.Children.Add(settings);
        if (state.Changed)
        {
            var undo = Secondary("\uE7A7", "Restaurar");
            undo.Click += delegate { RunChanges(new[] { rule }, true); };
            actions.Children.Add(undo);
        }
        if (applyLabel == "Optimizar")
        {
            card.Children.Add(actions);
            AddCard(rows, card);
            return;
        }
        actions.Margin = new Thickness(12, 0, 0, 0);
        actions.VerticalAlignment = VerticalAlignment.Top;
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(actions, 1);
        columns.Children.Add(card);
        columns.Children.Add(actions);
        AddCard(rows, columns);
    }

    private void OpenSettings(string uri, string fallback)
    {
        if (uri != null)
            try
            {
                using (Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { }
                return;
            }
            catch (System.ComponentModel.Win32Exception) { }
        MessageBox.Show(Window.GetWindow(this), Strings.Get(fallback), "WinPreserve");
    }

    private static void AddCard(Panel rows, UIElement card)
    {
        rows.Children.Add(new Border
        {
            Child = card, BorderBrush = Brushes.Gainsboro, BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(10, 8, 0, 4)
        });
    }

    private IEnumerable<OptimizationRule> Available(IEnumerable<OptimizationRule> rules)
    {
        return rules.Where(rule => rule.CanApply && IsKnown(rule) && states[rule].Recommended);
    }

    private IEnumerable<OptimizationRule> ReviewedRules()
    {
        return OptimizationCatalog.Rules.Where(rule => (rule.IsReadOnly || rule.CanApply) && IsKnown(rule));
    }

    private bool IsKnown(OptimizationRule rule)
    {
        StartupChanges.Observation observation;
        return states.TryGetValue(rule, out observation) && observation.Known;
    }

    private void PickBatch(IEnumerable<OptimizationRule> rules)
    {
        var list = new StackPanel();
        var selections = new Dictionary<CheckBox, OptimizationRule>();
        var apply = Button("Aplicar selección");
        apply.IsEnabled = false;
        var layout = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(apply, Dock.Bottom);
        layout.Children.Add(apply);
        var instruction = Text("Selecciona solo las funciones que no necesites. Ahorro de recursos sin medir.");
        DockPanel.SetDock(instruction, Dock.Top);
        layout.Children.Add(instruction);
        layout.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var dialog = new Window
        {
            Title = Strings.Get("Elegir cambios"), Width = 540, Height = 390, MinWidth = 320,
            Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout
        };
        foreach (var rule in rules)
        {
            var summary = new StackPanel();
            var title = Text(rule.DisplayTitle);
            title.FontWeight = FontWeights.SemiBold;
            summary.Children.Add(title);
            summary.Children.Add(Text(rule.Consequence));
            if (rule.IsOneDrivePilot)
                summary.Children.Add(Text("Selecciona OneDrive solo si no necesitas sincronización ni copia de carpetas al iniciar sesión."));
            var check = new CheckBox { Content = summary, Margin = new Thickness(0, 8, 0, 8) };
            selections.Add(check, rule);
            check.Checked += delegate { apply.IsEnabled = true; };
            check.Unchecked += delegate { apply.IsEnabled = selections.Keys.Any(item => item.IsChecked == true); };
            list.Children.Add(check);
        }
        apply.Click += delegate { dialog.DialogResult = true; };
        if (dialog.ShowDialog() == true)
            RunChanges(selections.Where(pair => pair.Key.IsChecked == true).Select(pair => pair.Value), false, true);
    }

    private void RunChanges(IEnumerable<OptimizationRule> rules, bool undo, bool confirmed = false)
    {
        if (!analysisAuthorized || analyzing)
            return;
        var requested = rules.ToArray();
        Refresh();
        var selected = undo ? requested.Where(rule => states[rule].Changed).ToArray() : Available(requested).ToArray();
        if (selected.Length == 0)
        {
            if (undo)
                status.Text = Strings.Get("No hay cambios que restaurar.");
            return;
        }
        string confirmation = Strings.Get(undo ? "Se restaurarán los cambios enumerados." :
            "Se aplicarán los cambios seleccionados. Podrás restaurarlos desde WinPreserve.") +
            Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine,
                selected.Select(rule => rule.DisplayTitle + (undo ? "" : " — " + Strings.Get(rule.Consequence))));
        if (!undo && selected.Any(rule => rule.IsOneDrivePilot))
            confirmation += Environment.NewLine + Environment.NewLine +
                Strings.Get("Selecciona OneDrive solo si no necesitas sincronización ni copia de carpetas al iniciar sesión.");
        if (!confirmed && MessageBox.Show(Window.GetWindow(this), confirmation, "WinPreserve", MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        var failures = new List<string>();
        int completed = 0;
        foreach (var rule in selected)
        {
            try
            {
                if (!rule.ExecuteVerified(undo))
                    continue;
                completed++;
                AddEvidence(rule, undo ? CompatibilityEvidence.RestorationVerified : CompatibilityEvidence.ChangeVerified);
            }
            catch (Exception error)
            {
                Trace.TraceError(error.ToString());
                failures.Add(rule.DisplayTitle);
            }
        }
        Refresh();
        status.Text = failures.Count > 0
            ? Strings.Get("Estas acciones no se completaron. Se conservaron las copias disponibles.") + " " + string.Join(", ", failures)
            : Strings.Get(completed == 0 ? (undo ? "No hay cambios que restaurar." : "La opción ya no está disponible para optimizar.") :
                undo ? "Configuración restaurada. Vuelve a abrir la aplicación afectada o inicia sesión de nuevo." :
                "Cambios guardados. Vuelve a abrir la aplicación afectada o inicia sesión de nuevo.");
    }

    private void AddEvidence(OptimizationRule rule, CompatibilityEvidence flag)
    {
        CompatibilityEvidence previous;
        evidence.TryGetValue(rule.Id, out previous);
        evidence[rule.Id] = previous | flag;
    }

    private void PreviewCompatibility()
    {
        if (evidence.Count == 0)
            return;
        string report = CompatibilityReport.Serialize(windowsBuild, evidence);
        var panel = new DockPanel { Margin = new Thickness(16) };
        var explanation = Text("Revisa los datos técnicos. Puedes guardar este informe localmente.");
        explanation.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(explanation, Dock.Top);
        panel.Children.Add(explanation);
        var save = Button("Guardar informe JSON");
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(save, Dock.Bottom);
        panel.Children.Add(save);
        panel.Children.Add(new TextBox
        {
            Text = report, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas")
        });
        var preview = new Window
        {
            Title = Strings.Get("Compartir compatibilidad"), Content = panel, Owner = Window.GetWindow(this),
            Width = 560, Height = 390, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        save.Click += delegate
        {
            var dialog = new SaveFileDialog
            {
                FileName = "winpreserve-compatibility.json", DefaultExt = ".json",
                Filter = Strings.Get("Informe JSON (*.json)|*.json")
            };
            if (dialog.ShowDialog(preview) != true)
                return;
            try { File.WriteAllText(dialog.FileName, report); }
            catch (IOException error)
            {
                Trace.TraceError(error.ToString());
                MessageBox.Show(preview, Strings.Get("No se pudo guardar el informe."), "WinPreserve");
                return;
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show(preview, Strings.Get("No se pudo guardar el informe."), "WinPreserve");
                return;
            }
            preview.Close();
        };
        preview.ShowDialog();
    }

    private static TextBlock Text(string label)
    {
        return new TextBlock { Text = Strings.Get(label), TextWrapping = TextWrapping.Wrap, Foreground = Ink };
    }

    private static Button Button(string label)
    {
        var button = Pill(Strings.Get(label), Selected, Ink, 7);
        button.Margin = new Thickness(0, 0, 8, 6);
        return button;
    }

    private static Button Secondary(string icon, string label)
    {
        var button = Pill(IconLabel(icon, label, 13, Ink), Brushes.White, Ink, 7);
        button.BorderBrush = Outline;
        button.BorderThickness = new Thickness(1);
        button.Margin = new Thickness(0, 0, 8, 6);
        System.Windows.Automation.AutomationProperties.SetName(button, Strings.Get(label));
        return button;
    }

    private static Border Card(UIElement child, double padding)
    {
        return new Border
        {
            Child = child, Background = Brushes.White, BorderBrush = Outline,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(padding), Margin = new Thickness(0, 0, 0, 7)
        };
    }

    private static DockPanel IconLabel(string symbol, string label, double size, Brush color)
    {
        var row = new DockPanel();
        var icon = Glyph(symbol, size, color);
        icon.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(icon);
        var caption = Text(label);
        caption.FontSize = size;
        caption.FontWeight = FontWeights.SemiBold;
        caption.Foreground = color;
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(caption);
        return row;
    }

    private static TextBlock Glyph(string symbol, double size, Brush color)
    {
        return new TextBlock
        {
            Text = symbol, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
            Foreground = color, VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Button Pill(object content, Brush background, Brush foreground, double radius)
    {
        var chrome = new FrameworkElementFactory(typeof(Border));
        chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
            new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        chrome.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = chrome };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .84));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45));
        template.Triggers.Add(disabled);
        return new Button
        {
            Template = template, Content = content, Foreground = foreground, Background = background,
            Padding = new Thickness(13, 8, 13, 8), FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
    }

    private static Brush ColorBrush(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }
}
