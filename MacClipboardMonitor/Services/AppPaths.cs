using System;
using System.IO;

namespace MacClipboardMonitor.Services;

// Rutas de datos bajo Application Support + migración desde ~/ (versiones antiguas).
public static class AppPaths
{
    public const string AppFolderName = "MacClipboardMonitor";
    public const string DbFileName = "MacClipboardMonitor.db";
    public const string ConfigFileName = "MacClipboardMonitor.config.json";
    public const string KeyFileName = ".MacClipboardMonitor.key";

    private static bool _migrated;

    public static string DataDirectory
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", AppFolderName);
        }
    }

    public static string DbPath => Path.Combine(DataDirectory, DbFileName);
    public static string ConfigPath => Path.Combine(DataDirectory, ConfigFileName);
    public static string KeyPath => Path.Combine(DataDirectory, KeyFileName);

    public static void EnsureInitialized()
    {
        Directory.CreateDirectory(DataDirectory);
        MigrateLegacyHomeFiles();
    }

    private static void MigrateLegacyHomeFiles()
    {
        if (_migrated) return;
        _migrated = true;

        try
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            TryMove(Path.Combine(home, DbFileName), DbPath);
            TryMove(Path.Combine(home, ConfigFileName), ConfigPath);
            TryMove(Path.Combine(home, KeyFileName), KeyPath);
        }
        catch
        {
            // Migración best-effort: si falla, se crean archivos nuevos en Application Support.
        }
    }

    private static void TryMove(string legacyPath, string newPath)
    {
        if (!File.Exists(legacyPath)) return;
        if (File.Exists(newPath)) return;

        var directory = Path.GetDirectoryName(newPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        File.Move(legacyPath, newPath);
    }
}
