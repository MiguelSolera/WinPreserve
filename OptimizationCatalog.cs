using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed class OptimizationCandidate
{
    public int Id { get; set; }
    public string Title { get; set; }
    public string TitleEn { get; set; }
    public string Section { get; set; }

    public string DisplayTitle
    {
        get { return Strings.Language == "en" && !string.IsNullOrEmpty(TitleEn) ? TitleEn : Title; }
    }
}

internal sealed class OptimizationRule
{
    public readonly int CandidateId;
    public readonly string Id, Title, Description, Consequence, SettingsUri, SettingsPath;
    public readonly Func<StartupChanges.Observation> Observe;
    private readonly Action apply, restore;
    private readonly OneDrivePilot.Entry documentation;
    public bool CanApply { get { return apply != null; } }
    public bool IsReadOnly { get { return apply == null && restore == null; } }
    public bool IsOneDrivePilot { get { return Id == OneDrivePilot.RuleId; } }
    public string DisplayTitle { get { return documentation == null ? Strings.Get(Title) : documentation.name.Current; } }
    public string DisplayDescription { get { return documentation == null ? Strings.Get(Description) : documentation.description.Current; } }

    public OptimizationRule(int candidateId, string id, string title, string description, string consequence,
        string settingsUri, string settingsPath, Func<StartupChanges.Observation> observe, Action apply, Action restore,
        OneDrivePilot.Entry documentation = null)
    {
        CandidateId = candidateId;
        Id = id;
        Title = title;
        Description = description;
        Consequence = consequence;
        SettingsUri = settingsUri;
        SettingsPath = settingsPath;
        Observe = observe;
        this.apply = apply;
        this.restore = restore;
        this.documentation = documentation;
    }

    public bool ExecuteVerified(bool undo)
    {
        if (undo ? restore == null : !CanApply)
            return false;
        var before = Observe();
        if (undo ? !before.Changed : !before.Known || !before.Recommended)
            return false;
        if (undo)
            restore();
        else
            apply();
        var after = Observe();
        if (undo ? after.Changed : !after.Known || after.Recommended)
            throw new InvalidOperationException("The resulting preference could not be verified.");
        return true;
    }
}

internal static class OptimizationCatalog
{
    public static readonly OptimizationCandidate[] Candidates = ReadCandidates();
    public static readonly OptimizationRule[] Rules =
    {
        Edge(77, "edge-startup-boost", EdgePolicies.StartupBoost, "Precarga de Microsoft Edge",
            "Edge puede preparar procesos al iniciar sesión para abrirse antes.",
            "Desactiva Inicio rápido para tu cuenta. La primera apertura de Edge puede tardar más."),
        Edge(78, "edge-background", EdgePolicies.BackgroundMode, "Microsoft Edge en segundo plano",
            "Edge puede mantener aplicaciones y extensiones activas al cerrar sus ventanas.",
            "Las aplicaciones y extensiones en segundo plano pueden dejar de funcionar al cerrar Edge."),
        Startup(29, OneDrivePilot.RuleId, "OneDrive", "Inicio automático de OneDrive",
            "Inicia OneDrive con tu sesión para sincronizar archivos.", "Puede que tengas que abrir OneDrive para sincronizar."),
        Startup(38, "teams-startup", "Teams", "Inicio automático de Microsoft Teams",
            "Abre Teams al iniciar sesión para recibir mensajes y avisos.", "Puede que tengas que abrir Teams para recibir notificaciones."),
        Startup(38, "teams-classic-startup", "com.squirrel.Teams.Teams", "Inicio automático de Teams clásico",
            "Abre Teams clásico al iniciar sesión para recibir mensajes y avisos.", "Puede que tengas que abrir Teams para recibir notificaciones."),
        new OptimizationRule(11, AppDiagnosticsPrivacy.RuleId, "Acceso a diagnósticos de aplicaciones",
            "Controla si las aplicaciones compatibles pueden consultar información de diagnóstico de otras aplicaciones.",
            "Las aplicaciones compatibles pueden perder acceso a esos diagnósticos.",
            "ms-settings:privacy-appdiagnostics", "Configuración → Privacidad y seguridad → Diagnósticos de aplicaciones.",
            AppDiagnosticsPrivacy.Observe, null, AppDiagnosticsPrivacy.Restore),
        new OptimizationRule(107, FeedbackPrivacy.RuleId, "Solicitudes de comentarios",
            "Comprueba si Windows tiene desactivadas las solicitudes de comentarios.", "",
            "ms-settings:privacy-feedback", "Configuración → Privacidad y seguridad → Diagnósticos y comentarios.",
            FeedbackPrivacy.Observe, null, null)
    };

    public static OptimizationRule FindRule(string id)
    {
        return Rules.FirstOrDefault(rule => rule.Id == id);
    }

    private static OptimizationCandidate[] ReadCandidates()
    {
        using (var stream = typeof(OptimizationCatalog).Assembly.GetManifestResourceStream("optimization-catalog.json"))
        using (var reader = new StreamReader(stream))
            return new JavaScriptSerializer().Deserialize<OptimizationCandidate[]>(reader.ReadToEnd());
    }

    private static OptimizationRule Edge(int candidate, string id, string name, string title,
        string description, string consequence)
    {
        return new OptimizationRule(candidate, id, title, description, consequence,
            null, "En Edge, abre edge://settings/system/manageSystem.",
            () => EdgePolicies.Observe(name), null, () => EdgePolicies.Restore(name));
    }

    private static OptimizationRule Startup(int candidate, string id, string name, string title,
        string description, string consequence)
    {
        return new OptimizationRule(candidate, id, title, description, consequence,
            "ms-settings:startupapps", "Configuración de Windows → Aplicaciones → Inicio.",
            () => StartupChanges.Observe(name, false), null, () => StartupChanges.Restore(name),
            id == OneDrivePilot.RuleId ? OneDrivePilot.Load() : null);
    }
}
