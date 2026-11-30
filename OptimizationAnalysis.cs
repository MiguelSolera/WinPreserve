using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

internal static class OptimizationAnalysis
{
    internal enum Result { Unknown, Optimized, Optimizable, Managed, Unavailable, PerApp }

    internal delegate object ReadValue(RegistryHive hive, RegistryView view, string path, string name);
    internal delegate string[] ReadSubkeys(RegistryHive hive, RegistryView view, string path);

    private const string Current = @"Software\Microsoft\Windows\CurrentVersion\";
    private const string Policies = @"Software\Policies\Microsoft\Windows\";
    private const string Mdm = @"Software\Microsoft\PolicyManager\current\device\";
    private const string Cloud = Policies + "CloudContent";
    private const string Data = Policies + "DataCollection";
    private const string Consent = Current + @"CapabilityAccessManager\ConsentStore\";
    private const string MicrophoneConsent = Consent + "microphone";
    private const string Clipboard = @"Software\Microsoft\Clipboard";
    private const string Content = Current + "ContentDeliveryManager";
    private const string SearchPolicy = Policies + "Windows Search";
    private const string Speech = @"Software\Microsoft\Speech_OneCore\Settings\";
    private const string Intent = Current + @"CloudExperienceHost\Intent\";
    private static readonly string[] RecommendationValues =
        { "SubscribedContent-338393Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled" };
    private static readonly string[] DeviceIntents =
        { "gaming", "family", "creative", "entertainment", "schoolwork", "business", "developer" };

