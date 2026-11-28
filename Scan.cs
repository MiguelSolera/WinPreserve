using System;
using System.IO;
using Microsoft.Win32;

internal static class Scan
{
    public static string WindowsLabel(out int windows11Build)
    {
        windows11Build = 0;
        using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var version = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
        {
            int build;
            if (version == null || !int.TryParse(Convert.ToString(version.GetValue("CurrentBuildNumber")), out build))
                return Strings.Get("Windows · versión desconocida");

            bool client = Equals(version.GetValue("InstallationType"), "Client");
            if (client && build >= 22000)
                windows11Build = build;
            string name = !client ? "Windows Server" : windows11Build > 0 ? "Windows 11" : "Windows";
            string release = Convert.ToString(version.GetValue("DisplayVersion"));
            return name + " · " + (string.IsNullOrWhiteSpace(release) ? Strings.Get("compilación ") + build : release);
        }
    }

    public static bool HasWordPad()
    {
        string programFiles = Environment.GetEnvironmentVariable("ProgramW6432");
        if (string.IsNullOrEmpty(programFiles))
            programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return File.Exists(Path.Combine(programFiles, @"Windows NT\Accessories\wordpad.exe"));
    }
}
