using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

internal static class StartupChanges
{
    internal sealed class Observation { public bool Known, Recommended, Changed; }
}

internal static class TelemetryPrivacyTests
{
    private sealed class MemoryStore : TelemetryPrivacy.IStore
    {
        private readonly Dictionary<string, TelemetryPrivacy.Value> values = new Dictionary<string, TelemetryPrivacy.Value>();
        private readonly Dictionary<string, TelemetryPrivacy.Value[]> originals = new Dictionary<string, TelemetryPrivacy.Value[]>();
        public readonly Dictionary<string, TelemetryPrivacy.Value> Defaults = new Dictionary<string, TelemetryPrivacy.Value>();
        public bool Compatible = true;
        public bool RefuseWrite;
        public bool SkipWrite;
        public bool DiagnosticFlag = true;
        public bool OptionalDiagnosticsEnabled { get { return DiagnosticFlag; } }
        public bool IsCompatible(TelemetryPrivacy.Rule rule) { return Compatible; }
        public TelemetryPrivacy.Value Read(TelemetryPrivacy.Field field) { return Lookup(values, field.Name); }
        public TelemetryPrivacy.Value VerifiedDefault(TelemetryPrivacy.Field field) { return Lookup(Defaults, field.Name); }
        public TelemetryPrivacy.Value[] ReadOriginal(string id)
        {
            TelemetryPrivacy.Value[] value;
            return originals.TryGetValue(id, out value) ? (TelemetryPrivacy.Value[])value.Clone() : null;
        }
        public void SaveOriginalIfMissing(string id, TelemetryPrivacy.Value[] values)
        {
            if (!originals.ContainsKey(id))
                originals.Add(id, (TelemetryPrivacy.Value[])values.Clone());
        }
        public bool TryReplace(TelemetryPrivacy.Field[] fields, TelemetryPrivacy.Value[] expected, TelemetryPrivacy.Value[] replacement)
        {
            if (RefuseWrite || fields.Where((field, index) => !ReferenceEquals(Read(field), expected[index])).Any())
                return false;
            if (!SkipWrite)
                for (int i = 0; i < fields.Length; i++)
                    Set(fields[i].Name, replacement[i]);
            return true;
        }
        public void Set(string name, TelemetryPrivacy.Value value)
        {
            if (value == null)
                values.Remove(name);
            else
                values[name] = value;
        }
        private static TelemetryPrivacy.Value Lookup(Dictionary<string, TelemetryPrivacy.Value> source, string name)
        {
            TelemetryPrivacy.Value value;
            return source.TryGetValue(name, out value) ? value : null;
        }
    }

    private static void Main()
    {
        var entries = TelemetryPrivacy.Load();
        Check(entries.Length == 21 && TelemetryPrivacy.ExcludedIds.All(id => entries.All(entry => entry.id != id)), "catalog inclusion");
        Check(entries.Count(entry => TelemetryPrivacy.SettingsUri(entry.id) != null) == 18 &&
            TelemetryPrivacy.ExcludedIds.All(id => TelemetryPrivacy.SettingsUri(id) == null), "manual settings destinations");
        Check(TelemetryPrivacy.StagedRules.Length == 17 && TelemetryPrivacy.DeferredIds.Length == 5, "reviewed IDs");
        foreach (var rule in TelemetryPrivacy.StagedRules)
            RoundTrip(rule);
        CheckIndependentCloudControls();
        CheckClipboardAlternatives();
        CheckOriginalAbsence();
        CheckOptionalDiagnostics();
        Console.WriteLine("PASS {0}: 21 admitted IDs, 5 exclusions, 17 simulated adapters and dependency cases.",
            TelemetryPrivacy.Revision);
    }

