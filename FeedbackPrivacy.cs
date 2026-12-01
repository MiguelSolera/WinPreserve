using Microsoft.Win32;

internal static class FeedbackPrivacy
{
    public const string RuleId = "feedback-prompts";
    private const string RulesPath = @"Software\Microsoft\Siuf\Rules";
    private const string Count = "NumberOfSIUFInPeriod";
    private const string Period = "PeriodInNanoSeconds";

    public static StartupChanges.Observation Observe()
    {
        int build;
        Scan.WindowsLabel(out build);
        if (build < 22000)
            return new StartupChanges.Observation();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                    if (HasPolicy(root, @"Software\Policies\Microsoft\Windows\DataCollection") ||
                        HasPolicy(root, @"Software\Microsoft\PolicyManager\current\device\System"))
                        return new StartupChanges.Observation();

        using (var rules = Registry.CurrentUser.OpenSubKey(RulesPath))
        {
            if (rules == null)
                return new StartupChanges.Observation();
            object count = rules.GetValue(Count);
            object period = rules.GetValue(Period);
            if (count != null && rules.GetValueKind(Count) != RegistryValueKind.DWord ||
                period != null && rules.GetValueKind(Period) != RegistryValueKind.QWord)
                return new StartupChanges.Observation();
            return Classify(count, period);
        }
    }

    internal static StartupChanges.Observation Classify(object count, object period)
    {
        if (count is int && (int)count == 0 && period == null)
            return new StartupChanges.Observation { Known = true };
        // Other layouts and defaults are still pending validation.
        return new StartupChanges.Observation();
    }

    private static bool HasPolicy(RegistryKey root, string path)
    {
        using (var key = root.OpenSubKey(path))
            return key != null && key.GetValue("DoNotShowFeedbackNotifications") != null;
    }
}
