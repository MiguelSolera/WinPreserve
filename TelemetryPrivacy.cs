using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// Section 01 staging engine. Its store contract has no Windows implementation until
// functional validation identifies supported builds, policies and writable controls.
internal static class TelemetryPrivacy
{
    public const string Revision = "telemetry-privacy-stage.1";
    public const string Resource = "WinPreserve.01.telemetry-privacy.v0.4.0.json";
    private const string Windows = @"Software\Microsoft\Windows\CurrentVersion\";
    private const string Search = Windows + "SearchSettings";
    private const string Clipboard = @"Software\Microsoft\Clipboard";

    internal sealed class Document
    {
        public string schema_version { get; set; }
        public string category { get; set; }
        public Entry[] optimizations { get; set; }
    }

    internal sealed class Entry
    {
        public string id { get; set; }
        public OneDrivePilot.Localized name { get; set; }
        public OneDrivePilot.Localized description { get; set; }
        public OneDrivePilot.Reference implementation_ref { get; set; }
    }

    internal sealed class Field
    {
        public readonly string Path, Name;
        public readonly object Desired;
        public readonly RegistryValueKind Kind;
        private readonly bool counter;
        private readonly bool allowAbsence;

        public Field(string path, string name, object desired, bool counter = false,
            bool allowAbsence = false, RegistryValueKind? kind = null)
        {
            Path = path;
            Name = name;
            Desired = desired;
            Kind = kind ?? (desired is int ? RegistryValueKind.DWord : RegistryValueKind.String);
            this.counter = counter;
            this.allowAbsence = allowAbsence;
        }

        public bool Accepts(Value value)
        {
            if (value == null)
                return allowAbsence;
            if (value.Kind != Kind)
                return false;
            if (Kind == RegistryValueKind.QWord)
                return value.Data is long && (long)value.Data > 0;
            if (Kind == RegistryValueKind.String)
                return Equals(value.Data, "Allow") || Equals(value.Data, "Deny");
            return value.Data is int && ((int)value.Data == 0 || (int)value.Data == 1 || (counter && (int)value.Data > 1));
        }
    }

    internal sealed class Value
    {
        public readonly RegistryValueKind Kind;
        public readonly object Data;
        public Value(RegistryValueKind kind, object data) { Kind = kind; Data = data; }
    }

    internal interface IStore
    {
        // Must include OS, edition, architecture, control presence, policy and consent prerequisites.
        bool IsCompatible(Rule rule);
        bool OptionalDiagnosticsEnabled { get; }
        Value Read(Field field);
        Value VerifiedDefault(Field field);
        Value[] ReadOriginal(string id);
        void SaveOriginalIfMissing(string id, Value[] values);
        // Implementations must compare all expected values before changing any, and preserve the
        // journal on failure. null entries represent absence, not an empty value.
        bool TryReplace(Field[] fields, Value[] expected, Value[] values);
    }

    internal sealed class Rule
    {
        public readonly string Id, Variant;
        public readonly bool IndividualConsent;
        public readonly Field[] Fields;
        private readonly Func<IStore, bool> dependency;
        public string SnapshotId { get { return Variant == null ? Id : Id + "." + Variant; } }

        public Rule(string id, string variant, bool individualConsent, Func<IStore, bool> dependency, params Field[] fields)
        {
            Id = id;
            Variant = variant;
            IndividualConsent = individualConsent;
            this.dependency = dependency;
            Fields = fields;
        }

        public StartupChanges.Observation Observe(IStore store, bool capture)
        {
            var observation = new StartupChanges.Observation();
            if (!store.IsCompatible(this))
                return observation;
            var current = Read(store);
            var original = store.ReadOriginal(SnapshotId);
            var effective = Effective(store, current);
            if (!Known(effective) || (original != null && !Known(Effective(store, original))))
                return observation;
            if (original == null && capture)
            {
                store.SaveOriginalIfMissing(SnapshotId, current);
                original = store.ReadOriginal(SnapshotId);
            }
            observation.Changed = original != null && !Same(original, current);
            observation.Known = dependency == null || dependency(store);
            observation.Recommended = observation.Known && !Same(effective, Desired());
            return observation;
        }

