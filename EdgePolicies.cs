using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

internal static class EdgePolicies
{
    private const string PolicyPath = @"Software\Policies\Microsoft\Edge";
    private const string BackupPath = @"Software\WinPreserve\EdgePolicyBackup";
    private static readonly Mutex Gate = new Mutex(false, @"Local\WinPreserve.EdgePolicies");
    public const string StartupBoost = "StartupBoostEnabled";
    public const string BackgroundMode = "BackgroundModeEnabled";

    public static StartupChanges.Observation Observe(string name)
    {
        using (var backup = Registry.CurrentUser.OpenSubKey(BackupPath))
        using (var policy = Registry.CurrentUser.OpenSubKey(PolicyPath))
        {
            bool owned = backup != null && Equals(backup.GetValue(name), 1) &&
                policy != null && Equals(policy.GetValue(name), 0);
            return new StartupChanges.Observation { Known = owned && CompatibleEdge(name == StartupBoost ? 88 : 77), Changed = owned };
        }
    }

    public static StartupChanges.State Inspect(string name)
    {
        using (var backup = Registry.CurrentUser.OpenSubKey(BackupPath))
        using (var policy = Registry.CurrentUser.OpenSubKey(PolicyPath))
        {
            object current = policy == null ? null : policy.GetValue(name);
            if (backup != null && Equals(backup.GetValue(name), 1))
                return current == null || Equals(current, 0) ? StartupChanges.State.Applied : StartupChanges.State.Conflict;
            if (HasExistingPolicy(name) || !CompatibleEdge(name == StartupBoost ? 88 : 77))
                return StartupChanges.State.Unavailable;
            return StartupChanges.State.Available;
        }
    }

    public static void Apply(string name)
    {
        WithLock(name, delegate
        {
            if (Inspect(name) != StartupChanges.State.Available)
                throw new InvalidOperationException("Edge policy is already configured or unsupported.");
            using (var backup = Registry.CurrentUser.CreateSubKey(BackupPath))
            {
                // A marker records that the original value was absent.
                backup.SetValue(name, 1, RegistryValueKind.DWord);
                backup.Flush();
                if (HasExistingPolicy(name))
                    throw new InvalidOperationException("Edge policy changed.");
                using (var policy = Registry.CurrentUser.CreateSubKey(PolicyPath))
                {
                    policy.SetValue(name, 0, RegistryValueKind.DWord);
                    policy.Flush();
                }
            }
        });
    }

    public static void Restore(string name)
    {
        WithLock(name, delegate
        {
            using (var backup = Registry.CurrentUser.OpenSubKey(BackupPath, true))
            using (var policy = Registry.CurrentUser.OpenSubKey(PolicyPath, true))
            {
                if (backup == null || !Equals(backup.GetValue(name), 1))
                    throw new InvalidOperationException("No Edge policy backup.");
                object current = policy == null ? null : policy.GetValue(name);
                if (current != null)
                {
                    if (!Equals(current, 0))
                        throw new InvalidOperationException("Edge policy was modified elsewhere.");
                    policy.DeleteValue(name);
                    policy.Flush();
                }
                backup.DeleteValue(name);
                backup.Flush();
            }
        });
    }

    private static bool HasExistingPolicy(string name)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                {
                    if (HasValue(root, PolicyPath, name) || HasValue(root, PolicyPath + @"\Recommended", name))
                        return true;
                }
        return false;
    }

    private static bool HasValue(RegistryKey root, string path, string name)
    {
        using (var policy = root.OpenSubKey(path))
            return policy != null && policy.GetValue(name) != null;
    }

    private static bool CompatibleEdge(int minimum)
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.LocalApplicationData })
        {
            string root = Environment.GetFolderPath(folder);
            if (string.IsNullOrWhiteSpace(root))
                continue;
            string path = Path.Combine(root, @"Microsoft\Edge\Application\msedge.exe");
            if (File.Exists(path) && FileVersionInfo.GetVersionInfo(path).FileMajorPart >= minimum)
                return true;
        }
        return false;
    }

    private static void WithLock(string name, Action action)
    {
        if (name != StartupBoost && name != BackgroundMode)
            throw new ArgumentException("Unsupported policy.");
        try
        {
            if (!Gate.WaitOne(3000))
                throw new TimeoutException("Another instance is configuring Edge.");
        }
        catch (AbandonedMutexException) { }
        try { action(); }
        finally { Gate.ReleaseMutex(); }
    }
}
