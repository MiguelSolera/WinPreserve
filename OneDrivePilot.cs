using System;
using System.IO;
using System.Web.Script.Serialization;

internal static class OneDrivePilot
{
    public const string RuleId = "onedrive-startup";
    private const string Resource = "WinPreserve.pilot.onedrive.v0.3.json";

    // Only import display text. Compatibility, actions and link targets live in reviewed code.
    internal sealed class Catalog
    {
        public string schema_version { get; set; }
        public string category { get; set; }
        public Entry[] optimizations { get; set; }
    }

    internal sealed class Entry
    {
        public string id { get; set; }
        public string category { get; set; }
        public Localized name { get; set; }
        public Localized description { get; set; }
        public Reference implementation_ref { get; set; }
    }

    internal sealed class Reference
    {
        public string rule_id { get; set; }
    }

    internal sealed class Localized
    {
        public string es { get; set; }
        public string en { get; set; }
        public bool Complete { get { return !string.IsNullOrWhiteSpace(es) && !string.IsNullOrWhiteSpace(en); } }
        public string Current { get { return Strings.Language == "en" ? en : es; } }
    }

    public static Entry Load()
    {
        using (var stream = typeof(OneDrivePilot).Assembly.GetManifestResourceStream(Resource))
        {
            if (stream == null)
                return null;
            using (var reader = new StreamReader(stream))
                return Bind(reader.ReadToEnd());
        }
    }

    internal static Entry Bind(string json)
    {
        Catalog catalog;
        try { catalog = new JavaScriptSerializer().Deserialize<Catalog>(json); }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        if (catalog == null || catalog.schema_version != "0.3" || catalog.category != "startup" ||
            catalog.optimizations == null || catalog.optimizations.Length != 1)
            return null;

        var entry = catalog.optimizations[0];
        if (entry == null || entry.id != RuleId || entry.category != "startup" ||
            entry.implementation_ref == null || entry.implementation_ref.rule_id != RuleId ||
            entry.name == null || !entry.name.Complete || entry.description == null || !entry.description.Complete)
            return null;
        return entry;
    }
}