    private static void RoundTrip(TelemetryPrivacy.Rule rule)
    {
        var store = new MemoryStore();
        store.Set("EnableClipboardHistory", Dword(1));
        store.Set("EnableCloudClipboard", Dword(1));
        foreach (var field in rule.Fields)
            store.Set(field.Name, field.Kind == RegistryValueKind.String
                ? new TelemetryPrivacy.Value(RegistryValueKind.String, "Allow")
                : field.Kind == RegistryValueKind.QWord ? new TelemetryPrivacy.Value(RegistryValueKind.QWord, 1234L)
                : Dword(1 - (int)field.Desired));
        Check(rule.Observe(store, true).Recommended, rule.SnapshotId + " detection");
        store.Compatible = false;
        Check(!rule.Observe(store, true).Known && !rule.Apply(store, true), rule.SnapshotId + " incompatible");
        store.Compatible = true;
        if (rule.IndividualConsent)
            Check(!rule.Apply(store, false), rule.SnapshotId + " consent");
        store.RefuseWrite = true;
        Check(!rule.Apply(store, true) && rule.Observe(store, false).Recommended, rule.SnapshotId + " write failure");
        store.RefuseWrite = false;
        store.SkipWrite = true;
        Check(!rule.Apply(store, true), rule.SnapshotId + " verification failure");
        store.SkipWrite = false;
        Check(rule.Apply(store, true), rule.SnapshotId + " apply");
        var result = rule.Observe(store, true);
        Check(result.Known && !result.Recommended && result.Changed, rule.SnapshotId + " optimized state");
        store.Compatible = false;
        Check(!rule.Restore(store), rule.SnapshotId + " restoration blocked");
        store.Compatible = true;
        Check(rule.Restore(store) && rule.Observe(store, false).Recommended && !rule.Observe(store, false).Changed,
            rule.SnapshotId + " exact restoration");
        var fieldToCorrupt = rule.Fields[0];
        store.Set(fieldToCorrupt.Name, new TelemetryPrivacy.Value(RegistryValueKind.Binary, "unknown"));
        Check(!rule.Observe(store, true).Known && !rule.Apply(store, true) && !rule.Restore(store), rule.SnapshotId + " unknown");
    }

    private static void CheckIndependentCloudControls()
    {
        var msa = Find("search-cloud", "msa");
        var aad = Find("search-cloud", "aad");
        var store = new MemoryStore();
        store.Set(msa.Fields[0].Name, Dword(1));
        Check(msa.Apply(store, true) && !aad.Observe(store, true).Known, "cloud control absent");
        store.Set(aad.Fields[0].Name, Dword(1));
        Check(aad.Observe(store, true).Recommended && !msa.Observe(store, true).Recommended, "cloud controls independent");
        Check(msa.Restore(store) && Equals(store.Read(aad.Fields[0]).Data, 1), "cloud original independent");
    }

    private static void CheckClipboardAlternatives()
    {
        var sync = Find("clipboard-cloud", null);
        var upload = Find("clipboard-auto-upload", null);
        var store = new MemoryStore();
        store.Set("EnableClipboardHistory", Dword(1));
        store.Set("EnableCloudClipboard", Dword(1));
        store.Set("CloudClipboardAutomaticUpload", Dword(1));
        Check(upload.Apply(store, true) && !sync.Apply(store, true), "clipboard alternatives must stay exclusive");
        Check(upload.Restore(store) && sync.Apply(store, true) && !upload.Apply(store, true), "clipboard dependency");
        Check(sync.Restore(store) && Equals(store.Read(upload.Fields[0]).Data, 1), "clipboard restoration must not touch the other control");
    }

    private static void CheckOriginalAbsence()
    {
        var rule = Find("advertising-id", null);
        var store = new MemoryStore();
        Check(!rule.Observe(store, true).Known && !rule.Apply(store, true), "unverified default");
        store.Defaults.Add(rule.Fields[0].Name, Dword(1));
        Check(rule.Observe(store, true).Recommended && rule.Apply(store, true) && rule.Restore(store) &&
            store.Read(rule.Fields[0]) == null, "restore original absence with a known default");
    }

    private static void CheckOptionalDiagnostics()
    {
        var rule = Find("diagnostic-typing", null);
        var store = new MemoryStore { DiagnosticFlag = false };
        store.Set(rule.Fields[0].Name, Dword(1));
        Check(!rule.Observe(store, true).Known && !rule.Apply(store, true), "typing requires optional diagnostics");
    }

    private static TelemetryPrivacy.Rule Find(string id, string variant)
    {
        return TelemetryPrivacy.StagedRules.Single(rule => rule.Id == id && rule.Variant == variant);
    }

    private static TelemetryPrivacy.Value Dword(int value) { return new TelemetryPrivacy.Value(RegistryValueKind.DWord, value); }
    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }
}
