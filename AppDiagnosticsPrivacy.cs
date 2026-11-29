using System;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

internal static class AppDiagnosticsPrivacy
{
    public const string RuleId = "app-diagnostics-access";
    private const string Baseline = @"Software\WinPreserve\PrivacyBaseline";
    private static readonly TelemetryPrivacy.Rule Rule = TelemetryPrivacy.StagedRules.Single(rule => rule.Id == RuleId);
    private static readonly Mutex Gate = new Mutex(false, @"Local\WinPreserve.AppDiagnosticsPrivacy");

    // Analysis stays read-only. The first confirmed change persists the original.
    public static StartupChanges.Observation Observe(bool capture) { return Locked(() => Rule.Observe(new Store(), false)); }
    public static void Apply() { Change(false); }
    public static void Restore() { Change(true); }

    private static void Change(bool restore)
    {
        if (!Locked(() => restore ? Rule.Restore(new Store()) : Rule.Apply(new Store(), true)))
            throw new InvalidOperationException("The app diagnostics change could not be verified.");
    }

    private static T Locked<T>(Func<T> work)
    {
        try
        {
            if (!Gate.WaitOne(3000))
                throw new TimeoutException("Another instance is reviewing app diagnostics.");
        }
        catch (AbandonedMutexException) { }
        try { return work(); }
        finally { Gate.ReleaseMutex(); }
    }

    private sealed class Store : TelemetryPrivacy.IStore
    {
        public bool OptionalDiagnosticsEnabled { get { return false; } }
        public TelemetryPrivacy.Value VerifiedDefault(TelemetryPrivacy.Field field) { return null; }

        public bool IsCompatible(TelemetryPrivacy.Rule rule)
        {
            int build;
            Scan.WindowsLabel(out build);
            if (rule != Rule || build < 22000)
                return false;
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    using (var root = RegistryKey.OpenBaseKey(hive, view))
                        if (HasPolicy(root, @"Software\Policies\Microsoft\Windows\AppPrivacy") ||
                            HasPolicy(root, @"Software\Microsoft\PolicyManager\current\device\Privacy"))
                            return false;
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                var field = Rule.Fields[0];
                var device = ReadValue(root, field.Path, field.Name);
                return field.Accepts(device) && Equals(device.Data, "Allow");
            }
        }

        public TelemetryPrivacy.Value Read(TelemetryPrivacy.Field field)
        {
            return ReadValue(Registry.CurrentUser, field.Path, field.Name);
        }

        public TelemetryPrivacy.Value[] ReadOriginal(string id)
        {
            var original = ReadValue(Registry.CurrentUser, Baseline, id);
            return original == null ? null : new[] { original };
        }

        public void SaveOriginalIfMissing(string id, TelemetryPrivacy.Value[] values)
        {
            if (ReadOriginal(id) != null)
                return;
            if (id != RuleId || values.Length != 1 || !Rule.Fields[0].Accepts(values[0]))
                throw new InvalidOperationException("The original value was not recognized.");
            using (var key = Registry.CurrentUser.CreateSubKey(Baseline))
            {
                key.SetValue(id, values[0].Data, values[0].Kind);
                key.Flush();
            }
        }

        public bool TryReplace(TelemetryPrivacy.Field[] fields, TelemetryPrivacy.Value[] expected, TelemetryPrivacy.Value[] replacement)
        {
            var field = Rule.Fields[0];
            if (fields.Length != 1 || fields[0] != field || !field.Accepts(expected[0]) ||
                !field.Accepts(replacement[0]) || !IsCompatible(Rule))
                return false;
            using (var key = Registry.CurrentUser.OpenSubKey(field.Path, true))
            {
                if (key == null || !Equals(key.GetValue(field.Name), expected[0].Data) ||
                    key.GetValueKind(field.Name) != expected[0].Kind)
                    return false;
                key.SetValue(field.Name, replacement[0].Data, replacement[0].Kind);
                key.Flush();
                return Equals(key.GetValue(field.Name), replacement[0].Data) && key.GetValueKind(field.Name) == replacement[0].Kind;
            }
        }

        private static bool HasPolicy(RegistryKey root, string path)
        {
            using (var key = root.OpenSubKey(path))
                return key != null && key.GetValueNames().Concat(key.GetSubKeyNames()).Any(name =>
                    name.StartsWith("LetAppsGetDiagnosticInfo", StringComparison.OrdinalIgnoreCase));
        }

        private static TelemetryPrivacy.Value ReadValue(RegistryKey root, string path, string name)
        {
            using (var key = root.OpenSubKey(path))
            {
                object data = key == null ? null : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                return data == null ? null : new TelemetryPrivacy.Value(key.GetValueKind(name), data);
            }
        }
    }
}
