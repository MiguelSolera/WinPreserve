using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

internal static class OptimizationConsole
{
    public static void ShowCommand(Window owner, OptimizationRule rule)
    {
        var command = new TextBox
        {
            Text = BuildCommand(rule), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"), Padding = new Thickness(8)
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(command);
        var copy = new Button { Content = Strings.Get("Copiar comando"), HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
        var dialog = new Window
        {
            Title = "PowerShell", Width = 550, MinWidth = 320, SizeToContent = SizeToContent.Height,
            Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel
        };
        copy.Click += delegate
        {
            try
            {
                Clipboard.SetText(command.Text);
                copy.Content = Strings.Get("Copiado");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                command.Focus();
                command.SelectAll();
            }
        };
        panel.Children.Add(copy);
        dialog.ShowDialog();
    }

    private static string BuildCommand(OptimizationRule rule)
    {
        return "& " + Quote(typeof(OptimizationConsole).Assembly.Location) + " --optimization apply " + Quote(rule.Id);
    }

    public static void Run(string[] args)
    {
        if (args.Length != 3 || args[0] != "--optimization")
            return;
        var rule = OptimizationCatalog.FindRule(args[2]);
        if (rule == null || (args[1] != "apply" && args[1] != "restore"))
            return;
        bool restore = args[1] == "restore";
        if (!restore && !rule.CanApply)
        {
            MessageBox.Show(Strings.Get("La opción ya no está disponible para optimizar."), "WinPreserve");
            return;
        }
        string message = Strings.Get(restore ? "Se restaurarán los cambios enumerados." :
            "Se aplicarán los cambios seleccionados. Podrás restaurarlos desde WinPreserve.") +
            Environment.NewLine + Environment.NewLine + rule.DisplayTitle +
            Environment.NewLine + Strings.Get(rule.Consequence);
        if (!restore && rule.IsOneDrivePilot)
            message += Environment.NewLine + Environment.NewLine +
                Strings.Get("Selecciona OneDrive solo si no necesitas sincronización ni copia de carpetas al iniciar sesión.");
        if (MessageBox.Show(message, "WinPreserve", MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        try
        {
            if (!rule.ExecuteVerified(restore))
            {
                MessageBox.Show(Strings.Get(restore ? "No hay cambios que restaurar." :
                    "La opción ya no está disponible para optimizar."), "WinPreserve");
                return;
            }
            MessageBox.Show(Strings.Get(restore ?
                "Configuración restaurada. Vuelve a abrir la aplicación afectada o inicia sesión de nuevo." :
                "Cambios guardados. Vuelve a abrir la aplicación afectada o inicia sesión de nuevo."), "WinPreserve");
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            MessageBox.Show(Strings.Get("Estas acciones no se completaron. Se conservaron las copias disponibles."), "WinPreserve");
        }
    }

    private static string Quote(string value) { return "'" + value.Replace("'", "''") + "'"; }
}
