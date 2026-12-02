using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

internal sealed partial class VisualOptimizationPanel
{
    private static readonly string[] RestorableOptions = { "game-capture", "search-highlights", "tips" };
    private Window guide;
    private Action refreshGuidedRoute;
    private bool restoringSettingsHistory;
    private bool verifyingSettingsPages;
    private Button verifySettingsPages;
    private TextBlock verificationStatus;
    private int? settingsVerifiedCount;

    private void AddSettingsVerification(Panel parent)
    {
        if (windowsBuild < 22000) return;
        verifySettingsPages = Button(Local("Verificar en Configuración", "Verify in Settings"));
        WinPreserveTheme.StyleButton(verifySettingsPages);
        verifySettingsPages.HorizontalAlignment = HorizontalAlignment.Left;
        verifySettingsPages.IsEnabled = !verifyingSettingsPages;
        verifySettingsPages.ToolTip = Local("Abre las páginas pendientes y lee sus controles.",
            "Opens pending Settings pages and reads their controls.");
        verifySettingsPages.Click += async delegate { await VerifySettingsPages(); };
        verificationStatus = Text("");
        verificationStatus.FontSize = 11;
        RenderSettingsVerification();
        parent.Children.Add(verifySettingsPages);
        parent.Children.Add(verificationStatus);
    }