    internal static Dictionary<string, int> ObserveSubsettings(int build, ReadValue read)
    {
        var values = new Dictionary<string, int>();
        try
        {
            if (build < 10240)
                return values;
            if (!HasPolicy(read, Cloud, "DisableWindowsSpotlightOnSettings") &&
                !HasPolicy(read, Mdm + "Experience", "AllowWindowsSpotlightOnSettings"))
                foreach (string name in RecommendationValues)
                    AddBinary(values, name, User(read, Content, name));
            if (build >= 22000)
            {
                AddBinary(values, "SubscribedContent-310093Enabled", User(read, Content, "SubscribedContent-310093Enabled"));
                AddBinary(values, "ScoobeSystemSettingEnabled",
                    User(read, Current + "UserProfileEngagement", "ScoobeSystemSettingEnabled"));
                foreach (string intent in DeviceIntents)
                    AddBinary(values, intent, User(read, Intent + intent, "Intent"));
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (SecurityException) { }
        catch (IOException) { }
        return values;
    }

    private static void AddBinary(Dictionary<string, int> values, string key, object value)
    {
        if (Equals(value, 0) || Equals(value, 1))
            values.Add(key, (int)value);
    }

    internal static Dictionary<string, string> ObserveMicrophonePermissions(int build, ReadValue read, ReadSubkeys subkeys)
    {
        if (build < 10240) return null;
        try
        {
            var names = subkeys(RegistryHive.CurrentUser, RegistryView.Registry64, MicrophoneConsent);
            if (names == null) return null;

            var permissions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
            {
                var value = User(read, MicrophoneConsent + "\\" + name, "Value") as string;
                if (value == "Allow" || value == "Deny")
                    permissions[name] = value;
            }
            return permissions;
        }
        catch (UnauthorizedAccessException) { return null; }
        catch (SecurityException) { return null; }
        catch (IOException) { return null; }
    }

    internal static bool MicrophonePermissionsChanged(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        if (before == null || after == null) return false;
        foreach (var permission in after)
        {
            string previous;
            if (before.TryGetValue(permission.Key, out previous))
            {
                if (previous != permission.Value) return true;
            }
            else if (permission.Value == "Deny")
                return true;
        }
        return false;
    }

    internal static Result Observe(string id, int build, ReadValue read)
    {
        if (build < 10240)
            return Result.Unavailable;

        try
        {
            switch (id)
            {
                case "optional-diagnostics":
                    if (HasPolicy(read, Data, "AllowTelemetry") || HasPolicy(read, Mdm + "System", "AllowTelemetry"))
                        return Result.Managed;
                    object level = Machine(read, Current + @"Policies\DataCollection", "AllowTelemetry");
                    object maximum = Machine(read, Current + @"Policies\DataCollection", "MaxTelemetryAllowed");
                    if (!(level is int) || !(maximum is int) || !Equals(level, maximum))
                        return Result.Unknown;
                    if ((int)level == 0 || (int)level == 1)
                        return Result.Optimized;
                    return (int)level == 3 ? Result.Optimizable : Result.Unknown;
                case "tailored":
                    return Preference(read, Current + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled",
                        Cloud, "DisableTailoredExperiencesWithDiagnosticData", "Experience", "AllowTailoredExperiencesWithDiagnosticData");
                case "typing-samples":
                    if (HasPolicy(read, Data, "AllowTelemetry") ||
                        HasPolicy(read, Mdm + "System", "AllowTelemetry") ||
                        HasPolicy(read, Policies + "TextInput", "AllowLinguisticDataCollection"))
                        return Result.Managed;
                    return Binary(User(read, @"Software\Microsoft\Input\TIPC", "Enabled"));
                case "advertising":
                    return Preference(read, Current + "AdvertisingInfo", "Enabled",
                        Policies + "AdvertisingInfo", "DisabledByGroupPolicy", "Privacy", "DisableAdvertisingId");
                case "feedback":
                    if (HasPolicy(read, Data, "DoNotShowFeedbackNotifications") ||
                        HasPolicy(read, Mdm + "System", "DoNotShowFeedbackNotifications") ||
                        HasPolicy(read, Mdm + "Experience", "DoNotShowFeedbackNotifications"))
                        return Result.Managed;
                    const string feedback = @"Software\Microsoft\Siuf\Rules";
                    return Equals(User(read, feedback, "NumberOfSIUFInPeriod"), 0) &&
                        User(read, feedback, "PeriodInNanoSeconds") == null ? Result.Optimized : Result.Unknown;
                case "app-tracking":
                    return Preference(read, Current + @"Explorer\Advanced", "Start_TrackProgs",
                        Policies + "Explorer", "NoInstrumentation", "Privacy", "DisableLaunchTracking");
                case "settings-recommendations":
                    if (HasPolicy(read, Cloud, "DisableWindowsSpotlightOnSettings") ||
                        HasPolicy(read, Mdm + "Experience", "AllowWindowsSpotlightOnSettings"))
                        return Result.Managed;
                    return AnyEnabled(Array.ConvertAll(RecommendationValues, name => User(read, Content, name)));
                case "tips":
                    return Preference(read, Content, "SubscribedContent-338389Enabled",
                        Cloud, "DisableSoftLanding", "Experience", "AllowWindowsTips");
                case "delivery":
                    if (HasPolicy(read, Policies + "DeliveryOptimization", "DODownloadMode") ||
                        HasPolicy(read, Mdm + "DeliveryOptimization", "DODownloadMode"))
                        return Result.Managed;
                    return Delivery(Machine(read, Current + @"DeliveryOptimization\Settings", "DownloadMode"));
                case "device-usage":
                    if (build < 22000) return Result.Unavailable;
                    return AnyEnabled(Array.ConvertAll(DeviceIntents, key => User(read, Intent + key, "Intent")));
                case "camera": return Capability(read, "webcam", "LetAppsAccessCamera");
                case "microphone": return Capability(read, "microphone", "LetAppsAccessMicrophone");
                case "location": return Capability(read, "location", "LetAppsAccessLocation");
                case "contacts": return Capability(read, "contacts", "LetAppsAccessContacts");
                case "calendar": return Capability(read, "appointments", "LetAppsAccessCalendar");
                case "app-diagnostics": return Capability(read, "appDiagnostics", "LetAppsGetDiagnosticInfo");
                case "online-speech":
                    return Preference(read, Speech + "OnlineSpeechPrivacy", "HasAccepted",
                        Policies + "InputPersonalization", "AllowInputPersonalization", "Privacy", "AllowInputPersonalization");
                case "voice-activation":
                    if (build < 18362) return Result.Unavailable;
                    if (HasAppPolicy(read, "LetAppsActivateWithVoice") ||
                        HasAppPolicy(read, "LetAppsActivateWithVoiceAboveLock"))
                        return Result.Managed;
                    return Binary(User(read, Speech + @"VoiceActivation\UserPreferenceForAllApps", "AgentActivationEnabled"));
                case "recall":
                    if (build < 26100) return Result.Unavailable;
                    return HasPolicy(read, Policies + "WindowsAI", "DisableAIDataAnalysis") ||
                        HasPolicy(read, Policies + "WindowsAI", "AllowRecallEnablement") ||
                        HasPolicy(read, Mdm + "WindowsAI", "DisableAIDataAnalysis") ||
                        HasPolicy(read, Mdm + "WindowsAI", "AllowRecallEnablement") ? Result.Managed : Result.Unknown;
                case "clipboard":
                    if (HasPolicy(read, Policies + "System", "AllowCrossDeviceClipboard") ||
                        HasPolicy(read, Mdm + "Privacy", "AllowCrossDeviceClipboard"))
                        return Result.Managed;
                    return Binary(User(read, Clipboard, "EnableCloudClipboard"));
                case "widgets":
                    return Widgets(read, build);
                case "background-apps":
                    if (HasAppPolicy(read, "LetAppsRunInBackground")) return Result.Managed;
                    return build >= 22000 ? Result.PerApp :
                        Binary(User(read, Current + "BackgroundAccessApplications", "GlobalUserDisabled"), true);
                case "bing":
                    if (HasPolicy(read, SearchPolicy, "DisableWebSearch") ||
                        HasPolicy(read, SearchPolicy, "ConnectedSearchUseWeb") ||
                        HasPolicy(read, Mdm + "Search", "DoNotUseWebResults") ||
                        HasPolicy(read, Policies + "Explorer", "DisableSearchBoxSuggestions"))
                        return Result.Managed;
                    return build < 22000 ? Binary(User(read, Current + "Search", "BingSearchEnabled")) : Result.Unknown;
                case "activity-history":
                    if (HasPolicy(read, Policies + "System", "EnableActivityFeed") ||
                        HasPolicy(read, Policies + "System", "PublishUserActivities") ||
                        HasPolicy(read, Mdm + "Privacy", "EnableActivityFeed") ||
                        HasPolicy(read, Mdm + "Privacy", "PublishUserActivities"))
                        return Result.Managed;
                    return Binary(User(read, Current + "ActivityHistory", "StoreActivityHistory"));
                case "search-highlights":
                    return Preference(read, Current + "SearchSettings", "IsDynamicSearchBoxEnabled",
                        SearchPolicy, "EnableDynamicContentInWSB", "Search", "AllowSearchHighlights");
                case "phone-link":
                    return Preference(read, Current + "Mobility", "PhoneLinkEnabled",
                        Policies + "System", "EnableMmx", "Connectivity", "AllowPhonePCLinking");
                case "game-capture":
                    if (HasPolicy(read, Policies + "GameDVR", "AllowGameDVR") ||
                        HasPolicy(read, Mdm + "ApplicationManagement", "AllowGameDVR"))
                        return Result.Managed;
                    return Binary(User(read, Current + "GameDVR", "HistoricalCaptureEnabled"));
                case "edge-startup":
                    return Edge(read, "StartupBoostEnabled");
                case "edge-background":
                    return Edge(read, "BackgroundModeEnabled");
                case "cloud-downloads":
                    return build >= 16299 ? Result.PerApp : Result.Unavailable;
                default:
                    return Result.Unknown;
            }
        }
        catch (UnauthorizedAccessException) { return Result.Unavailable; }
        catch (SecurityException) { return Result.Unavailable; }
        catch (IOException) { return Result.Unavailable; }
    }

    private static Result Preference(ReadValue read, string path, string name,
        string policyPath, string policy, string mdmArea, string mdmPolicy)
    {
        if (HasPolicy(read, policyPath, policy) || HasPolicy(read, Mdm + mdmArea, mdmPolicy))
            return Result.Managed;
        return Binary(User(read, path, name));
    }

    private static Result Binary(object value, bool inverted = false)
    {
        if (Equals(value, inverted ? 1 : 0)) return Result.Optimized;
        if (Equals(value, inverted ? 0 : 1)) return Result.Optimizable;
        return Result.Unknown;
    }

    private static Result AnyEnabled(params object[] values)
    {
        bool complete = true;
        foreach (object value in values)
        {
            if (Equals(value, 1)) return Result.Optimizable;
            complete &= Equals(value, 0);
        }
        return complete ? Result.Optimized : Result.Unknown;
    }

    private static Result Delivery(object mode)
    {
        if (Equals(mode, 3)) return Result.Optimizable;
        if (Equals(mode, 0) || Equals(mode, 1) || Equals(mode, 99) || Equals(mode, 100))
            return Result.Optimized;
        // Group mode can include peers outside the LAN.
        return Result.Unknown;
    }

    private static Result Widgets(ReadValue read, int build)
    {
        if (build >= 22000)
        {
            if (HasPolicy(read, @"Software\Policies\Microsoft\Dsh", "AllowNewsAndInterests") ||
                HasPolicy(read, Mdm + "NewsAndInterests", "AllowNewsAndInterests"))
                return Result.Managed;
            object value = User(read, Current + @"Explorer\Advanced\TaskbarDa", "SystemSettings_DesktopTaskbar_Da");
            if (Equals(value, "0")) return Result.Optimized;
            if (Equals(value, "1")) return Result.Optimizable;
            return value == null ? Binary(User(read, Current + @"Explorer\Advanced", "TaskbarDa")) : Result.Unknown;
        }
        if (HasPolicy(read, Policies + "Windows Feeds", "EnableFeeds")) return Result.Managed;
        object feed = User(read, Current + "Feeds", "ShellFeedsTaskbarViewMode");
        if (Equals(feed, 2)) return Result.Optimized;
        return Equals(feed, 0) || Equals(feed, 1) ? Result.Optimizable : Result.Unknown;
    }

    private static bool HasAppPolicy(ReadValue read, string policy)
    {
        foreach (string suffix in new[] { "", "_ForceAllowTheseApps", "_ForceDenyTheseApps", "_UserInControlOfTheseApps" })
            if (HasPolicy(read, Policies + "AppPrivacy", policy + suffix) ||
                HasPolicy(read, Mdm + "Privacy", policy + suffix))
                return true;
        return false;
    }

    private static Result Capability(ReadValue read, string capability, string policy)
    {
        if (HasAppPolicy(read, policy)) return Result.Managed;
        object device = Machine(read, Consent + capability, "Value");
        object user = User(read, Consent + capability, "Value");
        if (Equals(device, "Deny") || Equals(user, "Deny"))
            return Result.Optimized;
        if (Equals(device, "Allow") && Equals(user, "Allow"))
            return Result.Optimizable;
        return Result.Unknown;
    }

    private static Result Edge(ReadValue read, string name)
    {
        return HasPolicy(read, @"Software\Policies\Microsoft\Edge", name)
            ? Result.Managed : Result.Unknown;
    }

    private static bool HasPolicy(ReadValue read, string path, string name)
    {
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            if (read(RegistryHive.LocalMachine, view, path, name) != null ||
                read(RegistryHive.CurrentUser, view, path, name) != null)
                return true;
        return false;
    }

    private static object User(ReadValue read, string path, string name)
    {
        return read(RegistryHive.CurrentUser, RegistryView.Registry64, path, name);
    }

    private static object Machine(ReadValue read, string path, string name)
    {
        return read(RegistryHive.LocalMachine, RegistryView.Registry64, path, name);
    }

    internal static object ReadRegistryValue(RegistryHive hive, RegistryView view, string path, string name)
    {
        using (var root = RegistryKey.OpenBaseKey(hive, view))
        using (var key = root.OpenSubKey(path, false))
            return key == null ? null : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    internal static string[] ReadRegistrySubkeys(RegistryHive hive, RegistryView view, string path)
    {
        using (var root = RegistryKey.OpenBaseKey(hive, view))
        using (var key = root.OpenSubKey(path, false))
            return key == null ? new string[0] : key.GetSubKeyNames();
    }
}
