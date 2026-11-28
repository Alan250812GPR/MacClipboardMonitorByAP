using System;
using System.Diagnostics;

namespace MacClipboardMonitor.Services;

// Resuelve el nombre de la app en primer plano (best-effort vía osascript).
public static class FrontmostAppService
{
    public static string? TryGetFrontmostAppName()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/osascript",
                Arguments = "-e \"tell application \\\"System Events\\\" to get name of first process whose frontmost is true\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null) return null;

            if (!process.WaitForExit(800))
            {
                try { process.Kill(); } catch { /* ignore */ }
                return null;
            }

            var name = process.StandardOutput.ReadToEnd().Trim();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }
}
