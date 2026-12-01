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
                    if (policy.GetValue(name) != null)
                        throw new InvalidOperationException("The original Edge preference could not be verified.");
                }
                backup.DeleteValue(name);
                backup.Flush();
            }
        });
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
