using System.Collections.Generic;
using System.Globalization;

internal static class Strings
{
    public static string Language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";

    private static readonly Dictionary<string, string> English = new Dictionary<string, string>
    {
        { "Tu Windows. Tú eliges.", "Your Windows. Your choice." },
        { "Acerca de WinPreserve", "About WinPreserve" },
        { "Amenazadas", "At risk" },
        { "Eliminadas", "Removed" },
        { "Con solución", "With a solution" },
        { "Código abierto · impulsado por la comunidad", "Open source · community driven" },
        { "Cerrar información", "Close information" },
        { "WinPreserve es un proyecto de código abierto para conservar funcionalidades que Windows retira.", "WinPreserve is an open-source project that helps keep features Windows removes." },
        { "Detectar", "Detect" },
        { "Identificar funcionalidades amenazadas.", "Identify features at risk." },
        { "Preservar", "Preserve" },
        { "Conservar las que puedan mantenerse legal y técnicamente.", "Keep features where legally and technically possible." },
        { "Restaurar", "Restore" },
        { "Recuperar funcionalidades sin comprometer la seguridad del sistema.", "Recover features without compromising system security." },
        { "Sustituir", "Replace" },
        { "Ofrecer alternativas de código abierto.", "Offer open-source alternatives." },
        { "La evolución de Windows no debería implicar una pérdida de funcionalidad.", "Windows should be able to evolve without losing functionality." },
        { "Cerrar", "Close" },
        { "Idioma de WinPreserve", "WinPreserve language" },
        { "Región del sistema: {0}", "System region: {0}" },
        { "Windows · versión desconocida", "Windows · unknown version" },
        { "compilación ", "build " },
        { "Editor de documentos RTF", "RTF document editor" },
        { "Ver opciones", "View options" },
        { "Eliminado en Windows 11 24H2", "Removed in Windows 11 24H2" },
        { "Detectado · retirado a partir de Windows 11 24H2", "Detected · removed starting with Windows 11 24H2" },
        { "WordPad no detectado", "WordPad not detected" },
        { "LibreOffice Writer · recomendado", "LibreOffice Writer · recommended" },
        { "Editor completo con lectura y guardado de RTF.", "Full-featured editor that opens and saves RTF files." },
        { "Suite ofimática con edición de RTF.", "Office suite with RTF editing." },
        { "Editor RTF de WinPreserve", "WinPreserve RTF editor" },
        { "Edición básica y guardado de copias sin instalar nada.", "Basic editing and saving copies with no installation required." },
        { "Descarga oficial", "Official download" },
        { "Opciones para WordPad", "WordPad options" },
        { "Reinstalación de WordPad", "Reinstall WordPad" },
        { "Microsoft no ofrece una reinstalación oficial de WordPad en Windows 11 24H2 y versiones posteriores.", "Microsoft does not provide an official way to reinstall WordPad on Windows 11 24H2 or later." },
        { "Alternativas de código abierto", "Open-source alternatives" },
        { "Abrir editor RTF", "Open RTF editor" },
        { "Instalar con WinGet", "Install with WinGet" },
        { "WinGet descargará y ejecutará el instalador de {0}. Windows puede pedirte permisos.", "WinGet will download and run the installer for {0}. Windows may ask for permission." },
        { "Instalación en curso…", "Installing…" },
        { "Instalación completada.", "Installation complete." },
        { "WinGet no completó la instalación. Puedes usar la descarga oficial.", "WinGet did not complete the installation. You can use the official download." },
        { "WinGet no está disponible. Puedes usar la descarga oficial.", "WinGet is unavailable. You can use the official download." },
        { "No se pudo abrir el navegador.", "Could not open the browser." },
        { "Editor RTF · WinPreserve", "RTF editor · WinPreserve" },
        { "Abrir RTF", "Open RTF" },
        { "Guardar copia", "Save a copy" },
        { "Negrita", "Bold" },
        { "Cursiva", "Italic" },
        { "Editor básico. Algunos formatos avanzados pueden cambiar al guardar.", "Basic editor. Some advanced formatting may change when saving." },
        { "Documentos RTF (*.rtf)|*.rtf", "RTF documents (*.rtf)|*.rtf" },
        { "No se pudo leer el documento.", "Could not read the document." },
        { "El archivo no contiene un documento RTF válido.", "This file does not contain a valid RTF document." },
        { "No tienes permiso para abrir el documento.", "You do not have permission to open the document." },
        { "Documento.rtf", "Document.rtf" },
        { " - copia.rtf", " - copy.rtf" },
        { "No se pudo guardar la copia. Elige un nombre nuevo y una carpeta accesible.", "Could not save the copy. Choose a new name and an accessible folder." },
        { "No tienes permiso para guardar en esa carpeta.", "You do not have permission to save in that folder." },
        { "¿Descartar los cambios sin guardar?", "Discard unsaved changes?" },
    };

    public static string Get(string text)
    {
        string translation;
        return Language == "en" && English.TryGetValue(text, out translation) ? translation : text;
    }
}