        public bool Apply(IStore store, bool individualConsent)
        {
            if ((IndividualConsent && !individualConsent) || !store.IsCompatible(this))
                return false;
            var before = Read(store);
            var effective = Effective(store, before);
            if (!Known(effective) || (dependency != null && !dependency(store)))
                return false;
            var desired = Desired();
            if (Same(effective, desired))
                return false;
            store.SaveOriginalIfMissing(SnapshotId, before);
            var original = store.ReadOriginal(SnapshotId);
            if (original == null || !Known(Effective(store, original)) || !store.IsCompatible(this) ||
                (dependency != null && !dependency(store)))
                return false;
            return store.TryReplace(Fields, before, desired) && Same(Read(store), desired);
        }

        public bool Restore(IStore store)
        {
            if (!store.IsCompatible(this))
                return false;
            var original = store.ReadOriginal(SnapshotId);
            var current = Read(store);
            if (original == null || !Known(Effective(store, original)) || current.Where((value, index) => value != null && !Fields[index].Accepts(value)).Any() ||
                Same(original, current))
                return false;
            return store.IsCompatible(this) && store.TryReplace(Fields, current, original) && Same(Read(store), original);
        }

        private Value[] Read(IStore store) { return Fields.Select(store.Read).ToArray(); }
        private Value[] Desired() { return Fields.Select(field => field.Desired == null ? null : new Value(field.Kind, field.Desired)).ToArray(); }
        private Value[] Effective(IStore store, Value[] values)
        {
            return values.Select((value, index) => value ?? (Fields[index].Accepts(null) ? null : store.VerifiedDefault(Fields[index]))).ToArray();
        }
        private bool Known(Value[] values)
        {
            return values.Length == Fields.Length && values.Select((value, index) => Fields[index].Accepts(value)).All(valid => valid);
        }

        private static bool Same(Value[] left, Value[] right)
        {
            return left.Length == right.Length && left.Zip(right, (a, b) =>
                a == null ? b == null : b != null && a.Kind == b.Kind && Equals(a.Data, b.Data)).All(equal => equal);
        }
    }

    private static readonly Field CloudClipboard = Dword(Clipboard, "EnableCloudClipboard", 0);
    private static readonly Field ClipboardHistory = Dword(Clipboard, "EnableClipboardHistory", 0);
    private static readonly Field AutomaticClipboard = Dword(Clipboard, "CloudClipboardAutomaticUpload", 0);

