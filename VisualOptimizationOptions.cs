using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed partial class VisualOptimizationPanel
{
    public sealed class SettingReference
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Variant { get; set; }
        public string Description { get; set; }
        public string Benefit { get; set; }
        public string Impact { get; set; }
        public string Action { get; set; }
        public string Path { get; set; }
        public string Page { get; set; }
        public string AutomationId { get; set; }
        public string Compatibility { get; set; }
        public bool Essential { get; set; }
    }

    private sealed class Option
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string NameEn;
        public readonly string Settings;
        public readonly string Impact;
        public readonly string ImpactEn;
        public SettingReference Reference;
        public SettingReference AlternateLocator;
        public bool ReferenceOnly;
        public bool AppScoped
        {
            get
            {
                return Id == "startup-apps" || Id == "per-app-background" ||
                    (Reference != null && Reference.Action == "Restringir por aplicación");
            }
        }
        public bool Advanced { get { return ReferenceOnly ? !Reference.Essential : Impact != null; } }
        public SettingReference LocatorReference { get { return Reference ?? AlternateLocator; } }
        public string LocatePage
        {
            get
            {
                var locator = LocatorReference;
                return locator != null && !string.IsNullOrEmpty(locator.Page) ? locator.Page : Settings;
            }
        }

        public Option(string id, string name, string nameEn, string settings,
            string impact = null, string impactEn = null)
        {
            Id = id;
            Name = name;
            NameEn = nameEn;
            Settings = settings;
            Impact = impact;
            ImpactEn = impactEn;
        }
    }

    private static readonly Option[] Options = WithReferences(new[]
    {
        new Option("optional-diagnostics", "Datos de diagnóstico opcionales", "Optional diagnostic data", "privacy-feedback"),
        new Option("typing-samples", "Envío de muestras de escritura", "Send typing samples", "privacy-feedback"),
        new Option("tailored", "Experiencias y ofertas personalizadas", "Tailored experiences and offers", "privacy-feedback"),
        new Option("advertising", "Identificador publicitario", "Advertising ID", "privacy-general"),
        new Option("feedback", "Solicitudes de comentarios", "Feedback requests", "privacy-feedback"),
        new Option("settings-recommendations", "Recomendaciones en Configuración", "Recommendations in Settings", "privacy-general"),
        new Option("tips", "Consejos y sugerencias", "Tips and suggestions", "notifications"),
        new Option("delivery", "Distribución de actualizaciones a otros equipos por Internet", "Share updates with other PCs over the internet", "delivery-optimization"),
        new Option("app-tracking", "Seguimiento de aplicaciones abiertas", "Track app launches", "privacy-general"),
        new Option("device-usage", "Personalización según el uso del dispositivo", "Personalization based on device usage", "deviceusage"),
        new Option("camera", "Cámara", "Camera", "privacy-webcam", "Las aplicaciones afectadas perderían acceso a la cámara para videollamadas o capturas.", "Affected apps would lose camera access for video calls and captures."),
        new Option("microphone", "Micrófono", "Microphone", "privacy-microphone", "Las aplicaciones afectadas perderían acceso al micrófono para llamadas o grabaciones.", "Affected apps would lose microphone access for calls and recordings."),
        new Option("location", "Ubicación", "Location", "privacy-location", "Las aplicaciones afectadas podrían perder la ubicación del dispositivo y ofrecer resultados menos precisos.", "Affected apps could lose access to device location and return less accurate results."),
        new Option("voice-activation", "Activación por voz", "Voice activation", "privacy-voiceactivation", "Las aplicaciones afectadas dejarían de responder a sus palabras de activación.", "Affected apps would stop responding to wake words."),
        new Option("online-speech", "Reconocimiento de voz en línea", "Online speech recognition", "privacy-speech", "El dictado y otras funciones de voz que dependen del reconocimiento en línea podrían dejar de funcionar.", "Dictation and other features that rely on online speech recognition could stop working."),
        new Option("recall", "Recall", "Recall", "privacy", "Recall dejaría de guardar nuevas instantáneas. Las que ya existen se gestionan por separado.", "Recall would stop saving new snapshots. Existing snapshots are managed separately."),
        new Option("clipboard", "Portapapeles en la nube", "Cloud clipboard", "clipboard", "El portapapeles dejaría de sincronizarse entre dispositivos. Podrías seguir copiando y pegando en este equipo.", "Clipboard sync between devices would stop. Copying and pasting on this PC would still work."),
        new Option("app-diagnostics", "Diagnóstico entre aplicaciones", "App diagnostics", "privacy-appdiagnostics", "Las aplicaciones afectadas perderían acceso a información de diagnóstico de otras aplicaciones.", "Affected apps would lose access to diagnostic information from other apps."),
        new Option("contacts", "Acceso a contactos", "Contacts access", "privacy-contacts", "Las aplicaciones afectadas podrían dejar de consultar la libreta de contactos.", "Affected apps could lose access to your contacts."),
        new Option("calendar", "Acceso al calendario", "Calendar access", "privacy-calendar", "Las aplicaciones afectadas podrían dejar de consultar eventos del calendario.", "Affected apps could lose access to calendar events."),
        new Option("widgets", "Widgets y noticias", "Widgets and news", "taskbar", "Desaparecería el acceso a widgets o noticias de la barra de tareas.", "The taskbar shortcut to widgets or news would be hidden."),
        new Option("background-apps", "Actividad en segundo plano", "Background activity", "appsfeatures", "Las aplicaciones afectadas podrían retrasar notificaciones o sincronizaciones cuando estén cerradas.", "Affected apps could delay notifications or syncing when closed."),
        new Option("bing", "Búsquedas de Bing desde Inicio", "Bing searches from Start", "search-permissions", "Los resultados web de Bing dejarían de aparecer en Inicio donde exista este control.", "Bing web results would stop appearing in Start where this control is available."),
        new Option("activity-history", "Historial de actividad", "Activity history", "privacy-activityhistory", "Windows dejaría de guardar nueva actividad donde exista este control.", "Windows would stop saving new activity where this control is available."),
        new Option("search-highlights", "Contenido dinámico del buscador", "Search highlights", "search-permissions", "La búsqueda dejaría de mostrar contenido destacado, como efemérides y sugerencias.", "Search would stop showing highlights such as anniversaries and suggestions."),
        new Option("phone-link", "Conexión permanente con el móvil", "Persistent phone connection", "mobile-devices", "Las llamadas, mensajes y notificaciones del móvil podrían dejar de llegar al PC automáticamente.", "Phone calls, messages and notifications could stop reaching the PC automatically."),
        new Option("game-capture", "Grabación retrospectiva de juegos", "Background game recording", "gaming-gamedvr", "Ya no podrías guardar los últimos segundos de juego si no habías iniciado una grabación.", "You could no longer save the last moments of gameplay unless recording was already active."),
        new Option("edge-startup", "Precarga de Edge", "Edge startup boost", "edge://settings/system/manageSystem", "Edge podría tardar más en abrirse.", "Edge could take longer to open."),
        new Option("edge-background", "Ejecución de Edge después de cerrarlo", "Keep Edge running after closing", "edge://settings/system/manageSystem", "Las extensiones y aplicaciones web de Edge podrían dejar de funcionar al cerrar la última ventana.", "Edge extensions and web apps could stop running when the last window closes."),
        new Option("cloud-downloads", "Descargas automáticas de archivos en la nube", "Automatic cloud file downloads", "privacy-automaticfiledownloads", "Las aplicaciones afectadas podrían dejar de descargar archivos solo en línea de forma automática.", "Affected apps could stop automatically downloading online-only files."),
    });

    private static Option[] WithReferences(Option[] existing)
    {
        var result = new List<Option>(existing);
        using (var stream = typeof(VisualOptimizationPanel).Assembly.GetManifestResourceStream("windows-settings.json"))
        using (var reader = new StreamReader(stream))
        {
            var references = new JavaScriptSerializer().Deserialize<SettingReference[]>(reader.ReadToEnd());
            foreach (var reference in references)
            {
                var match = existing.FirstOrDefault(option => option.Id == reference.Id);
                if (match != null)
                {
                    match.Reference = reference;
                    continue;
                }

                result.Add(new Option(reference.Id, reference.Name, reference.Name, reference.Page)
                {
                    Reference = reference,
                    ReferenceOnly = true
                });
            }
            foreach (var pair in new Dictionary<string, string>
            {
                { "microphone", "microphone-device" },
                { "camera", "camera-device" },
                { "location", "location-services" }
            })
                existing.First(option => option.Id == pair.Key).AlternateLocator =
                    references.First(reference => reference.Id == pair.Value);
        }
        return result.ToArray();
    }

    private static string ReferenceAction(string action)
    {
        switch (action)
        {
            case "Off": return Local("Desactivar", "Off");
            case "On": return Local("Activar", "On");
            case "Never": return Local("Nunca", "Never");
            case "Reducir": return Local("Reducir", "Reduce");
            case "Seleccionar": return Local("Seleccionar esta opción", "Select this option");
            case "Restringir por aplicación": return Local(action, "Restrict per app");
            case "Desactivar selectivamente": return Local(action, "Disable selectively");
            case "Personalizar ubicaciones": return Local(action, "Customize indexed locations");
            case "Personalizar preferentemente": return Local(action, "Prefer custom settings");
            case "Según usuario": return Local(action, "Depends on your priorities");
            case "Según equipo": return Local(action, "Depends on your hardware");
            case "Desactivar categorías elegidas": return Local(action, "Turn off selected categories");
            default: return action;
        }
    }

    private static string ReferenceDetails(SettingReference reference)
    {
        var details = new List<string>();
        if (Strings.Language == "es")
        {
            details.Add(reference.Description);
            details.Add("Ventaja esperada · " + reference.Benefit);
            details.Add("Qué puedes perder · " + reference.Impact);
            if (!string.IsNullOrEmpty(reference.Compatibility))
                details.Add(reference.Compatibility);
        }
        details.Add(Local("Cambio a considerar · ", "Change to consider · ") + ReferenceAction(reference.Action));
        details.Add(reference.Path);
        return string.Join("\n\n", details);
    }
}
