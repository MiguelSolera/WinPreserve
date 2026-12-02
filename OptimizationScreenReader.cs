using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

internal static class OptimizationScreenReader
{
    internal static bool Supports(string id)
    {
        return Labels(id) != null;
    }

    internal static OptimizationAnalysis.Result Observe(string id)
    {
        string[] labels = Labels(id);
        if (labels == null) return OptimizationAnalysis.Result.Unknown;

        try
        {
            AutomationElement control = AutomationElement.FocusedElement;
            if (control == null) return OptimizationAnalysis.Result.Unknown;
            using (var process = Process.GetProcessById(control.Current.ProcessId))
            {
                string expected = id.StartsWith("edge-", StringComparison.Ordinal) ? "msedge" : "SystemSettings";
                if (!string.Equals(process.ProcessName, expected, StringComparison.OrdinalIgnoreCase))
                    return OptimizationAnalysis.Result.Unknown;
            }

            if (!Matches(control.Current.Name, labels) || control.Current.IsOffscreen)
                return OptimizationAnalysis.Result.Unknown;

            object pattern;
            if (control.TryGetCurrentPattern(TogglePattern.Pattern, out pattern))
            {
                return Classify(((TogglePattern)pattern).Current.ToggleState, control.Current.IsEnabled);
            }
            if (id == "delivery" && control.Current.IsEnabled &&
                control.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                return ((SelectionItemPattern)pattern).Current.IsSelected
                    ? OptimizationAnalysis.Result.Optimizable : OptimizationAnalysis.Result.Optimized;
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        catch (ArgumentException) { }
        catch (System.ComponentModel.Win32Exception) { }
        catch (System.Runtime.InteropServices.COMException) { }

        return OptimizationAnalysis.Result.Unknown;
    }

    internal static OptimizationAnalysis.Result ObserveTipsOnScreen()
    {
        try
        {
            IntPtr handle = GetForegroundWindow();
            if (handle == IntPtr.Zero) return OptimizationAnalysis.Result.Unknown;
            var window = AutomationElement.FromHandle(handle);
            if (window == null) return OptimizationAnalysis.Result.Unknown;
            using (var process = Process.GetProcessById(window.Current.ProcessId))
                if (!string.Equals(process.ProcessName, "SystemSettings", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(process.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    return OptimizationAnalysis.Result.Unknown;

            var names = Array.ConvertAll(Labels("tips"), label => (Condition)new PropertyCondition(
                AutomationElement.NameProperty, label, PropertyConditionFlags.IgnoreCase));
            var condition = new AndCondition(new OrCondition(names),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false));
            var control = window.FindFirst(TreeScope.Descendants, condition);
            object pattern;
            if (control != null && control.TryGetCurrentPattern(TogglePattern.Pattern, out pattern))
            {
                using (var process = Process.GetProcessById(control.Current.ProcessId))
                    if (!string.Equals(process.ProcessName, "SystemSettings", StringComparison.OrdinalIgnoreCase))
                        return OptimizationAnalysis.Result.Unknown;

                return Classify(((TogglePattern)pattern).Current.ToggleState, control.Current.IsEnabled);
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        catch (ArgumentException) { }
        catch (System.ComponentModel.Win32Exception) { }
        catch (COMException) { }
        return OptimizationAnalysis.Result.Unknown;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    internal static OptimizationAnalysis.Result Classify(ToggleState value, bool isEnabled)
    {
        if (!isEnabled) return OptimizationAnalysis.Result.Unavailable;
        if (value == ToggleState.On) return OptimizationAnalysis.Result.Optimizable;
        if (value == ToggleState.Off) return OptimizationAnalysis.Result.Optimized;
        return OptimizationAnalysis.Result.Unknown;
    }

    private static bool Matches(string actual, string[] labels)
    {
        foreach (string label in labels)
            if (string.Equals(actual, label, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    internal static string[] Labels(string id)
    {
        switch (id)
        {
            case "game-capture": return new[] { "Record what happened", "Grabar lo que ha pasado", "Grabar lo que ocurrió", "Grabar lo que ha ocurrido" };
            case "search-highlights": return new[] { "Show search highlights", "Mostrar los aspectos destacados de búsqueda", "Mostrar contenido destacado de búsqueda" };
            case "tips": return new[]
            {
                "Get tips and suggestions when using Windows",
                "Get tips, tricks, and suggestions as you use Windows",
                "Obtener recomendaciones y sugerencias al usar Windows",
                "Obtener consejos y sugerencias al usar Windows",
                "Obtener consejos y sugerencias cuando uso Windows",
                "Obtener sugerencias y recomendaciones al usar Windows",
                "Obtener trucos, consejos y sugerencias mientras usas Windows",
                "Obtener trucos, consejos y sugerencias mientras uso Windows"
            };
            case "recall": return new[] { "Save snapshots", "Guardar instantáneas" };
            case "bing": return new[] { "Web search from Microsoft Bing", "Búsqueda web de Microsoft Bing", "Microsoft Bing" };
            case "edge-startup": return new[] { "Startup boost", "Impulso de inicio", "Inicio rápido" };
            case "edge-background": return new[] { "Continue running background extensions and apps when Microsoft Edge is closed",
                "Seguir ejecutando extensiones y aplicaciones en segundo plano cuando Microsoft Edge esté cerrado" };
            case "activity-history": return new[] { "Store my activity history on this device",
                "Almacenar mi historial de actividad en este dispositivo" };
            case "delivery": return new[] { "Devices on the internet and my local network", "PCs on my local network, and PCs on the Internet",
                "Dispositivos de Internet y de mi red local", "Equipos de mi red local y equipos de Internet" };
            default: return null;
        }
    }
}