    public static readonly Rule[] StagedRules =
    {
        new Rule("diagnostic-typing", null, false, store => store.OptionalDiagnosticsEnabled,
            Dword(@"Software\Microsoft\Input\TIPC", "Enabled", 0)),
        Single("tailored-experiences", false, Dword(Windows + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0)),
        Single("language-list", false, Dword(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", 1)),
        Single("app-launch-tracking", true, Dword(Windows + @"Explorer\Advanced", "Start_TrackProgs", 0)),
        Single("online-speech", true, Dword(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0)),
        new Rule("clipboard-cloud", null, true, store => Enabled(store, ClipboardHistory) &&
            !HasPendingChange(store, "clipboard-auto-upload", AutomaticClipboard), CloudClipboard),
        new Rule("search-cloud", "msa", true, null, Dword(Search, "IsMSACloudSearchEnabled", 0)),
        new Rule("search-cloud", "aad", true, null, Dword(Search, "IsAADCloudSearchEnabled", 0)),
        new Rule("feedback-prompts", null, false, null,
            new Field(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0, counter: true, allowAbsence: true),
            new Field(@"Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds", null, allowAbsence: true, kind: RegistryValueKind.QWord)),
        new Rule("suggested-settings-content", null, false, null,
            Dword(Windows + "ContentDeliveryManager", "SubscribedContent-338393Enabled", 0),
            Dword(Windows + "ContentDeliveryManager", "SubscribedContent-353694Enabled", 0),
            Dword(Windows + "ContentDeliveryManager", "SubscribedContent-353696Enabled", 0)),
        Single("search-highlights", false, Dword(Search, "IsDynamicSearchBoxEnabled", 0)),
        Single("advertising-id", true, Dword(Windows + "AdvertisingInfo", "Enabled", 0)),
        Single("voice-activation", true, Dword(@"Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps", "AgentActivationEnabled", 0)),
        Single("app-diagnostics-access", true, new Field(Windows + @"CapabilityAccessManager\ConsentStore\appDiagnostics", "Value", "Deny")),
        Single("search-cloud-file-providers", true, Dword(Search, "IsGlobalFileSearchProviderToggleEnabled", 0)),
        new Rule("clipboard-auto-upload", null, true, store => Enabled(store, ClipboardHistory) &&
            Enabled(store, CloudClipboard) && !HasPendingChange(store, "clipboard-cloud", CloudClipboard), AutomaticClipboard),
        Single("search-local-history", false, Dword(Search, "IsDeviceSearchHistoryEnabled", 0))
    };

    public static readonly string[] DeferredIds =
    {
        "diagnostic-required", "search-location", "diagnostic-dumps", "diagnostic-logs", "diagnostic-viewer-cache"
    };

    public static readonly string[] ExcludedIds =
    {
        "recall-snapshots", "activity-upload", "diagnostic-device-name", "recall-user-pause", "activity-local"
    };

    public static Entry[] Load()
    {
        using (var stream = typeof(TelemetryPrivacy).Assembly.GetManifestResourceStream(Resource))
        using (var reader = new StreamReader(stream))
        {
            var catalog = new JavaScriptSerializer().Deserialize<Document>(reader.ReadToEnd());
            var expected = StagedRules.Select(rule => rule.Id).Distinct().Concat(DeferredIds).Concat(ExcludedIds);
            if (catalog.schema_version != "0.3" || catalog.category != "telemetry-privacy" ||
                !catalog.optimizations.Select(entry => entry.id).OrderBy(id => id, StringComparer.Ordinal)
                    .SequenceEqual(expected.OrderBy(id => id, StringComparer.Ordinal)) ||
                catalog.optimizations.Any(entry => entry.implementation_ref.rule_id != entry.id ||
                    !entry.name.Complete || !entry.description.Complete))
                throw new InvalidDataException("Unexpected section 01 catalog binding.");
            return catalog.optimizations.Where(entry => !ExcludedIds.Contains(entry.id)).ToArray();
        }
    }

    // These are reviewed navigation targets, independent of links or commands in the catalog.
    public static string SettingsUri(string id)
    {
        switch (id)
        {
            case "diagnostic-required":
            case "diagnostic-typing":
            case "tailored-experiences":
            case "feedback-prompts":
            case "diagnostic-viewer-cache":
                return "ms-settings:privacy-feedback";
            case "language-list":
            case "app-launch-tracking":
            case "suggested-settings-content":
            case "advertising-id":
                return "ms-settings:privacy-general";
            case "online-speech":
                return "ms-settings:privacy-speech";
            case "voice-activation":
                return "ms-settings:privacy-voiceactivation";
            case "app-diagnostics-access":
                return "ms-settings:privacy-appdiagnostics";
            case "clipboard-cloud":
            case "clipboard-auto-upload":
                return "ms-settings:clipboard";
            case "search-cloud":
            case "search-cloud-file-providers":
            case "search-highlights":
            case "search-local-history":
                return "ms-settings:search-permissions";
            default:
                return null;
        }
    }

    private static Field Dword(string path, string name, int desired) { return new Field(path, name, desired); }
    private static Rule Single(string id, bool consent, Field field) { return new Rule(id, null, consent, null, field); }

    private static bool Enabled(IStore store, Field field)
    {
        var current = store.Read(field);
        return current != null && field.Accepts(current) && Equals(current.Data, 1);
    }

    private static bool HasPendingChange(IStore store, string id, Field field)
    {
        var original = store.ReadOriginal(id);
        var current = store.Read(field);
        if (original == null)
            return false;
        var saved = original[0];
        return saved == null ? current != null : current == null || !field.Accepts(current) || !Equals(saved.Data, current.Data);
    }
}
