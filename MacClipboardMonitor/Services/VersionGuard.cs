using System;
using System.IO;

namespace MacClipboardMonitor.Services;

/// <summary>
/// Guard de versión + instancia única.
/// - Sin versión válida → salida silenciosa.
/// - Versión menor que LatestVersion → salida silenciosa.
/// - Segunda instancia → salida silenciosa (lock exclusivo; no mata otros procesos).
/// </summary>
public static class VersionGuard
{
    private static FileStream? _lockStream;
    private static string LockPath => Path.Combine(Path.GetTempPath(), "MacClipboardMonitor.lock");

    /// <summary>Llamar al inicio de Program.Main, antes de Avalonia. Retorna false si debe abortar.</summary>
    public static bool Enforce()
    {
        try
        {
            var current = AppVersion.Current;
            if (!AppVersion.IsValid(current))
                Environment.Exit(0);

            var config = AppConfigService.Load();

            if (AppVersion.TryParse(config.LatestVersion, out var latest))
            {
                if (AppVersion.Compare(current, latest) < 0)
                    Environment.Exit(0);

                if (AppVersion.Compare(current, latest) > 0)
                {
                    config.LatestVersion = AppVersion.CurrentString;
                    config.Save();
                }
            }
            else
            {
                config.LatestVersion = AppVersion.CurrentString;
                config.Save();
            }

            // Instancia única vía lock; si otra ya corre, salir sin matar procesos.
            if (!TryAcquireLock())
                Environment.Exit(0);

            return true;
        }
        catch
        {
            try { Environment.Exit(0); } catch { }
            return false;
        }
    }

    private static bool TryAcquireLock()
    {
        try
        {
            _lockStream = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static void Release()
    {
        try
        {
            _lockStream?.Dispose();
            _lockStream = null;
            if (File.Exists(LockPath))
                File.Delete(LockPath);
        }
        catch { }
    }
}