    private void RenderSettingsVerification()
    {
        verificationStatus.Text = verifyingSettingsPages
            ? Local("Leyendo ajustes de Windows…", "Reading Windows settings…")
            : settingsVerifiedCount.HasValue
                ? string.Format(Local("Confirmados en Configuración: {0}.", "Confirmed in Settings: {0}."), settingsVerifiedCount.Value)
                : "";
        verificationStatus.Visibility = verificationStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task VerifySettingsPages()
    {
        if (verifyingSettingsPages || guide != null || restoringSettingsHistory) return;
        var candidates = Options.Where(option =>
            GuidedSettings.CanVerifyInSettings(option) &&
            ReadSetting(option) == OptimizationAnalysis.Result.Unknown).ToArray();
        verifyingSettingsPages = true;
        verifySettingsPages.IsEnabled = false;
        RenderSettingsVerification();
        try
        {
            await GuidedSettings.VerifyPendingControls(this, candidates);
        }
        finally
        {
            verifyingSettingsPages = false;
            verifySettingsPages.IsEnabled = true;
            settingsVerifiedCount = settingsObservations.Count;
            RenderSettingsVerification();
            RefreshRows();
            if (hostWindow != null) hostWindow.Activate();
        }
    }

    private TabItem GuidedTab()
    {
        var layout = new Grid { Background = WinPreserveTheme.Panel };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MaxWidth = 360 });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var rows = new StackPanel();
        var list = new ScrollViewer
        {
            Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        layout.Children.Add(list);

        var start = Button("");
        var label = Text(Local("Comenzar recorrido guiado", "Start guided walkthrough"));
        label.TextAlignment = TextAlignment.Center;
        label.Foreground = System.Windows.Media.Brushes.White;
        start.Content = label;
        System.Windows.Automation.AutomationProperties.SetName(start, label.Text);
        WinPreserveTheme.StyleButton(start, primary: true);
        start.FontSize = 17;
        start.MinHeight = 62;
        start.MaxWidth = 360;
        start.Padding = new Thickness(18, 12, 18, 12);
        start.Margin = new Thickness(14);
        start.HorizontalAlignment = HorizontalAlignment.Stretch;
        start.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(start, 1);
        layout.Children.Add(start);

        var tab = new TabItem
        {
            Header = Local("Recorrido guiado", "Guided walkthrough"), Content = layout,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
        };
        Option[] route = new Option[0];
        refreshGuidedRoute = delegate
        {
            route = GuidedRoute();
            rows.Children.Clear();
            foreach (var section in route.GroupBy(option => option.Advanced))
            {
                var heading = Text(GuideSectionName(section.Key));
                heading.FontWeight = FontWeights.SemiBold;
                heading.Foreground = section.Key ? Copper : WinPreserveTheme.BlueInk;
                rows.Children.Add(new Border
                {
                    Child = heading, Padding = new Thickness(8, 6, 8, 6),
                    Background = section.Key ? CopperBackground : WinPreserveTheme.TableHeader
                });
                foreach (var option in section)
                    rows.Children.Add(new Border
                    {
                        Child = OptionIdentity(option), Padding = new Thickness(8, 8, 0, 8),
                        BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1)
                    });
            }
            start.IsEnabled = route.Length > 0;
            if (route.Length == 0)
                rows.Children.Add(new Border
                {
                    Padding = new Thickness(8),
                    Child = Text(Local("No se detectaron ajustes pendientes.", "No pending settings detected."))
                });
        };
        tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs args)
        {
            if (args.Source == tabs && tabs.SelectedItem == tab) refreshGuidedRoute();
        };
        start.Click += delegate
        {
            refreshGuidedRoute();
            if (route.Length > 0) OpenGuide(route);
        };
        return tab;
    }

    private Option[] GuidedRoute()
    {
        if (windowsBuild < 22000) return new Option[0];
        return Options.Where(option =>
        {
            var result = ReadSetting(option);
            if (result == OptimizationAnalysis.Result.Managed || result == OptimizationAnalysis.Result.Unavailable)
                return false;
            OptimizationAnalysis.Result last;
            if (settingsObservations.TryGetValue(option.Id, out last) &&
                (IsResolved(result) || result == OptimizationAnalysis.Result.Unknown))
                result = last;
            return result != OptimizationAnalysis.Result.Optimized;
        }).OrderBy(option => option.Advanced).ToArray();
    }

    private static string GuideSectionName(bool advanced)
    {
        return advanced ? Local("Avanzadas", "Advanced") : Local("Esencial", "Essential");
    }

    private void OpenGuide(Option[] route, bool locateOnly = false)
    {
        if (restoringSettingsHistory || verifyingSettingsPages) return;
        if (guide != null)
        {
            guide.Activate();
            return;
        }

        try
        {
            var main = Window.GetWindow(this);
            var window = new GuidedSettings(this, route, locateOnly);
            guide = window;
            if (main != null)
                window.KeepMainBehind(main);
            window.Closed += async delegate
            {
                guide = null;
                if (IsLoaded) refreshGuidedRoute();
                if (locateOnly) await FinishSettingsVisit();
            };
            window.Show();
        }
        catch (IOException)
        {
            MessageBox.Show(Local("No se pudo abrir el historial. Comprueba si hay otro recorrido abierto.",
                "Could not open the history. Check whether another walkthrough is open."));
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show(Local("No se pudo acceder al historial local.", "Could not access the local history."));
        }
        catch (ArgumentException)
        {
            MessageBox.Show(Local("No se pudo leer el historial local.", "Could not read the local history."));
        }
        catch (InvalidOperationException)
        {
            MessageBox.Show(Local("No se pudo cargar el recorrido.", "Could not load the walkthrough."));
        }
    }

    public sealed class GuidedChange
    {
        public string Id { get; set; }
        public string AutomationId { get; set; }
        public bool Before { get; set; }
        public bool After { get; set; }
    }

    public sealed class GuidedSession
    {
        public DateTime StartedUtc { get; set; }
        public int Build { get; set; }
        public List<GuidedChange> Changes { get; set; }
    }

    private sealed class GuidedSettings : Window
    {
        private readonly VisualOptimizationPanel panel;
        private readonly StackPanel content = new StackPanel { Margin = new Thickness(12) };
        private readonly TextBlock position = Text("");
        private readonly TextBlock detail = Text("");
        private readonly TextBlock sectionTitle = Text("");
        private readonly TextBlock sectionPosition = Text("");
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Border stageCard = new Border();
        private readonly GuidedHistory history;
        private readonly Option[] route;
        private readonly GuidedSession session;
        private readonly bool locateOnly;
        private readonly Button previous;
        private readonly Button next;
        private readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private Window outline;
        private Border outlineBorder;
        private DateTime highlightStarted;
        private DateTime nextReveal;
        private bool focusedTarget;
        private bool keepTargetInView;
        private bool closed;
        private readonly NativeSettingsVisit nativeVisit = new NativeSettingsVisit();
        private int index;
        private bool? before;
        private bool? locatedOptimal;
        private string locatedDetail;
        private string controlId;
        private bool sectionLocated;

        internal GuidedSettings(VisualOptimizationPanel panel, Option[] route, bool locateOnly)
        {
            this.panel = panel;
            this.locateOnly = locateOnly;
            this.route = route ?? new Option[0];
            if (!locateOnly && this.route.Any(CanRestore)) history = new GuidedHistory();
            session = new GuidedSession { StartedUtc = DateTime.UtcNow, Build = panel.windowsBuild,
                Changes = new List<GuidedChange>() };
            Title = locateOnly ? Local("WinPreserve · Configuración", "WinPreserve · Settings") :
                Local("WinPreserve · Recorrido guiado", "WinPreserve · Guided walkthrough");
            Width = 400;
            MaxHeight = 480;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + 16;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = WinPreserveTheme.Panel;
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Closed += delegate
            {
                closed = true;
                try
                {
                    if (index < this.route.Length) FinishStep();
                }
                finally
                {
                    EndPage();
                    if (history != null) history.Dispose();
                }
            };
            watch.Tick += delegate { UpdateStep(); };

            if (!locateOnly) BuildProgress();
            content.Children.Add(detail);
            detail.FontSize = 14;
            detail.FontWeight = FontWeights.SemiBold;
            detail.Margin = new Thickness(0, 6, 0, 8);
            var buttons = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
            previous = Button(Local("Anterior", "Previous"));
            next = Button(Local("Siguiente", "Next"));
            previous.Click += async delegate { await Move(-1); };
            next.Click += async delegate { await Move(1); };
            WinPreserveTheme.StyleButton(previous);
            WinPreserveTheme.StyleButton(next, primary: true);
            next.MinWidth = 105;
            DockPanel.SetDock(next, Dock.Right);
            if (!locateOnly) buttons.Children.Add(previous);
            buttons.Children.Add(next);
            content.Children.Add(buttons);
            previous.IsEnabled = next.IsEnabled = false;
            if (this.route.Length == 0)
                detail.Text = Local("No hay ajustes compatibles verificados para este recorrido.",
                    "No verified compatible settings are available for this walkthrough.");
            else
                Loaded += async delegate { await ShowStep(); };
        }

        private void BuildProgress()
        {
            var heading = new DockPanel();
            sectionTitle.FontSize = 19;
            sectionTitle.FontWeight = FontWeights.SemiBold;
            sectionPosition.Foreground = Muted;
            sectionPosition.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(sectionPosition, Dock.Right);
            heading.Children.Add(sectionPosition);
            heading.Children.Add(sectionTitle);
            var header = new StackPanel();
            header.Children.Add(heading);
            position.Margin = new Thickness(0, 4, 0, 5);
            position.Foreground = Muted;
            header.Children.Add(position);
            progress.Height = 5;
            progress.Minimum = 0;
            progress.Maximum = Math.Max(1, route.Length);
            progress.Background = WinPreserveTheme.Line;
            header.Children.Add(progress);
            stageCard.Child = header;
            stageCard.Padding = new Thickness(10, 7, 10, 8);
            stageCard.CornerRadius = new CornerRadius(7);
            content.Children.Add(stageCard);
        }

        private void ShowProgress(Option option)
        {
            int essentialCount = route.Count(entry => !entry.Advanced);
            int sectionCount = option.Advanced ? route.Length - essentialCount : essentialCount;
            int sectionIndex = option.Advanced ? index - essentialCount + 1 : index + 1;
            sectionTitle.Text = GuideSectionName(option.Advanced);
            sectionTitle.Foreground = option.Advanced ? Copper : WinPreserveTheme.BlueInk;
            stageCard.Background = option.Advanced ? CopperBackground : WinPreserveTheme.Selected;
            sectionPosition.Text = string.Format(Local("{0} de {1} en esta sección", "{0} of {1} in this section"),
                sectionIndex, sectionCount);
            position.Text = string.Format(Local("Opción {0} de {1}", "Option {0} of {1}"), index + 1, route.Length);
            progress.Foreground = sectionTitle.Foreground;
            progress.Value = index + 1;
        }

        internal void KeepMainBehind(Window main)
        {
            const uint noSize = 0x0001;
            const uint noMove = 0x0002;
            const uint noActivate = 0x0010;
            var bottom = new IntPtr(1);
            var handle = new WindowInteropHelper(main).Handle;
            Action lowerMain = delegate
            {
                SetWindowPos(handle, bottom, 0, 0, 0, 0, noSize | noMove | noActivate);
            };
            EventHandler onMainActivated = delegate
            {
                lowerMain();
                Activate();
            };
            EventHandler onMainClosing = delegate { if (!closed) Close(); };
            main.Activated += onMainActivated;
            main.Closed += onMainClosing;
            Activated += delegate { lowerMain(); };
            Closed += delegate
            {
                main.Activated -= onMainActivated;
                main.Closed -= onMainClosing;
                if (main.IsLoaded) main.Activate();
            };
        }

        private async Task Move(int direction)
        {
            if (locateOnly)
            {
                Close();
                return;
            }
            FinishStep();
            EndPage();
            index += direction;
            if (index >= route.Length)
                Close();
            else
                await ShowStep();
        }

        private async Task ShowStep()
        {
            var option = route[index];
            previous.IsEnabled = next.IsEnabled = false;
            next.Content = locateOnly ? Local("Cerrar", "Close") :
                index == route.Length - 1 ? Local("Finalizar", "Finish") : Local("Siguiente", "Next");
            if (locateOnly) next.IsEnabled = true;
            if (!locateOnly) ShowProgress(option);
            detail.Text = Local(option.Name, option.NameEn);
            focusedTarget = false;
            keepTargetInView = option.Id == "tips";
            nextReveal = DateTime.MinValue;
            if (string.IsNullOrEmpty(option.LocatePage))
            {
                if (option.Reference != null) detail.Text += "\n" + option.Reference.Path;
                previous.IsEnabled = index > 0;
                next.IsEnabled = true;
                return;
            }
            await FindControl(option);
            if (closed) return;
            UpdateStep();
            if (controlId == null && !sectionLocated && !option.AppScoped)
                detail.Text += option.Id == "tips"
                    ? Local("\nBusca en Configuración adicional.", "\nLook under Additional settings.")
                    : UsesLocator(option) ? LocatorHint(option)
                    : Local("\nNo se encontró el ajuste.", "\nSetting not found.");
            watch.Start();
            previous.IsEnabled = index > 0;
            next.IsEnabled = true;
        }

        private static bool CanRestore(Option option)
        {
            return RestorableOptions.Contains(option.Id);
        }

        private bool UsesLocator(Option option)
        {
            return locateOnly || !CanRestore(option);
        }

        private void FinishStep()
        {
            var option = route[index];
            if (!UsesLocator(option))
            {
                RecordStep();
                return;
            }
            if (string.IsNullOrEmpty(option.LocatePage)) return;
            bool? optimal = ReadFinalLocatedState(option);
            if (optimal.HasValue) panel.RecordLocatedState(option, optimal);
            else panel.RecordLocatedDetail(option, locatedDetail);
        }

        private static string LocatorHint(Option option)
        {
            if (RequiresAppSelection(option))
                return Local("\nElige la aplicación que quieras revisar.", "\nChoose the app you want to review.");
            return Local("\nBusca el ajuste en la página abierta.", "\nLook for the setting on this page.");
        }

        private static bool RequiresAppSelection(Option option)
        {
            return option.AppScoped;
        }

        private void RecordStep()
        {
            if (!before.HasValue || history == null || history.SavingFailed) return;
            var option = route[index];
            bool? final;
            string identity;
            if (TryReadToggle(FindToggle(nativeVisit.Handle, option), out final, out identity) && identity == controlId)
                RecordChange(option, final.Value);
        }

        private void RecordChange(Option option, bool final)
        {
            if (!before.HasValue || history.SavingFailed || final == before.Value) return;
            bool initial = before.Value;

            var saved = session.Changes.FirstOrDefault(item => item.Id == option.Id);
            if (saved != null && (saved.After != initial || saved.AutomationId != controlId))
            {
                before = null;
                return;
            }
            before = final;
            if (saved == null)
                session.Changes.Add(new GuidedChange { Id = option.Id, AutomationId = controlId, Before = initial, After = final });
            else if (final == saved.Before)
                session.Changes.Remove(saved);
            else
                saved.After = final;

            if (!history.Sessions.Contains(session) && session.Changes.Count > 0) history.Sessions.Add(session);
            if (session.Changes.Count == 0) history.Sessions.Remove(session);
            if (!history.Save()) detail.Text += Local("\nNo se pudo guardar el historial.", "\nCould not save the history.");
        }

        internal static async Task<int> RestoreChanges(VisualOptimizationPanel panel, GuidedHistory history, GuidedSession item)
        {
            int restored = 0;
            foreach (var change in item.Changes.ToArray().Reverse())
            {
                if (!panel.IsLoaded) break;
                var option = Options.FirstOrDefault(candidate => candidate.Id == change.Id);
                if (option == null || !CanRestore(option) || change.Before == change.After) continue;
                if (!IsResolved(OptimizationAnalysis.Observe(option.Id, panel.windowsBuild, panel.readValue))) continue;
                using (var visit = new NativeSettingsVisit())
                {
                    try
                    {
                        visit.Open(panel.openSettings, option.Settings);
                        var control = await visit.FindControl(option, false, () => !panel.IsLoaded);
                        bool? current;
                        string identity;
                        if (!panel.IsLoaded || !TryReadToggle(control, out current, out identity) ||
                            current != change.After || identity != change.AutomationId)
                            continue;
                        ((TogglePattern)control.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                        for (int attempt = 0; attempt < 12; attempt++)
                        {
                            await Task.Delay(150);
                            var verified = FindToggle(visit.Handle, option);
                            if (!TryReadToggle(verified, out current, out identity) ||
                                current != change.Before || identity != change.AutomationId)
                                continue;
                            item.Changes.Remove(change);
                            if (item.Changes.Count == 0) history.Sessions.Remove(item);
                            restored++;
                            if (!history.Save()) return restored;
                            break;
                        }
                    }
                    catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
                }
            }
            return restored;
        }

        internal static bool CanVerifyInSettings(Option option)
        {
            if (option.AppScoped || option.AlternateLocator != null || string.IsNullOrEmpty(option.LocatePage))
                return false;
            string action = RecommendedAction(option);
            return action == "Off" || action == "On" || action == "Never" || action == "Picture" ||
                action == "Classic" || action == "Seleccionar" || CanReadCurrentValue(option);
        }

        internal static async Task VerifyPendingControls(VisualOptimizationPanel panel, Option[] candidates)
        {
            foreach (var group in candidates.GroupBy(option => option.LocatePage))
            {
                if (!panel.IsLoaded) return;
                var pending = group.ToList();
                using (var visit = new NativeSettingsVisit())
                {
                    try
                    {
                        visit.Open(panel.openSettings, group.Key);
                        for (int attempt = 0; attempt < 3 && pending.Count > 0; attempt++)
                        {
                            await Task.Delay(500);
                            if (!panel.IsLoaded) return;
                            visit.Track();
                            if (visit.Handle == IntPtr.Zero) continue;
                            IntPtr handle = visit.Handle;
                            var snapshot = pending.ToArray();
                            var query = Task.Run(() => ReadPageControls(handle, snapshot));
                            if (await Task.WhenAny(query, Task.Delay(1100)) != query) break;
                            foreach (var reading in await query)
                            {
                                if (reading.Optimal.HasValue)
                                    panel.RecordLocatedState(reading.Option, reading.Optimal, refresh: false);
                                else
                                    panel.RecordLocatedDetail(reading.Option, reading.Detail, refresh: false);
                                pending.Remove(reading.Option);
                            }
                        }
                    }
                    catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
                }
            }
        }

        private sealed class PageReading
        {
            internal Option Option;
            internal bool? Optimal;
            internal string Detail;
        }

        private static List<PageReading> ReadPageControls(IntPtr handle, Option[] options)
        {
            var readings = new List<PageReading>();
            foreach (var option in options)
            {
                try
                {
                    var control = FindNativeControl(handle, option, true);
                    if (control == null)
                    {
                        RevealSettingsGroup(handle, option);
                        continue;
                    }
                    bool? optimal = ReadLocatedState(handle, option, control);
                    string detail = optimal.HasValue ? null : ReadCurrentValue(handle, option, control);
                    if (optimal.HasValue || !string.IsNullOrEmpty(detail))
                        readings.Add(new PageReading { Option = option, Optimal = optimal, Detail = detail });
                }
                catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
            }
            return readings;
        }

        private async Task<AutomationElement> FindControl(Option option)
        {
            var previousVisit = panel.settingsVisit;
            bool trackVisit = locateOnly && panel.observations != null;
            if (trackVisit) panel.BeginSettingsVisit();
            try
            {
                nativeVisit.Open(panel.openSettings, UsesLocator(option) ? option.LocatePage : option.Settings);
                if (trackVisit) panel.settingsPoll.Start();
            }
            catch (Win32Exception)
            {
                if (trackVisit) panel.settingsVisit = previousVisit;
                return null;
            }

            return await nativeVisit.FindControl(option, UsesLocator(option), () => closed);
        }

        private sealed class NativeSettingsVisit : IDisposable
        {
            private HashSet<IntPtr> existing;
            private bool edge;
            internal IntPtr Handle { get; private set; }

            internal void Open(Action<string> openSettings, string page)
            {
                edge = page.StartsWith("edge://", StringComparison.Ordinal);
                var before = edge ? EdgeWindows() : SettingsWindows();
                openSettings(edge ? page : "ms-settings:" + page);
                existing = before;
            }

            internal async Task<AutomationElement> FindControl(Option option, bool locator, Func<bool> cancelled)
            {
                bool requiresApp = locator && RequiresAppSelection(option);
                for (int attempt = 0; attempt < (requiresApp ? 1 : 26); attempt++)
                {
                    await Task.Delay(120);
                    if (cancelled()) return null;
                    Track();
                    if (requiresApp) return null;
                    if (locator && option.Id == "device-usage" && !DeviceUsageBounds(Handle).IsEmpty) return null;
                    var control = FindPageToggle(option, locator);
                    if (control != null) return control;
                }
                return null;
            }

            internal AutomationElement FindPageToggle(Option option, bool locator)
            {
                var control = FindNativeControl(Handle, option, locator);
                if (control == null && Handle != IntPtr.Zero)
                    RevealSettingsGroup(Handle, option);
                return control;
            }

            internal void Track()
            {
                if (existing == null) return;
                var foreground = GetForegroundWindow();
                var current = edge ? EdgeWindows() : SettingsWindows();
                if (edge) current.ExceptWith(existing);
                var candidate = current.Contains(foreground) ? foreground : current.Contains(Handle) ? Handle :
                    current.FirstOrDefault(h => !existing.Contains(h));
                if (candidate == IntPtr.Zero && current.Count == 1) candidate = current.First();
                Handle = candidate;
            }

            public void Dispose()
            {
                if (existing != null && Handle != IntPtr.Zero && !existing.Contains(Handle) &&
                    (edge ? EdgeWindows().Contains(Handle) && CanCloseEdgeSettings(Handle) :
                        SettingsWindows().Contains(Handle)))
                    PostMessage(Handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                Handle = IntPtr.Zero;
                existing = null;
            }
        }

        private void UpdateStep()
        {
            var option = route[index];
            if (UsesLocator(option))
            {
                UpdateLocation(option);
                return;
            }
            if (controlId == null) nativeVisit.Track();
            var control = controlId == null ? nativeVisit.FindPageToggle(option, locateOnly) : FindToggle(nativeVisit.Handle, option);
            bool? on;
            string identity;
            if (!TryReadToggle(control, out on, out identity) || (controlId != null && identity != controlId))
            {
                HideOutline();
                return;
            }
            if (controlId == null)
            {
                before = on;
                controlId = identity;
                highlightStarted = DateTime.UtcNow;
                detail.Text = Local(option.Name, option.NameEn);
            }
            else
            {
                if (before.HasValue && before.Value != on.Value) keepTargetInView = false;
                RecordChange(option, on.Value);
            }
            var foreground = GetForegroundWindow();
            if (foreground != nativeVisit.Handle && foreground != new WindowInteropHelper(this).Handle)
            {
                HideOutline();
                return;
            }
            try
            {
                DateTime now = DateTime.UtcNow;
                if (!focusedTarget && foreground == nativeVisit.Handle)
                {
                    focusedTarget = true;
                    FocusTarget(control);
                    nextReveal = now.AddMilliseconds(500);
                }
                var bounds = RowBounds(control);
                var elapsed = (now - highlightStarted).TotalMilliseconds;
                if (bounds.IsEmpty && keepTargetInView && foreground == nativeVisit.Handle &&
                    elapsed < 8000 && now >= nextReveal)
                {
                    nextReveal = now.AddMilliseconds(500);
                    ScrollTargetIntoView(control);
                }
                if (bounds.IsEmpty || (on.Value && elapsed < 2500 && (int)(elapsed / 500) % 2 == 1))
                    HideOutline();
                else
                    DrawOutline(bounds, !on.Value);
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; HideOutline(); }
        }

        private void UpdateLocation(Option option)
        {
            if (option.AppScoped)
            {
                UpdateAppSetting(option);
                return;
            }
            if (controlId == null) nativeVisit.Track();
            var foreground = GetForegroundWindow();
            if (foreground != nativeVisit.Handle && foreground != new WindowInteropHelper(this).Handle)
            {
                HideOutline();
                return;
            }
            if (option.Id == "device-usage")
            {
                var section = DeviceUsageBounds(nativeVisit.Handle);
                if (!section.IsEmpty)
                {
                    sectionLocated = true;
                    detail.Text = Local(option.Name, option.NameEn);
                    DrawOutline(section, null);
                }
                else HideOutline();
                return;
            }
            var target = nativeVisit.FindPageToggle(option, true);
            if (target == null)
            {
                HideOutline();
                return;
            }
            try
            {
                if (controlId == null) highlightStarted = DateTime.UtcNow;
                controlId = target.Current.AutomationId;
                bool? optimal = ReadLocatedState(nativeVisit.Handle, option, target);
                if (optimal.HasValue) locatedOptimal = optimal;
                locatedDetail = ReadCurrentValue(nativeVisit.Handle, option, target);
                detail.Text = Local(option.Name, option.NameEn);
                DateTime now = DateTime.UtcNow;
                if (!focusedTarget && foreground == nativeVisit.Handle)
                {
                    focusedTarget = true;
                    FocusTarget(target);
                    nextReveal = now.AddMilliseconds(500);
                }
                var bounds = RowBounds(target, locator: true);
                if (bounds.IsEmpty && keepTargetInView && foreground == nativeVisit.Handle &&
                    (now - highlightStarted).TotalSeconds < 8 && now >= nextReveal)
                {
                    nextReveal = now.AddMilliseconds(500);
                    ScrollTargetIntoView(target);
                }
                if (bounds.IsEmpty) HideOutline();
                else DrawOutline(bounds, optimal);
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; HideOutline(); }
        }

        private void UpdateAppSetting(Option option)
        {
            var fallback = Local(option.Name, option.NameEn) + LocatorHint(option);
            try
            {
                nativeVisit.Track();
                var target = AutomationElement.FocusedElement;
                if (nativeVisit.Handle == IntPtr.Zero || GetForegroundWindow() != nativeVisit.Handle || target == null ||
                    !IsSettingsProcess(target.Current.ProcessId) || !IsAppSetting(option, target))
                {
                    if (detail.Text != fallback) detail.Text = fallback;
                    return;
                }
                bool? on = ToggleStateOf(target);
                string state = on.HasValue ? (on.Value ? Local("Activado", "On") : Local("Desactivado", "Off")) : null;
                object pattern;
                if (state == null && option.Id == "per-app-background" &&
                    target.TryGetCurrentPattern(SelectionPattern.Pattern, out pattern))
                {
                    var selection = ((SelectionPattern)pattern).Current.GetSelection();
                    if (selection.Length == 1) state = selection[0].Current.Name;
                }
                if (string.IsNullOrEmpty(state)) return;
                var name = target.Current.Name;
                detail.Text = (string.IsNullOrEmpty(name) ? Local(option.Name, option.NameEn) : name) + "\n" + state;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
        }

        private static bool IsAppSetting(Option option, AutomationElement control)
        {
            string automationId = control.Current.AutomationId;
            if (option.Id == "per-app-background")
                return control.Current.ControlType == ControlType.ComboBox &&
                    (automationId.IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    string.Equals(control.Current.Name, option.Reference.Name, StringComparison.OrdinalIgnoreCase));
            int processId = control.Current.ProcessId;
            var tree = TreeWalker.RawViewWalker;
            string capability = AppCapabilityFor(option.Id);
            for (var node = control; node != null; node = tree.GetParent(node))
            {
                var current = node.Current;
                if (current.ProcessId != processId) break;
                string id = current.AutomationId;
                if (option.Id == "startup-apps")
                {
                    if (id.IndexOf("Startup", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                else if (capability != null &&
                    id.StartsWith("SystemSettings_CapabilityAccess_" + capability + "_", StringComparison.Ordinal) &&
                    id.EndsWith("AppList_ItemsControl", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static string AppCapabilityFor(string id)
        {
            switch (id)
            {
                case "account-info-access": return "AccountInfo";
                case "call-history-access": return "PhoneCallHistory";
                case "messaging-access": return "Messaging";
                case "phone-calls-access": return "PhoneCall";
                case "documents-access": return "Documents";
                case "downloads-access": return "DownloadsFolder";
                case "pictures-access": return "Pictures";
                case "videos-access": return "Videos";
                case "music-access": return "MusicLibrary";
                case "radios-access": return "Radios";
                case "other-devices-access": return "BluetoothSync";
                default: return null;
            }
        }

        private static bool? LocateOptimalState(Option option, AutomationElement control)
        {
            string action = RecommendedAction(option);
            if (action == "On" || action == "Off")
            {
                bool? on = ToggleStateOf(control);
                return on.HasValue ? (bool?)(on.Value == (action == "On")) : null;
            }
            object pattern;
            if ((action == "Seleccionar" || (action == "Classic" && control.Current.ControlType == ControlType.RadioButton)) &&
                control.Current.IsEnabled &&
                control.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                return ((SelectionItemPattern)pattern).Current.IsSelected;
            string[] labels = null;
            switch (action)
            {
                case "Never": labels = new[] { "Never", "Nunca" }; break;
                case "Picture": labels = new[] { "Picture", "Imagen" }; break;
                case "Classic": labels = new[] { "Classic", "Clásico", "Clásica" }; break;
            }
            if (labels != null && control.Current.IsEnabled &&
                control.Current.ControlType == ControlType.ComboBox &&
                control.TryGetCurrentPattern(SelectionPattern.Pattern, out pattern))
            {
                var selected = ((SelectionPattern)pattern).Current.GetSelection();
                if (selected.Length == 1 && !string.IsNullOrEmpty(selected[0].Current.Name))
                    return labels.Contains(selected[0].Current.Name, StringComparer.OrdinalIgnoreCase);
            }
            return null;
        }

        private static bool? ReadLocatedState(IntPtr handle, Option option, AutomationElement control)
        {
            if (option.Id == "bing" && control.Current.AutomationId == "Microsoft.BingSearch_8wekyb3d8bbwe!App_ToggleSwitch" &&
                !control.Current.IsEnabled)
            {
                var general = FindExactSetting(AutomationElement.FromHandle(handle),
                    "SystemSettings_Search_GlobalWebSearchToggle_ToggleSwitch");
                return ToggleStateOf(general) == false ? (bool?)true : null;
            }
            if (option.Id == "recent-files" && IsSplitRecentFilesControl(control.Current.AutomationId))
            {
                var window = AutomationElement.FromHandle(handle);
                var files = FindExactSetting(window, "SystemSettings_Start_ShowSuggestedFiles_CheckBox");
                var jumpLists = FindExactSetting(window, "SystemSettings_Start_ShowJumpLists_ToggleSwitch");
                bool? first = ToggleStateOf(files);
                bool? second = ToggleStateOf(jumpLists);
                return first.HasValue && second.HasValue ? (bool?)(!first.Value && !second.Value) : null;
            }
            return LocateOptimalState(option, control);
        }

        private static bool IsSplitRecentFilesControl(string id)
        {
            return id == "SystemSettings_Start_ShowSuggestedFiles_CheckBox" ||
                id == "SystemSettings_Start_ShowJumpLists_ToggleSwitch";
        }

        private static string RecommendedAction(Option option)
        {
            if (option.LocatorReference != null) return option.LocatorReference.Action;
            if (CanRestore(option) || option.Id == "bing" ||
                option.Id == "edge-startup" || option.Id == "edge-background")
                return "Off";
            return null;
        }

        private static bool CanReadCurrentValue(Option option)
        {
            return option.Id == "gpu-scheduling" || option.Id == "recall-storage" ||
                option.Id == "recall-retention" || option.Id == "index-locations";
        }

        private static string ReadCurrentValue(IntPtr handle, Option option, AutomationElement control)
        {
            if (!CanReadCurrentValue(option) || !control.Current.IsEnabled) return null;
            if (option.Id == "index-locations")
            {
                var window = AutomationElement.FromHandle(handle);
                var list = window.FindFirst(TreeScope.Descendants, new PropertyCondition(
                    AutomationElement.AutomationIdProperty, "SystemSettings_Cortana_WindowsSearch_ExclusionList_ItemsControl"));
                if (list == null || !IsSettingsProcess(list.Current.ProcessId)) return null;
                int visibleEntries = list.FindAll(TreeScope.Children, new PropertyCondition(
                    AutomationElement.ControlTypeProperty, ControlType.ListItem)).Count;
                return visibleEntries == 0 ? null : string.Format(
                    Local("Exclusiones expuestas en la búsqueda mejorada: {0}.", "Exclusions exposed for enhanced search: {0}."),
                    visibleEntries);
            }
            bool? on = ToggleStateOf(control);
            if (option.Id == "gpu-scheduling" && on.HasValue)
                return on.Value ? Local("Activado", "On") : Local("Desactivado", "Off");
            object pattern;
            if (control.TryGetCurrentPattern(SelectionPattern.Pattern, out pattern))
            {
                var selection = ((SelectionPattern)pattern).Current.GetSelection();
                if (selection.Length == 1) return selection[0].Current.Name;
            }
            if (control.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                return ((ValuePattern)pattern).Current.Value;
            return null;
        }

        private bool? ReadFinalLocatedState(Option option)
        {
            try
            {
                var target = FindNativeControl(nativeVisit.Handle, option, true);
                if (target != null && (target.Current.AutomationId == controlId ||
                    (option.Id == "recent-files" && IsSplitRecentFilesControl(controlId) &&
                        IsSplitRecentFilesControl(target.Current.AutomationId))))
                {
                    locatedDetail = ReadCurrentValue(nativeVisit.Handle, option, target);
                    return ReadLocatedState(nativeVisit.Handle, option, target);
                }
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
            return locatedOptimal;
        }

        private static void RevealSettingsGroup(IntPtr handle, Option option)
        {
            if (option.Id != "tips" && option.Id != "diagnostic-data-viewer" && option.Id != "search-index-mode") return;
            try
            {
                var page = AutomationElement.FromHandle(handle);
                AutomationElement group;
                if (option.Id == "diagnostic-data-viewer")
                {
                    var stateLabel = page.FindFirst(TreeScope.Descendants, new PropertyCondition(
                        AutomationElement.AutomationIdProperty, "SystemSettings_Privacy_Telemetry_Viewer_Header_ValueTextBlock"));
                    group = stateLabel == null ? null : FindAncestor(stateLabel, ControlType.Group);
                }
                else
                    group = option.Id == "tips" ? FindNamedGroup(page, "Configuración adicional", "Additional settings") :
                        FindNamedGroup(page, "Buscar mis archivos", "Find my files");
                if (group == null || !IsSettingsProcess(group.Current.ProcessId)) return;
                var buttons = group.FindAll(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ClassNameProperty, "ExpanderToggleButton"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "EntityItemButton")));
                object pattern;
                if (buttons.Count != 1 || !buttons[0].Current.IsEnabled ||
                    !buttons[0].TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern)) return;
                var expander = (ExpandCollapsePattern)pattern;
                if (expander.Current.ExpandCollapseState != ExpandCollapseState.Collapsed) return;
                object scroll;
                if (buttons[0].Current.IsOffscreen && buttons[0].TryGetCurrentPattern(ScrollItemPattern.Pattern, out scroll))
                    ((ScrollItemPattern)scroll).ScrollIntoView();
                expander.Expand();
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
        }

        private static AutomationElement FindNamedGroup(AutomationElement page, string spanish, string english)
        {
            var groups = page.FindAll(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
                new OrCondition(new PropertyCondition(AutomationElement.NameProperty, spanish),
                    new PropertyCondition(AutomationElement.NameProperty, english))));
            return groups.Count == 1 ? groups[0] : null;
        }

        private static AutomationElement FindAncestor(AutomationElement control, ControlType type)
        {
            int processId = control.Current.ProcessId;
            var walker = TreeWalker.RawViewWalker;
            for (var node = walker.GetParent(control); node != null; node = walker.GetParent(node))
            {
                if (node.Current.ProcessId != processId) return null;
                if (node.Current.ControlType == type) return node;
            }
            return null;
        }

        private static void FocusTarget(AutomationElement control)
        {
            try
            {
                if (control.Current.IsOffscreen) ScrollTargetIntoView(control);
                if (control.Current.IsKeyboardFocusable)
                    control.SetFocus();
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
        }

        private static void ScrollTargetIntoView(AutomationElement control)
        {
            object pattern;
            if (control.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pattern))
                ((ScrollItemPattern)pattern).ScrollIntoView();
        }

        private static Rect RowBounds(AutomationElement control, bool locator = false)
        {
            var current = control.Current;
            if (current.IsOffscreen || current.BoundingRectangle.IsEmpty) return Rect.Empty;
            Rect controlBounds = current.BoundingRectangle;
            Rect locatorRow = Rect.Empty;
            var walker = TreeWalker.RawViewWalker;
            for (var parent = walker.GetParent(control); parent != null; parent = walker.GetParent(parent))
            {
                var row = parent.Current;
                if (row.ProcessId != current.ProcessId) break;
                var bounds = row.BoundingRectangle;
                if (locator && row.ClassName == "ScrollViewer" && row.AutomationId == "ItemsControlScrollViewer")
                {
                    if (locatorRow.IsEmpty) locatorRow = FlatSettingsRow(control, parent);
                    break;
                }
                if (row.ControlType == ControlType.Group && row.Name == current.Name && !row.IsOffscreen &&
                    bounds.Contains(controlBounds))
                    return bounds;
                if (locator && locatorRow.IsEmpty && !row.IsOffscreen && bounds.Contains(controlBounds) &&
                    bounds.Width >= 1.5 * controlBounds.Width && bounds.Height <= Math.Max(90, 2 * controlBounds.Height))
                    locatorRow = bounds;
            }
            if (!locatorRow.IsEmpty) return locatorRow;
            return locator || current.ControlType == ControlType.CheckBox ? controlBounds : Rect.Empty;
        }

        private static Rect FlatSettingsRow(AutomationElement control, AutomationElement viewport)
        {
            var current = control.Current;
            if (string.IsNullOrEmpty(current.Name)) return Rect.Empty;
            var walker = TreeWalker.RawViewWalker;
            var bounds = current.BoundingRectangle;
            // Some pages expose the title, description and switch as siblings instead of a row.
            var row = bounds;
            bool foundTitle = false;
            for (var sibling = walker.GetPreviousSibling(control); sibling != null; sibling = walker.GetPreviousSibling(sibling))
            {
                var item = sibling.Current;
                var rect = item.BoundingRectangle;
                if (item.IsOffscreen || rect.IsEmpty || Math.Abs(rect.Top - bounds.Top) > 1.5 * bounds.Height ||
                    (item.ControlType != ControlType.Text && item.ControlType != ControlType.Hyperlink))
                    break;
                row.Union(rect);
                if (item.ControlType == ControlType.Text && item.Name == current.Name)
                {
                    foundTitle = true;
                    break;
                }
            }
            if (!foundTitle) return Rect.Empty;

            var padding = Math.Max(4, bounds.Height / 8);
            row.Inflate(padding, padding);
            var peers = viewport.FindAll(TreeScope.Children, new PropertyCondition(
                AutomationElement.ControlTypeProperty, ControlType.Group));
            foreach (AutomationElement peer in peers)
            {
                var band = peer.Current.BoundingRectangle;
                if (band.IsEmpty || band.Left > row.Left || band.Right < row.Right ||
                    band.Right - row.Right > 5 * padding) continue;
                row = new Rect(band.Left, row.Top, band.Width, row.Height);
                break;
            }
            row.Intersect(viewport.Current.BoundingRectangle);
            return row;
        }

        private static Rect DeviceUsageBounds(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return Rect.Empty;
            try
            {
                var window = AutomationElement.FromHandle(handle);
                var first = FindExactSetting(window, "developer_ToggleSwitch");
                var second = FindExactSetting(window, "gaming_ToggleSwitch");
                if (first == null || second == null) return Rect.Empty;
                var list = FindAncestor(first, ControlType.List);
                var otherList = FindAncestor(second, ControlType.List);
                if (list == null || otherList == null || !Automation.Compare(list, otherList) || list.Current.IsOffscreen)
                    return Rect.Empty;
                var bounds = list.Current.BoundingRectangle;
                var viewport = FindAncestor(list, ControlType.Pane);
                if (viewport != null) bounds.Intersect(viewport.Current.BoundingRectangle);
                return bounds;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return Rect.Empty; }
        }

        private void DrawOutline(Rect bounds, bool? optimal)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            if (outline == null)
            {
                outlineBorder = new Border { BorderThickness = new Thickness(4) };
                outline = new Window
                {
                    WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
                    ShowActivated = false, ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
                    Width = 10, Height = 10, Content = outlineBorder
                };
                var native = new WindowInteropHelper(outline).EnsureHandle();
                SetWindowLong(native, -20, GetWindowLong(native, -20) | 0x08000020);
            }
            outlineBorder.BorderBrush = !optimal.HasValue ? WinPreserveTheme.Blue :
                optimal.Value ? System.Windows.Media.Brushes.ForestGreen : System.Windows.Media.Brushes.Red;
            if (!outline.IsVisible) outline.Show();
            IntPtr handle = new WindowInteropHelper(outline).EnsureHandle();
            SetWindowPos(handle, new WindowInteropHelper(this).Handle, (int)bounds.X, (int)bounds.Y,
                (int)bounds.Width, (int)bounds.Height, 0x0010);
        }

        private void HideOutline()
        {
            if (outline != null && outline.IsVisible) outline.Hide();
        }

        private void CloseOutline()
        {
            if (outline == null) return;
            outline.Close();
            outline = null;
            outlineBorder = null;
        }

        private void EndPage()
        {
            watch.Stop();
            before = null;
            locatedOptimal = null;
            locatedDetail = null;
            sectionLocated = false;
            controlId = null;
            CloseOutline();
            nativeVisit.Dispose();
        }

        private static bool? ToggleStateOf(AutomationElement control)
        {
            try
            {
                object pattern;
                if (control == null || !control.Current.IsEnabled ||
                    !control.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) return null;
                var value = ((TogglePattern)pattern).Current.ToggleState;
                return value == ToggleState.Indeterminate ? (bool?)null : value == ToggleState.On;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return null; }
        }

        private static bool TryReadToggle(AutomationElement control, out bool? value, out string identity)
        {
            value = ToggleStateOf(control);
            identity = null;
            if (!value.HasValue) return false;
            try
            {
                identity = control.Current.AutomationId;
                return true;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return false; }
        }

        private static AutomationElement FindToggle(IntPtr handle, Option option)
        {
            return FindNativeControl(handle, option, false);
        }

        private static AutomationElement FindNativeControl(IntPtr handle, Option option, bool locator)
        {
            if (handle == IntPtr.Zero) return null;
            try
            {
                var reference = option.LocatorReference;
                if (locator && RequiresAppSelection(option)) return null;
                var window = AutomationElement.FromHandle(handle);
                bool edge = option.LocatePage.StartsWith("edge://", StringComparison.Ordinal);
                if (edge && !IsEdgeSettingsPage(window)) return null;
                if (locator && option.Id == "bing")
                {
                    var bing = FindExactSetting(window, "Microsoft.BingSearch_8wekyb3d8bbwe!App_ToggleSwitch");
                    if (bing != null) return bing;
                }
                if (locator && option.Id == "search-index-mode")
                {
                    var group = FindNamedGroup(window, "Buscar mis archivos", "Find my files");
                    if (group == null) return null;
                    var label = group.FindFirst(TreeScope.Descendants, new AndCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                        new OrCondition(new PropertyCondition(AutomationElement.NameProperty, "Clásico"),
                            new PropertyCondition(AutomationElement.NameProperty, "Classic"))));
                    return label == null ? null : FindAncestor(label, ControlType.RadioButton);
                }
                if (locator && option.Id == "recent-files")
                {
                    var files = FindExactSetting(window, "SystemSettings_Start_ShowSuggestedFiles_CheckBox");
                    var jumpLists = FindExactSetting(window, "SystemSettings_Start_ShowJumpLists_ToggleSwitch");
                    if (files != null && jumpLists != null)
                        return ToggleStateOf(files) == false && ToggleStateOf(jumpLists) == true ? jumpLists : files;
                }
                if (locator && reference != null && !string.IsNullOrEmpty(reference.AutomationId))
                {
                    var exact = FindExactSetting(window, reference.AutomationId);
                    if (exact != null) return exact;
                }
                var labels = OptimizationScreenReader.Labels(option.Id) ?? new string[0];
                if (locator && reference != null)
                    labels = labels.Concat(new[] { reference.Name, reference.Variant })
                        .Where(label => !string.IsNullOrEmpty(label)).Distinct().ToArray();
                var names = labels
                    .Select(label => (System.Windows.Automation.Condition)new PropertyCondition(AutomationElement.NameProperty,
                        label, PropertyConditionFlags.IgnoreCase)).ToList();
                if (option.Id == "game-capture")
                    names.Add(new PropertyCondition(AutomationElement.AutomationIdProperty,
                        "SystemSettings_Gaming_BackgroundRecording_Toggle_ToggleSwitch"));
                if (option.Id == "tips")
                    names.Add(new PropertyCondition(AutomationElement.AutomationIdProperty,
                        "SystemSettings_Notifications_WindowsTipEnabled_CheckBox"));
                if (names.Count == 0) return null;
                var condition = names.Count == 1 ? names[0] : new OrCondition(names.ToArray());
                var controls = window.FindAll(TreeScope.Descendants, condition);
                var matches = controls.Cast<AutomationElement>().Where(control =>
                    IsProcess(control.Current.ProcessId, edge ? "msedge" : "SystemSettings") &&
                    (locator ? IsSettingControl(control, exactId: false) : ToggleStateOf(control).HasValue)).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return null; }
        }

        private static AutomationElement FindExactSetting(AutomationElement window, string automationId)
        {
            var matches = window.FindAll(TreeScope.Descendants, new PropertyCondition(
                AutomationElement.AutomationIdProperty, automationId));
            var settingsControls = matches.Cast<AutomationElement>().Where(control =>
                IsSettingsProcess(control.Current.ProcessId) && IsSettingControl(control, exactId: true)).ToArray();
            return settingsControls.Length == 1 ? settingsControls[0] : null;
        }

        private static bool IsSettingControl(AutomationElement control, bool exactId)
        {
            var type = control.Current.ControlType;
            return type == ControlType.CheckBox || type == ControlType.RadioButton || type == ControlType.ComboBox ||
                (exactId && (type == ControlType.Button || type == ControlType.Group)) || type == ControlType.Slider ||
                control.GetSupportedPatterns().Any(pattern => pattern == TogglePattern.Pattern);
        }

        private static bool IsAutomationFailure(Exception ex)
        {
            return ex is InvalidOperationException || ex is ElementNotAvailableException || ex is ElementNotEnabledException ||
                ex is ArgumentException || ex is COMException || ex is System.ComponentModel.Win32Exception;
        }

        private static bool IsSettingsProcess(int id)
        {
            return IsProcess(id, "SystemSettings");
        }

        private static bool IsProcess(int id, string name)
        {
            using (var process = Process.GetProcessById(id))
                return string.Equals(process.ProcessName, name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEdgeSettingsPage(AutomationElement window)
        {
            try
            {
                var address = window.FindFirst(TreeScope.Descendants, new PropertyCondition(
                    AutomationElement.AutomationIdProperty, "addressEditBox"));
                object pattern;
                if (address == null || !address.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                    return false;
                var value = (((ValuePattern)pattern).Current.Value ?? "").TrimEnd('/');
                return value.Equals("edge://settings/system/manageSystem", StringComparison.OrdinalIgnoreCase) ||
                    value.Equals("edge://settings/system", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return false; }
        }

        private static bool CanCloseEdgeSettings(IntPtr handle)
        {
            try
            {
                var window = AutomationElement.FromHandle(handle);
                return IsEdgeSettingsPage(window) && window.FindAll(TreeScope.Descendants, new PropertyCondition(
                    AutomationElement.ControlTypeProperty, ControlType.TabItem)).Count == 1;
            }
            catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; return false; }
        }

        private static HashSet<IntPtr> EdgeWindows()
        {
            var handles = new HashSet<IntPtr>();
            EnumWindows(delegate(IntPtr handle, IntPtr unused)
            {
                if (!IsWindowVisible(handle)) return true;
                int id;
                GetWindowThreadProcessId(handle, out id);
                try { if (IsProcess(id, "msedge")) handles.Add(handle); }
                catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
                return true;
            }, IntPtr.Zero);
            return handles;
        }

        private static HashSet<IntPtr> SettingsWindows()
        {
            var handles = new HashSet<IntPtr>();
            EnumWindows(delegate(IntPtr handle, IntPtr unused)
            {
                if (!IsWindowVisible(handle)) return true;
                int id;
                GetWindowThreadProcessId(handle, out id);
                try
                {
                    if (IsSettingsProcess(id) || IsSettingsFrame(handle, id))
                        handles.Add(handle);
                }
                catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
                return true;
            }, IntPtr.Zero);
            return handles;
        }

        private static bool IsSettingsFrame(IntPtr handle, int id)
        {
            using (var process = Process.GetProcessById(id))
                if (!string.Equals(process.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    return false;
            bool found = false;
            EnumChildWindows(handle, delegate(IntPtr child, IntPtr unused)
            {
                int childId;
                GetWindowThreadProcessId(child, out childId);
                try { found = IsSettingsProcess(childId); }
                catch (Exception ex) { if (!IsAutomationFailure(ex)) throw; }
                return !found;
            }, IntPtr.Zero);
            return found;
        }

        private delegate bool EnumWindowCallback(IntPtr handle, IntPtr unused);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr unused);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowCallback callback, IntPtr unused);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out int processId);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr handle, int index, int value);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
