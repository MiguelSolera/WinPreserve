using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

internal static class OptimizationAnalysis
{
    internal enum Result { Unknown, Optimized, Optimizable, Managed, Unavailable, PerApp, Observed }
    internal enum PowerMode { Balanced, Efficiency, Performance }

    internal static bool SupportsSystemPreference(string id)
    {
        switch (id)
        {
            case "clipboard-history": case "animation-effects": case "transparency-effects":
            case "game-mode": case "gamebar-controller": case "start-recommendations":
            case "recently-added-apps": case "local-search-history": case "cloud-search-personal": case "cloud-search-work":
            case "location-services": case "app-location":
            case "camera-device": case "camera-apps": case "camera-desktop":
            case "microphone-device": case "microphone-apps": case "microphone-desktop":
            case "email-access": case "tasks-access": case "notification-access": case "file-system-access":
            case "delivery-off": case "delivery-local": case "power-mode": case "clipboard-manual-sync":
                return true;
            default:
                return false;
        }
    }

    internal static PowerMode? ConfiguredPowerMode(bool onBattery)
    {
        try
        {
            Guid value;
            uint result = onBattery ? PowerGetUserConfiguredDCPowerMode(out value) : PowerGetUserConfiguredACPowerMode(out value);
            if (result != 0) return null;
            if (value == Guid.Empty) return PowerMode.Balanced;
            if (value == new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a")) return PowerMode.Efficiency;
            if (value == new Guid("ded574b5-45a0-4f42-8737-46345c09c238")) return PowerMode.Performance;
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }
        return null;
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetUserConfiguredACPowerMode(out Guid value);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetUserConfiguredDCPowerMode(out Guid value);

    private static Result ReadWindowsPreference(string typeName, string member, bool isStatic)
    {
        try
        {
            Type type = Type.GetType(typeName + ", Windows, ContentType=WindowsRuntime", false);
            if (type == null) return Result.Unknown;
            object value;
            if (isStatic)
            {
                var method = type.GetMethod(member, Type.EmptyTypes);
                value = method == null ? null : method.Invoke(null, null);
            }
            else
            {
                var property = type.GetProperty(member);
                value = property == null ? null : property.GetValue(Activator.CreateInstance(type), null);
            }
            if (value is bool) return (bool)value ? Result.Optimizable : Result.Optimized;
        }
        catch (TargetInvocationException) { }
        catch (TypeLoadException) { }
        catch (MissingMethodException) { }
        catch (COMException) { }
        catch (PlatformNotSupportedException) { }
        catch (UnauthorizedAccessException) { }
        return Result.Unknown;
    }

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
                    if (build >= 26100) return Result.Unknown;
                    return AnyEnabled(Array.ConvertAll(RecommendationValues, name => User(read, Content, name)));
                case "tips":
                    return Preference(read, Content, "SubscribedContent-338389Enabled",
                        Cloud, "DisableSoftLanding", "Experience", "AllowWindowsTips");
                case "delivery":
                case "delivery-off":
                case "delivery-local":
                    if (HasPolicy(read, Policies + "DeliveryOptimization", "DODownloadMode") ||
                        HasPolicy(read, Mdm + "DeliveryOptimization", "DODownloadMode"))
                        return Result.Managed;
                    var downloadMode = Machine(read, Current + @"DeliveryOptimization\Settings", "DownloadMode");
                    if (id == "delivery-off")
                    {
                        if (Equals(downloadMode, 0) || Equals(downloadMode, 99) || Equals(downloadMode, 100)) return Result.Optimized;
                        if (Equals(downloadMode, 1) || Equals(downloadMode, 2) || Equals(downloadMode, 3)) return Result.Optimizable;
                        return Result.Unknown;
                    }
                    if (id == "delivery-local")
                    {
                        if (Equals(downloadMode, 1)) return Result.Optimized;
                        if (Equals(downloadMode, 2) || Equals(downloadMode, 3)) return Result.Optimizable;
                        return Result.Unknown;
                    }
                    return Delivery(downloadMode);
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
                    var roaming = ReadWindowsPreference("Windows.ApplicationModel.DataTransfer.Clipboard", "IsRoamingEnabled", true);
                    return roaming == Result.Unknown ? Binary(User(read, Clipboard, "EnableCloudClipboard")) : roaming;
                case "clipboard-history":
                    if (HasPolicy(read, Policies + "System", "AllowClipboardHistory") ||
                        HasPolicy(read, Mdm + "Experience", "AllowClipboardHistory"))
                        return Result.Managed;
                    return ReadWindowsPreference("Windows.ApplicationModel.DataTransfer.Clipboard", "IsHistoryEnabled", true);
                case "clipboard-manual-sync":
                    if (HasPolicy(read, Policies + "System", "AllowCrossDeviceClipboard") ||
                        HasPolicy(read, Mdm + "Privacy", "AllowCrossDeviceClipboard"))
                        return Result.Managed;
                    return ReadWindowsPreference("Windows.ApplicationModel.DataTransfer.Clipboard", "IsRoamingEnabled", true) ==
                        Result.Optimized ? Result.Unavailable : Result.Unknown;
                case "animation-effects":
                    return ReadWindowsPreference("Windows.UI.ViewManagement.UISettings", "AnimationsEnabled", false);
                case "transparency-effects":
                    return ReadWindowsPreference("Windows.UI.ViewManagement.UISettings", "AdvancedEffectsEnabled", false);
                case "game-mode":
                    return Binary(User(read, @"Software\Microsoft\GameBar", "AutoGameModeEnabled"), true);
                case "gamebar-controller":
                    return Binary(User(read, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled"));
                case "start-recommendations":
                    return Preference(read, Current + @"Explorer\Advanced", "Start_IrisRecommendations",
                        Policies + "Explorer", "HideRecommendedSection", "Start", "HideRecommendedSection");
                case "recently-added-apps":
                    return Preference(read, Current + "Start", "ShowRecentList",
                        Policies + "Explorer", "HideRecentlyAddedApps", "Start", "HideRecentlyAddedApps");
                case "local-search-history":
                    return Preference(read, Current + "SearchSettings", "IsDeviceSearchHistoryEnabled",
                        SearchPolicy, "DisableSearchHistory", "Search", "DisableSearchHistory");
                case "cloud-search-personal":
                case "cloud-search-work":
                    return Preference(read, Current + "SearchSettings",
                        id == "cloud-search-personal" ? "IsMSACloudSearchEnabled" : "IsAADCloudSearchEnabled",
                        SearchPolicy, "AllowCloudSearch", "Search", "AllowCloudSearch");
                case "location-services": return CapabilityScope(read, "location", "LetAppsAccessLocation", RegistryHive.LocalMachine);
                case "app-location": return CapabilityScope(read, "location", "LetAppsAccessLocation", RegistryHive.CurrentUser);
                case "camera-device": return CapabilityScope(read, "webcam", "LetAppsAccessCamera", RegistryHive.LocalMachine);
                case "camera-apps": return CapabilityScope(read, "webcam", "LetAppsAccessCamera", RegistryHive.CurrentUser);
                case "camera-desktop": return CapabilityScope(read, @"webcam\NonPackaged", "LetAppsAccessCamera", RegistryHive.CurrentUser);
                case "microphone-device": return CapabilityScope(read, "microphone", "LetAppsAccessMicrophone", RegistryHive.LocalMachine);
                case "microphone-apps": return CapabilityScope(read, "microphone", "LetAppsAccessMicrophone", RegistryHive.CurrentUser);
                case "microphone-desktop": return CapabilityScope(read, @"microphone\NonPackaged", "LetAppsAccessMicrophone", RegistryHive.CurrentUser);
                case "email-access": return CapabilityScope(read, "email", "LetAppsAccessEmail", RegistryHive.LocalMachine);
                case "tasks-access": return CapabilityScope(read, "userDataTasks", "LetAppsAccessTasks", RegistryHive.LocalMachine);
                case "notification-access": return CapabilityScope(read, "userNotificationListener", "LetAppsAccessNotifications", RegistryHive.LocalMachine);
                case "file-system-access": return CapabilityScope(read, "broadFileSystemAccess", "LetAppsAccessFileSystem", RegistryHive.CurrentUser);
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

    private static Result CapabilityScope(ReadValue read, string capability, string policy, RegistryHive hive)
    {
        if (HasAppPolicy(read, policy)) return Result.Managed;
        object value = read(hive, RegistryView.Registry64, Consent + capability, "Value");
        if (Equals(value, "Deny")) return Result.Optimized;
        if (Equals(value, "Allow")) return Result.Optimizable;
        return Result.Unknown;
    }

    private static Result Edge(ReadValue read, string name)
    {
        if (HasPolicy(read, @"Software\Policies\Microsoft\Edge", name)) return Result.Managed;
        return EdgeExecutable(read) == null ? Result.Unavailable : Result.Unknown;
    }

    internal static string EdgeExecutable(ReadValue read)
    {
        const string appPath = Current + @"App Paths\msedge.exe";
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            string value = read(hive, view, appPath, "") as string;
            if (!string.IsNullOrEmpty(value) && File.Exists(value) && Path.IsPathRooted(value) &&
                string.Equals(Path.GetFileName(value), "msedge.exe", StringComparison.OrdinalIgnoreCase))
                return value;
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.LocalApplicationData })
        {
            var root = Environment.GetFolderPath(folder);
            if (string.IsNullOrEmpty(root)) continue;
            string path = Path.Combine(root, @"Microsoft\Edge\Application\msedge.exe");
            if (File.Exists(path)) return path;
        }
        return null;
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
