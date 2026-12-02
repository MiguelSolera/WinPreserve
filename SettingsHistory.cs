using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class VisualOptimizationPanel
{
    private SettingsHistoryView historyView;

    private TabItem SettingsHistoryTab()
    {
        var page = new SettingsHistoryView(this);
        historyView = page;
        var tab = new TabItem
        {
            Header = Local("Mostrar configuraciones", "Show configurations"),
            Content = page,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs args)
        {
            if (args.Source == tabs && tabs.SelectedItem == tab) page.Refresh();
        };
        return tab;
    }

    private sealed class GuidedHistory : IDisposable
    {
        private static readonly string PathName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinPreserve", "guided-settings.json");
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private readonly FileStream historyLock;

        internal List<GuidedSession> Sessions { get; private set; }
        internal bool SavingFailed { get; private set; }

        internal GuidedHistory()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            historyLock = new FileStream(PathName + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try { Sessions = ReadSessions(serializer); }
            catch
            {
                historyLock.Dispose();
                throw;
            }
        }

        internal static List<GuidedSession> ReadSnapshot()
        {
            return ReadSessions(new JavaScriptSerializer());
        }

        private static List<GuidedSession> ReadSessions(JavaScriptSerializer serializer)
        {
            if (!File.Exists(PathName)) return new List<GuidedSession>();
            List<GuidedSession> sessions;
            using (var stream = new FileStream(PathName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var input = new StreamReader(stream))
                sessions = serializer.Deserialize<List<GuidedSession>>(input.ReadToEnd());
            if (sessions == null || sessions.Any(item => item == null || item.Changes == null || item.Changes.Any(change => change == null)))
                throw new InvalidOperationException();
            return sessions;
        }

        internal bool Save()
        {
            string temporary = PathName + ".tmp";
            try
            {
                File.WriteAllText(temporary, serializer.Serialize(Sessions));
                if (File.Exists(PathName)) File.Replace(temporary, PathName, null);
                else File.Move(temporary, PathName);
                return true;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                SavingFailed = true;
                return false;
            }
        }

        public void Dispose()
        {
            historyLock.Dispose();
        }

    }

    private sealed class SettingsHistoryView : DockPanel
    {
        private readonly VisualOptimizationPanel panel;
        private readonly TextBlock status = Text("");
        private readonly StackPanel sessions = new StackPanel { Margin = new Thickness(12) };

        internal SettingsHistoryView(VisualOptimizationPanel panel)
        {
            this.panel = panel;
            Background = WinPreserveTheme.Panel;
            status.Margin = new Thickness(12, 10, 12, 0);
            DockPanel.SetDock(status, Dock.Top);
            Children.Add(status);
            Children.Add(new ScrollViewer { Content = sessions, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }

        internal void Refresh(string message = "")
        {
            if (panel.restoringSettingsHistory)
            {
                status.Text = Local("Restableciendo los ajustes…", "Restoring settings…");
                return;
            }
            status.Text = message;
            sessions.Children.Clear();
            if (panel.guide != null)
            {
                sessions.Children.Add(Text(Local("Cierra la guía para consultar el historial.",
                    "Close the guide to view the history.")));
                return;
            }

            try
            {
                var history = GuidedHistory.ReadSnapshot();
                if (history.Count == 0)
                    sessions.Children.Add(Text(Local("Todavía no hay cambios guardados.", "No saved changes yet.")));
                foreach (var item in history.OrderByDescending(item => item.StartedUtc))
                    AddSession(item);
            }
            catch (Exception ex)
            {
                if (!IsHistoryError(ex)) throw;
                status.Text = Local("No se pudo leer el historial local.", "Could not read the local history.");
            }
        }

        private void AddSession(GuidedSession item)
        {
            var entry = new StackPanel();
            var date = Text(item.StartedUtc.ToLocalTime().ToString("g"));
            date.FontWeight = FontWeights.SemiBold;
            entry.Children.Add(date);
            foreach (var change in item.Changes)
            {
                var option = Options.FirstOrDefault(candidate => candidate.Id == change.Id);
                string name = option == null ? change.Id : Local(option.Name, option.NameEn);
                entry.Children.Add(Text(name + ": " + StateLabel(change.Before) + " → " + StateLabel(change.After)));
            }

            var actions = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
            entry.Children.Add(actions);
            var restore = HistoryButton(Local("Restablecer", "Restore"));
            restore.IsEnabled = item.Build == panel.windowsBuild && item.Changes.Count > 0;
            restore.Click += delegate { ConfirmRestore(item, actions); };
            actions.Children.Add(restore);
            if (item.Build != panel.windowsBuild)
                actions.Children.Add(Text(Local("Guardado en otra compilación de Windows.", "Saved on a different Windows build.")));

            sessions.Children.Add(new Border
            {
                Child = entry, BorderBrush = WinPreserveTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(10)
            });
        }

        private void ConfirmRestore(GuidedSession item, Panel actions)
        {
            actions.Children.Clear();
            actions.Children.Add(Text(Local("¿Restablecer los valores originales de esta sesión?",
                "Restore the original values from this session?")));
            var buttons = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            var restore = HistoryButton(Local("Confirmar restablecimiento", "Confirm restore"), primary: true);
            restore.Click += async delegate { await Restore(item); };
            var cancel = HistoryButton(Local("Cancelar", "Cancel"));
            cancel.Click += delegate { Refresh(); };
            buttons.Children.Add(restore);
            buttons.Children.Add(cancel);
            actions.Children.Add(buttons);
            cancel.Focus();
        }

        private async Task Restore(GuidedSession expected)
        {
            if (panel.restoringSettingsHistory || panel.verifyingSettingsPages || panel.guide != null) return;
            panel.restoringSettingsHistory = true;
            panel.tabs.IsEnabled = false;
            status.Text = Local("Restableciendo los ajustes…", "Restoring settings…");
            string message;
            try
            {
                using (var history = new GuidedHistory())
                {
                    var stored = history.Sessions.FirstOrDefault(item =>
                        item.StartedUtc == expected.StartedUtc && item.Build == panel.windowsBuild);
                    if (stored == null || !SameChanges(expected, stored))
                        message = Local("El historial cambió. Revisa la sesión antes de confirmarla.",
                            "The history changed. Review the session before confirming.");
                    else
                    {
                        int restored = await GuidedSettings.RestoreChanges(panel, history, stored);
                        message = string.Format(Local("Restablecidos {0} de {1}.", "Restored {0} of {1}."),
                            restored, expected.Changes.Count);
                        if (history.SavingFailed)
                            message += Local(" No se pudo guardar el historial.", " Could not save the history.");
                    }
                }
            }
            catch (Exception ex)
            {
                if (!IsHistoryError(ex)) throw;
                message = Local("No se pudo acceder al historial local.", "Could not access the local history.");
            }
            finally
            {
                panel.restoringSettingsHistory = false;
                panel.tabs.IsEnabled = true;
            }
            panel.historyView.Refresh(message);
        }

        private static bool SameChanges(GuidedSession expected, GuidedSession stored)
        {
            if (expected.Changes.Count != stored.Changes.Count) return false;
            for (int i = 0; i < expected.Changes.Count; i++)
            {
                var a = expected.Changes[i];
                var b = stored.Changes[i];
                if (a.Id != b.Id || a.AutomationId != b.AutomationId || a.Before != b.Before || a.After != b.After)
                    return false;
            }
            return true;
        }

        private static bool IsHistoryError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is InvalidOperationException;
        }

        private static string StateLabel(bool on)
        {
            return on ? Local("Activado", "On") : Local("Desactivado", "Off");
        }

        private static Button HistoryButton(string label, bool primary = false)
        {
            var button = Button(label);
            WinPreserveTheme.StyleButton(button, primary);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            return button;
        }
    }
}
