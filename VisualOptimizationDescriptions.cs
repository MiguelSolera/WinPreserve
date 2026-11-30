using System.Collections.Generic;

internal sealed partial class VisualOptimizationPanel
{
    private sealed class OptionDisplay
    {
        internal readonly string Icon;
        internal readonly string Description;
        internal readonly string DescriptionEn;

        internal OptionDisplay(string icon, string description, string descriptionEn)
        {
            Icon = icon;
            Description = description;
            DescriptionEn = descriptionEn;
        }
    }

    private static readonly Dictionary<string, OptionDisplay> OptionDisplays = new Dictionary<string, OptionDisplay>
    {
        { "optional-diagnostics", new OptionDisplay("\uE9D9", "Controla el envío de datos de diagnóstico adicionales.", "Controls sharing of optional diagnostic data.") },
        { "typing-samples", new OptionDisplay("\uE765", "Controla el envío de muestras de escritura.", "Controls sharing of typing samples.") },
        { "tailored", new OptionDisplay("\uE771", "Personaliza las ofertas con datos de diagnóstico.", "Personalizes offers using diagnostic data.") },
        { "advertising", new OptionDisplay("\uE72E", "Controla el identificador usado para personalizar anuncios.", "Controls the identifier used for personalized ads.") },
        { "feedback", new OptionDisplay("\uE939", "Controla las solicitudes de comentarios de Windows.", "Controls Windows feedback requests.") },
        { "settings-recommendations", new OptionDisplay("\uE713", "Muestra recomendaciones dentro de Configuración.", "Shows recommendations in Settings.") },
        { "tips", new OptionDisplay("\uEA80", "Muestra consejos y sugerencias en Windows.", "Shows tips and suggestions in Windows.") },
        { "delivery", new OptionDisplay("\uE896", "Comparte contenido de actualizaciones con equipos en Internet.", "Shares update content with PCs over the internet.") },
        { "app-tracking", new OptionDisplay("\uE81C", "Registra qué aplicaciones se abren.", "Tracks which apps are opened.") },
        { "device-usage", new OptionDisplay("\uE770", "Personaliza recomendaciones según el uso del equipo.", "Personalizes recommendations based on device usage.") },
        { "camera", new OptionDisplay("\uE722", "Controla el acceso de las aplicaciones a la cámara.", "Controls app access to the camera.") },
        { "microphone", new OptionDisplay("\uE720", "Controla el acceso de las aplicaciones al micrófono.", "Controls app access to the microphone.") },
        { "location", new OptionDisplay("\uE707", "Gestiona el acceso a la ubicación del dispositivo.", "Manages access to device location.") },
        { "voice-activation", new OptionDisplay("\uE767", "Permite activar aplicaciones mediante comandos de voz.", "Lets voice commands activate apps.") },
        { "online-speech", new OptionDisplay("\uE8BD", "Permite usar el reconocimiento de voz en línea.", "Enables online speech recognition.") },
        { "recall", new OptionDisplay("\uE8B3", "Gestiona la captura de instantáneas de Recall.", "Manages Recall snapshot capture.") },
        { "clipboard", new OptionDisplay("\uE77F", "Sincroniza el portapapeles entre dispositivos.", "Syncs the clipboard across devices.") },
        { "app-diagnostics", new OptionDisplay("\uE9D9", "Permite consultar diagnósticos de otras aplicaciones.", "Lets apps access diagnostics from other apps.") },
        { "contacts", new OptionDisplay("\uE716", "Controla el acceso de las aplicaciones a los contactos.", "Controls app access to contacts.") },
        { "calendar", new OptionDisplay("\uE787", "Controla el acceso de las aplicaciones al calendario.", "Controls app access to the calendar.") },
        { "widgets", new OptionDisplay("\uE80A", "Muestra widgets o noticias en la barra de tareas.", "Shows widgets or news on the taskbar.") },
        { "background-apps", new OptionDisplay("\uE91F", "Controla la actividad de las aplicaciones en segundo plano.", "Controls app activity in the background.") },
        { "bing", new OptionDisplay("\uE721", "Muestra resultados web de Bing en Inicio.", "Shows Bing web results in Start.") },
        { "activity-history", new OptionDisplay("\uE81C", "Guarda el historial de actividad del dispositivo.", "Stores device activity history.") },
        { "search-highlights", new OptionDisplay("\uE8B5", "Muestra contenido destacado en la búsqueda.", "Shows highlighted content in Search.") },
        { "phone-link", new OptionDisplay("\uE8EA", "Mantiene conectados el móvil y el equipo.", "Keeps your phone connected to the PC.") },
        { "game-capture", new OptionDisplay("\uE7FC", "Graba en segundo plano para guardar partidas recientes.", "Records in the background to save recent gameplay.") },
        { "edge-startup", new OptionDisplay("\uE945", "Precarga Edge para reducir el tiempo de apertura.", "Preloads Edge to reduce startup time.") },
        { "edge-background", new OptionDisplay("\uE91F", "Mantiene aplicaciones de Edge activas al cerrar el navegador.", "Keeps Edge apps running after the browser closes.") },
        { "cloud-downloads", new OptionDisplay("\uE896", "Controla las descargas automáticas de archivos en línea.", "Controls automatic downloads of online-only files.") },
    };
}
