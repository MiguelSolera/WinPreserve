using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal static class StartupChanges
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Backup = @"Software\WinPreserve\StartupBackup";
    private const string Baseline = @"Software\WinPreserve\StartupBaseline";
    private const string Approval = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly string[] Allowed = { "OneDrive", "Teams", "com.squirrel.Teams.Teams" };
    private static readonly Mutex Gate = new Mutex(false, @"Local\WinPreserve.StartupChanges");

    internal enum State { Unavailable, Available, Applied, Conflict }

    internal sealed class Observation
    {
        public bool Known, Recommended, Changed;
    }

    public sealed class Snapshot
    {
        public string Command { get; set; }
        public int Kind { get; set; }
        public byte[] ApprovalBytes { get; set; }
    }

    public static Observation Observe(string name, bool capture)
    {
        var observation = new Observation();
        WithLock(name, delegate
        {
            if (name == "OneDrive" && !OneDriveContextSupported())
                return;
            var current = ReadCurrent(name);
            var original = ReadOriginal(name, capture);
            observation.Known = IsKnown(name, current) && IsInstalled(name) &&
                (name != "OneDrive" || (OneDriveTargetExists(current) &&
                    (original == null || (IsKnown(name, original) && OneDriveTargetExists(original)))));
            if (!observation.Known)
                return;
            if (original == null && capture)
            {
                StoreOriginal(name, current);
                original = current;
            }
            observation.Recommended = current.Command != null &&
                (current.ApprovalBytes == null || current.ApprovalBytes[0] == 2);
            observation.Changed = original != null && IsKnown(name, original) && !Same(original, current);
        });
        return observation;
    }

    public static void Apply(string name)
    {
        WithLock(name, delegate
        {
            var before = ReadCurrent(name);
            var observation = Observe(name, true);
            if (!observation.Recommended || !Same(before, ReadCurrent(name)))
                throw new InvalidOperationException("Startup entry changed.");
            using (var run = Registry.CurrentUser.OpenSubKey(Run, true))
            {
                run.DeleteValue(name);
                run.Flush();
            }
            if (ReadCurrent(name).Command != null)
                throw new InvalidOperationException("Startup change could not be verified.");
        });
    }

    public static void Restore(string name)
    {
        WithLock(name, delegate
        {
            var original = ReadOriginal(name);
            var current = ReadCurrent(name);
            if (original == null || Same(original, current))
                return;
            if (name == "OneDrive" && (!OneDriveContextSupported() || !IsInstalled(name) ||
                !OneDriveTargetExists(current) || !OneDriveTargetExists(original)))
                throw new InvalidOperationException("OneDrive context has changed.");
            if (!IsKnown(name, original) || !IsKnown(name, current) || !Same(current, ReadCurrent(name)))
                throw new InvalidOperationException("Startup restoration cannot be verified.");

            if (original.Command != current.Command || original.Kind != current.Kind)
            {
                using (var run = Registry.CurrentUser.CreateSubKey(Run))
                {
                    if (original.Command == null)
                        run.DeleteValue(name, false);
                    else
                        run.SetValue(name, original.Command, (RegistryValueKind)original.Kind);
                    run.Flush();
                }
            }
            if (!SameBytes(original.ApprovalBytes, current.ApprovalBytes))
                using (var approval = Registry.CurrentUser.CreateSubKey(Approval))
                {
                    if (original.ApprovalBytes == null)
                        approval.DeleteValue(name, false);
                    else
                        approval.SetValue(name, original.ApprovalBytes, RegistryValueKind.Binary);
                    approval.Flush();
                }
            if (!Same(original, ReadCurrent(name)))
                throw new InvalidOperationException("Startup restoration could not be verified.");
        });
    }

    private static bool OneDriveContextSupported()
    {
        int build;
        Scan.WindowsLabel(out build);
        if (build < 22000)
            return false;

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                {
                    foreach (string path in new[] { @"Software\Policies\Microsoft\OneDrive",
                        @"Software\Policies\Microsoft\Windows\OneDrive" })
                        using (var policy = root.OpenSubKey(path))
                            if (policy != null && (policy.ValueCount != 0 || policy.SubKeyCount != 0))
                                return false;

                    using (var alternate = root.OpenSubKey(Approval + "32"))
                        if (alternate != null && alternate.GetValue("OneDrive") != null)
                            return false;
                    if (hive == RegistryHive.LocalMachine)
                        using (var systemRun = root.OpenSubKey(Run))
                            if (systemRun != null && systemRun.GetValue("OneDrive") != null)
                                return false;
                }
        return true;
    }

    private static bool OneDriveTargetExists(Snapshot snapshot)
    {
        if (snapshot.Command == null)
            return true;
        string command = (snapshot.Kind == (int)RegistryValueKind.ExpandString
            ? Environment.ExpandEnvironmentVariables(snapshot.Command) : snapshot.Command).Trim();
        int end = command.IndexOf('"', 1);
        return command.Length > 1 && command[0] == '"' && end > 1 && File.Exists(command.Substring(1, end - 1));
    }

    private static Snapshot ReadCurrent(string name)
    {
        using (var run = Registry.CurrentUser.OpenSubKey(Run))
        using (var approval = Registry.CurrentUser.OpenSubKey(Approval))
        {
            var value = Read(run, name);
            object flag = approval == null ? null : approval.GetValue(name);
            return new Snapshot
            {
                Command = value == null ? null : value.Text ?? "",
                Kind = value == null ? 0 : (int)value.Kind,
                ApprovalBytes = flag == null ? null : flag as byte[] ?? new byte[0]
            };
        }
    }

    private static Snapshot ReadOriginal(string name, bool migrate = false)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(Baseline))
        {
            string json = key == null ? null : key.GetValue(name) as string;
            if (json != null)
                return new JavaScriptSerializer().Deserialize<Snapshot>(json);
        }
        using (var backup = Registry.CurrentUser.OpenSubKey(Backup))
        {
            var legacy = Read(backup, name);
            if (!MatchesApplication(name, legacy))
                return null;
            var original = new Snapshot
            {
                Command = legacy.Text, Kind = (int)legacy.Kind, ApprovalBytes = ReadCurrent(name).ApprovalBytes
            };
            if (migrate)
                StoreOriginal(name, original);
            return original;
        }
    }

    private static void StoreOriginal(string name, Snapshot original)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(Baseline))
        {
            key.SetValue(name, new JavaScriptSerializer().Serialize(original));
            key.Flush();
        }
    }

    private static bool IsKnown(string name, Snapshot snapshot)
    {
        var bytes = snapshot.ApprovalBytes;
        return (bytes == null || (bytes.Length == 12 && (bytes[0] == 2 || bytes[0] == 3) &&
            bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0)) &&
            (snapshot.Command == null || MatchesApplication(name, new Entry
            {
                Text = snapshot.Command, Kind = (RegistryValueKind)snapshot.Kind
            }));
    }

    private static bool Same(Snapshot left, Snapshot right)
    {
        return left.Command == right.Command && left.Kind == right.Kind && SameBytes(left.ApprovalBytes, right.ApprovalBytes);
    }

    private static bool SameBytes(byte[] left, byte[] right)
    {
        return left == null ? right == null : right != null && left.SequenceEqual(right);
    }

    private static bool IsInstalled(string name)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
            return false;
        if (name == "Teams")
            return File.Exists(Path.Combine(local, @"Microsoft\WindowsApps\MSTeams_8wekyb3d8bbwe\ms-teams.exe"));
        if (name == "com.squirrel.Teams.Teams")
            return File.Exists(Path.Combine(local, @"Microsoft\Teams\Update.exe"));
        return File.Exists(Path.Combine(local, @"Microsoft\OneDrive\OneDrive.exe")) ||
            new[] { local, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
                .Where(root => !string.IsNullOrEmpty(root)).Any(root => File.Exists(Path.Combine(root, @"Microsoft OneDrive\OneDrive.exe")));
    }

    private static void WithLock(string name, Action action)
    {
        if (!Allowed.Contains(name, StringComparer.Ordinal))
            throw new ArgumentException("Unknown startup entry.");
        try
        {
            if (!Gate.WaitOne(3000))
                throw new TimeoutException("Another instance is changing startup entries.");
        }
        catch (AbandonedMutexException) { }
        try { action(); }
        finally { Gate.ReleaseMutex(); }
    }

    private static bool MatchesApplication(string name, Entry value)
    {
        if (value == null || value.Text == null || (value.Kind != RegistryValueKind.String && value.Kind != RegistryValueKind.ExpandString))
            return false;
        string command = value.Kind == RegistryValueKind.ExpandString ?
            Environment.ExpandEnvironmentVariables(value.Text).Trim() : value.Text.Trim();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (name == "OneDrive")
        {
            var roots = new[] { local, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
            return (!string.IsNullOrEmpty(local) && string.Equals(command,
                "\"" + Path.Combine(local, @"Microsoft\OneDrive\OneDrive.exe") + "\" /background",
                StringComparison.OrdinalIgnoreCase)) || roots.Where(root => !string.IsNullOrEmpty(root)).Any(root =>
                string.Equals(command, "\"" + Path.Combine(root, @"Microsoft OneDrive\OneDrive.exe") + "\" /background",
                    StringComparison.OrdinalIgnoreCase));
        }
        if (name == "Teams")
        {
            if (string.IsNullOrEmpty(local))
                return false;
            string target = "\"" + Path.Combine(local, @"Microsoft\WindowsApps\MSTeams_8wekyb3d8bbwe\ms-teams.exe") + "\"";
            return string.Equals(command, target + " msteams:system-initiated", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command, target + " \"msteams:system-initiated\"", StringComparison.OrdinalIgnoreCase);
        }
        string teams = Path.Combine(local, @"Microsoft\Teams\Update.exe");
        return string.Equals(command, "\"" + teams + "\" --processStart \"Teams.exe\" --process-start-args \"--system-initiated\"",
            StringComparison.OrdinalIgnoreCase);
    }

    private static Entry Read(RegistryKey key, string name)
    {
        if (key == null)
            return null;
        object data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return data == null ? null : new Entry { Text = data as string, Kind = key.GetValueKind(name) };
    }

    private sealed class Entry
    {
        public string Text;
        public RegistryValueKind Kind;

    }
}
