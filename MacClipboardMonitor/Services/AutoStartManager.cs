using System;
using System.Diagnostics;
using System.IO;

namespace MacClipboardMonitor.Services;

public static class AutoStartManager
{
    private const string PlistName = "com.smartraccoon.macclipboardmonitor.plist";

    private static string LaunchAgentsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");

    private static string PlistPath => Path.Combine(LaunchAgentsDir, PlistName);

    public static void Apply(bool enabled)
    {
        if (enabled) RegisterAutoStart();
        else UnregisterAutoStart();
    }

    public static void RegisterAutoStart()
    {
        try
        {
            string? executablePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(executablePath)) return;

            if (!Directory.Exists(LaunchAgentsDir))
                Directory.CreateDirectory(LaunchAgentsDir);

            // NOTA: Sin KeepAlive para que el usuario pueda cerrar la app manualmente.
            string plistContent = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
    <key>Label</key>
    <string>com.smartraccoon.macclipboardmonitor</string>
    <key>ProgramArguments</key>
    <array>
        <string>{executablePath}</string>
    </array>
    <key>RunAtLoad</key>
    <true/>
</dict>
</plist>";

            if (!File.Exists(PlistPath) || !File.ReadAllText(PlistPath).Contains(executablePath) || File.ReadAllText(PlistPath).Contains("KeepAlive"))
            {
                if (File.Exists(PlistPath))
                    UnloadPlist();

                File.WriteAllText(PlistPath, plistContent);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "launchctl",
                    Arguments = $"load -w {PlistPath}",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
        }
        catch
        {
            // En producción, aquí podrías registrar el error en un log local
        }
    }

    public static void UnregisterAutoStart()
    {
        try
        {
            if (!File.Exists(PlistPath)) return;
            UnloadPlist();
            File.Delete(PlistPath);
        }
        catch
        {
            // Best-effort
        }
    }

    private static void UnloadPlist()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "launchctl",
            Arguments = $"unload -w {PlistPath}",
            CreateNoWindow = true,
            UseShellExecute = false
        })?.WaitForExit(2000);
    }
}
