using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace MacClipboardMonitor.Services;

public sealed class CleanupTarget
{
    public string Path { get; }
    public int AgeThresholdDays { get; }

    public CleanupTarget(string path, int ageThresholdDays)
    {
        Path = path;
        AgeThresholdDays = ageThresholdDays;
    }
}

public sealed class CacheCleanProgress
{
    public double Percent { get; init; }
    public string Phase { get; init; } = string.Empty;
    public string CurrentPath { get; init; } = string.Empty;
    public int FilesDeleted { get; init; }
    public long BytesFreed { get; init; }
    public int TotalEligible { get; init; }
}

public sealed class CacheCleanResult
{
    public int FilesDeleted { get; init; }
    public long BytesFreed { get; init; }
    public int ErrorsSkipped { get; init; }
}

/// <summary>
/// Limpieza conservadora de cachés regenerables del usuario.
/// No toca preferencias, cookies, sesiones, keychains ni cachés de apps en ejecución.
/// </summary>
public sealed class SafeCacheCleanerService
{
    /// <summary>Antigüedad mínima absoluta: nunca borrar archivos más recientes.</summary>
    private const int AbsoluteMinAgeDays = 3;

    private const int CacheAgeDays = 3;
    private const int LogAgeDays = 14;
    private const int DevCacheAgeDays = 7;
    private const int TrashAgeDays = 14;

    private static readonly string[] AppSearchRoots =
    [
        "/Applications",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")
    ];

    /// <summary>Solo carpetas claramente regenerables (sin Service Worker / datos offline).</summary>
    private static readonly string[] SafeCacheFolderNames =
    [
        "Cache", "Caches", "Code Cache", "GPUCache", "ShaderCache",
        "DawnCache", "GrShaderCache", "GraphiteDawnCache"
    ];

    /// <summary>Segmentos de ruta que nunca se tocan (datos de app / sistema).</summary>
    private static readonly string[] ProtectedPathSegments =
    [
        "Preferences", "Cookies", "Keychains", "Keychain", "Cookies.binarycookies",
        "Login Items", "Accounts", "SyncedPreferences", "Safari",
        "Messages", "Mail", "Calendars", "Contacts", "Photos Library",
        "Mobile Documents", "CloudStorage", "Daemon Containers",
        "Application Scripts", "Saved Application State",
        "HTTPStorages", "WebKit", "IndexedDB", "Local Storage",
        "Session Storage", "Service Worker", "databases", "Database",
        "Passwords", "Autofill", "Wallet", "CallHistoryDB",
        AppPaths.AppFolderName
    ];

    /// <summary>Cachés de Apple / sistema que no conviene vaciar aunque estén bajo Caches.</summary>
    private static readonly string[] ProtectedCacheFolderNames =
    [
        "CloudKit", "com.apple.Safari", "com.apple.Safari.SafeBrowsing",
        "com.apple.storekit", "com.apple.AppleMediaServices",
        "com.apple.iCloud", "com.apple.nsurlsessiond",
        "FamilyCircle", "com.apple.findmy", "com.apple.HomeKit",
        "com.apple.accountsd", "com.apple.security"
    ];

    private static readonly Regex BundleIdXmlRegex = new(
        @"<key>\s*CFBundleIdentifier\s*</key>\s*<string>\s*([^<]+?)\s*</string>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    public IReadOnlyList<CleanupTarget> BuildTargets(ISet<string>? skipBundleIds = null)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new List<CleanupTarget>();
        skipBundleIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string path, int ageDays)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                path = Path.GetFullPath(path);
            }
            catch
            {
                return;
            }

            if (!Directory.Exists(path)) return;
            if (IsProtectedPath(path)) return;
            if (IsOwnedBySkippedApp(path, skipBundleIds)) return;
            if (!seen.Add(path)) return;

            // Nunca por debajo del suelo de seguridad.
            var safeAge = Math.Max(ageDays, AbsoluteMinAgeDays);
            targets.Add(new CleanupTarget(path, safeAge));
        }

        // Papelera: solo ítems viejos (nunca vaciado total).
        Add(Path.Combine(home, ".Trash"), TrashAgeDays);

        // Logs antiguos (no afectan apps en ejecución de forma crítica).
        Add(Path.Combine(home, "Library", "Logs"), LogAgeDays);

        // Desarrollo / gestores (regenerables).
        Add(Path.Combine(home, "Library", "Developer", "Xcode", "DerivedData"), DevCacheAgeDays);
        Add(Path.Combine(home, "Library", "Developer", "Xcode", "iOS DeviceSupport"), DevCacheAgeDays);
        Add(Path.Combine(home, "Library", "Developer", "CoreSimulator", "Caches"), CacheAgeDays);
        Add(Path.Combine(home, "Library", "Caches", "Homebrew"), CacheAgeDays);
        Add(Path.Combine(home, ".npm", "_cacache"), CacheAgeDays);
        Add(Path.Combine(home, "Library", "Caches", "pip"), CacheAgeDays);

        // Hijos de ~/Library/Caches (no el árbol entero a ciegas): uno por app, omitiendo protegidos y en ejecución.
        ExpandCacheChildren(Add, Path.Combine(home, "Library", "Caches"), CacheAgeDays, skipBundleIds);

        // Contenedores sandboxed: solo .../Data/Library/Caches
        ExpandContainerCaches(Add, Path.Combine(home, "Library", "Containers"),
            Path.Combine("Data", "Library", "Caches"), CacheAgeDays, skipBundleIds);
        ExpandContainerCaches(Add, Path.Combine(home, "Library", "Group Containers"),
            Path.Combine("Library", "Caches"), CacheAgeDays, skipBundleIds);

        // Apps instaladas → solo carpetas de caché regenerable (no HTTPStorages / WebKit / logs de app).
        foreach (var app in DiscoverInstalledApps())
            AddInstalledAppCaches(Add, home, app, skipBundleIds);

        // Application Support: solo subcarpetas con nombre de caché seguro.
        ExpandApplicationSupportCaches(Add, Path.Combine(home, "Library", "Application Support"), CacheAgeDays);

        return targets;
    }

    public Task<CacheCleanResult> CleanAsync(
        IProgress<CacheCleanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => CleanCore(progress, cancellationToken), cancellationToken);
    }

    private CacheCleanResult CleanCore(
        IProgress<CacheCleanProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new CacheCleanProgress
        {
            Percent = 0,
            Phase = "Preparando",
            CurrentPath = "Detectando apps en ejecución…"
        });

        var running = GetRunningBundleIds();
        // Siempre proteger esta app.
        running.Add("MacClipboardMonitor");
        running.Add(AppPaths.AppFolderName);

        var targets = BuildTargets(running);
        var eligible = new List<(string Path, long Size)>();
        var seenFiles = new HashSet<string>(StringComparer.Ordinal);
        var errors = 0;
        var minWriteTime = DateTime.Now.AddDays(-AbsoluteMinAgeDays);

        var scanIndex = 0;
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            scanIndex++;

            // Reportar con baja frecuencia para no saturar el UI thread.
            if (scanIndex == 1 || scanIndex == targets.Count || scanIndex % 3 == 0)
            {
                progress?.Report(new CacheCleanProgress
                {
                    Percent = targets.Count == 0 ? 0 : scanIndex / (double)targets.Count * 40.0,
                    Phase = "Analizando",
                    CurrentPath = ShortenPath(target.Path),
                    TotalEligible = eligible.Count
                });
            }

            if (!Directory.Exists(target.Path))
                continue;

            try
            {
                errors += CollectEligibleFiles(target, eligible, seenFiles, minWriteTime, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                errors++;
            }
        }

        var total = eligible.Count;
        var deleted = 0;
        long freed = 0;

        for (var i = 0; i < eligible.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (path, size) = eligible[i];

            try
            {
                // Revalidar antigüedad justo antes de borrar (archivo pudo actualizarse).
                var info = new FileInfo(path);
                if (!info.Exists || info.LastWriteTime >= minWriteTime)
                    continue;

                info.Delete();
                deleted++;
                freed += size;
            }
            catch (UnauthorizedAccessException)
            {
                errors++;
            }
            catch (IOException)
            {
                // Archivo en uso / bloqueado: se omite (no forzar).
                errors++;
            }
            catch
            {
                errors++;
            }

            if (i == 0 || i + 1 == total || (i + 1) % 25 == 0)
            {
                var deletePercent = total == 0 ? 100.0 : 40.0 + (i + 1) / (double)total * 60.0;
                progress?.Report(new CacheCleanProgress
                {
                    Percent = deletePercent,
                    Phase = "Eliminando",
                    CurrentPath = ShortenPath(path),
                    FilesDeleted = deleted,
                    BytesFreed = freed,
                    TotalEligible = total
                });
            }
        }

        progress?.Report(new CacheCleanProgress
        {
            Percent = 100,
            Phase = "Completado",
            CurrentPath = string.Empty,
            FilesDeleted = deleted,
            BytesFreed = freed,
            TotalEligible = total
        });

        return new CacheCleanResult
        {
            FilesDeleted = deleted,
            BytesFreed = freed,
            ErrorsSkipped = errors
        };
    }

    private static int CollectEligibleFiles(
        CleanupTarget target,
        List<(string Path, long Size)> eligible,
        HashSet<string> seenFiles,
        DateTime absoluteMinWriteTime,
        CancellationToken cancellationToken)
    {
        var errors = 0;
        var threshold = DateTime.Now.AddDays(-Math.Max(target.AgeThresholdDays, AbsoluteMinAgeDays));
        if (threshold > absoluteMinWriteTime)
            threshold = absoluteMinWriteTime;

        errors += WalkFilesSafe(target.Path, file =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seenFiles.Add(file))
                return 0;

            if (IsProtectedPath(file))
                return 0;

            var info = new FileInfo(file);
            if (!info.Exists) return 0;
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 0;

            // Solo archivos fríos (última escritura anterior al umbral).
            if (info.LastWriteTime >= threshold)
                return 0;
            if (info.LastWriteTime >= absoluteMinWriteTime)
                return 0;

            eligible.Add((file, info.Length));
            return 0;
        }, cancellationToken);

        return errors;
    }

    /// <summary>
    /// Recorrido manual para poder saltar carpetas protegidas y no seguir symlinks.
    /// onFile devuelve errores locales (0/1); no usa ref.
    /// </summary>
    private static int WalkFilesSafe(
        string root,
        Func<string, int> onFile,
        CancellationToken cancellationToken)
    {
        var errors = 0;
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dir = stack.Pop();

            if (IsProtectedPath(dir))
                continue;

            try
            {
                var dirInfo = new DirectoryInfo(dir);
                if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    continue;

                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    try
                    {
                        errors += onFile(file);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        errors++;
                    }
                    catch (IOException)
                    {
                        errors++;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        errors++;
                    }
                }

                foreach (var child in Directory.EnumerateDirectories(dir))
                {
                    if (IsProtectedPath(child))
                        continue;
                    try
                    {
                        var childInfo = new DirectoryInfo(child);
                        if (childInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                            continue;
                    }
                    catch
                    {
                        continue;
                    }

                    stack.Push(child);
                }
            }
            catch (UnauthorizedAccessException)
            {
                errors++;
            }
            catch (IOException)
            {
                errors++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                errors++;
            }
        }

        return errors;
    }

    private readonly record struct InstalledApp(string AppPath, string DisplayName, string? BundleId);

    private static IEnumerable<InstalledApp> DiscoverInstalledApps()
    {
        foreach (var root in AppSearchRoots)
        {
            if (!Directory.Exists(root))
                continue;

            IEnumerable<string> apps;
            try
            {
                apps = Directory.EnumerateDirectories(root, "*.app");
            }
            catch
            {
                continue;
            }

            foreach (var appPath in apps)
            {
                string displayName;
                try
                {
                    displayName = Path.GetFileNameWithoutExtension(appPath);
                }
                catch
                {
                    continue;
                }

                // Solo lectura ligera de plist XML; sin plutil/defaults por app (evita carga de CPU).
                var bundleId = TryReadBundleIdFast(appPath);
                yield return new InstalledApp(appPath, displayName, bundleId);
            }
        }
    }

    private static void AddInstalledAppCaches(
        Action<string, int> add,
        string home,
        InstalledApp app,
        ISet<string> skipBundleIds)
    {
        if (!string.IsNullOrWhiteSpace(app.BundleId) &&
            skipBundleIds.Contains(app.BundleId!))
            return;

        var library = Path.Combine(home, "Library");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(app.DisplayName))
            names.Add(app.DisplayName);
        if (!string.IsNullOrWhiteSpace(app.BundleId))
            names.Add(app.BundleId!);

        try
        {
            names.Add(Path.GetFileNameWithoutExtension(app.AppPath));
        }
        catch
        {
            // ignore
        }

        foreach (var name in names)
        {
            if (IsProtectedCacheFolderName(name))
                continue;

            add(Path.Combine(library, "Caches", name), CacheAgeDays);
            add(Path.Combine(library, "Containers", name, "Data", "Library", "Caches"), CacheAgeDays);
            add(Path.Combine(library, "Application Support", name, "Cache"), CacheAgeDays);
            add(Path.Combine(library, "Application Support", name, "Caches"), CacheAgeDays);
            add(Path.Combine(library, "Application Support", name, "Code Cache"), CacheAgeDays);
            add(Path.Combine(library, "Application Support", name, "GPUCache"), CacheAgeDays);
        }
    }

    private static string? TryReadBundleIdFast(string appPath)
    {
        var plistPath = Path.Combine(appPath, "Contents", "Info.plist");
        if (!File.Exists(plistPath))
            return null;

        try
        {
            // Cabecera binaria → omitir (no lanzar plutil por cada app).
            using var fs = File.OpenRead(plistPath);
            Span<byte> header = stackalloc byte[8];
            var read = fs.Read(header);
            if (read >= 6 && header[0] == (byte)'b' && header[1] == (byte)'p')
                return null;

            fs.Position = 0;
            using var reader = new StreamReader(fs);
            var text = reader.ReadToEnd();
            var m = BundleIdXmlRegex.Match(text);
            if (m.Success)
                return m.Groups[1].Value.Trim();

            var doc = XDocument.Parse(text);
            XElement? pendingKey = null;
            foreach (var el in doc.Descendants())
            {
                if (el.Name.LocalName == "key" &&
                    string.Equals(el.Value?.Trim(), "CFBundleIdentifier", StringComparison.Ordinal))
                {
                    pendingKey = el;
                    continue;
                }

                if (pendingKey != null && el.Name.LocalName == "string")
                    return el.Value?.Trim();
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static HashSet<string> GetRunningBundleIds()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var output = RunCapture(
                "/usr/bin/osascript",
                "-e \"tell application \\\"System Events\\\" to get the bundle identifier of every application process\"");
            if (string.IsNullOrWhiteSpace(output))
                return set;

            foreach (var part in output.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var id = part.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(id) && id.Contains('.', StringComparison.Ordinal))
                    set.Add(id);
            }
        }
        catch
        {
            // Si falla la detección, seguimos sin skip por proceso (umbral de edad protege).
        }

        return set;
    }

    private static string? RunCapture(string fileName, string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            var stdout = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(4000))
            {
                try { process.Kill(); } catch { }
                return null;
            }

            return process.ExitCode == 0 ? stdout : null;
        }
        catch
        {
            return null;
        }
    }

    private static void ExpandCacheChildren(
        Action<string, int> add,
        string cachesRoot,
        int ageDays,
        ISet<string> skipBundleIds)
    {
        if (!Directory.Exists(cachesRoot))
            return;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(cachesRoot))
            {
                var name = Path.GetFileName(dir);
                if (IsProtectedCacheFolderName(name))
                    continue;
                if (skipBundleIds.Contains(name))
                    continue;
                add(dir, ageDays);
            }
        }
        catch
        {
            // ignore
        }
    }

    private static void ExpandContainerCaches(
        Action<string, int> add,
        string containersRoot,
        string relativeCacheSuffix,
        int ageDays,
        ISet<string> skipBundleIds)
    {
        if (!Directory.Exists(containersRoot))
            return;

        try
        {
            foreach (var containerDir in Directory.EnumerateDirectories(containersRoot))
            {
                var name = Path.GetFileName(containerDir);
                if (IsProtectedCacheFolderName(name))
                    continue;
                if (skipBundleIds.Contains(name))
                    continue;
                // Contenedores de sistema Apple: omitir.
                if (name.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase))
                    continue;

                add(Path.Combine(containerDir, relativeCacheSuffix), ageDays);
            }
        }
        catch
        {
            // Best-effort.
        }
    }

    private static void ExpandApplicationSupportCaches(Action<string, int> add, string appSupportRoot, int ageDays)
    {
        if (!Directory.Exists(appSupportRoot))
            return;

        try
        {
            foreach (var vendorDir in Directory.EnumerateDirectories(appSupportRoot))
            {
                var vendorName = Path.GetFileName(vendorDir);
                if (string.Equals(vendorName, AppPaths.AppFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (IsProtectedPath(vendorDir))
                    continue;

                TryAddCacheNamedChildren(add, vendorDir, ageDays, depth: 0, maxDepth: 2);
            }
        }
        catch
        {
            // ignore
        }
    }

    private static void TryAddCacheNamedChildren(
        Action<string, int> add,
        string directory,
        int ageDays,
        int depth,
        int maxDepth)
    {
        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory);
        }
        catch
        {
            return;
        }

        foreach (var child in children)
        {
            if (IsProtectedPath(child))
                continue;

            string name;
            try
            {
                name = Path.GetFileName(child);
            }
            catch
            {
                continue;
            }

            if (IsSafeCacheFolderName(name))
                add(child, ageDays);

            if (depth < maxDepth)
                TryAddCacheNamedChildren(add, child, ageDays, depth + 1, maxDepth);
        }
    }

    private static bool IsSafeCacheFolderName(string name)
    {
        foreach (var known in SafeCacheFolderNames)
        {
            if (string.Equals(name, known, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsProtectedCacheFolderName(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        if (name.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var protectedName in ProtectedCacheFolderNames)
        {
            if (string.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsProtectedPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return true;

        try
        {
            // Nunca tocar datos de esta app.
            var dataDir = AppPaths.DataDirectory;
            if (path.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch
        {
            // ignore
        }

        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var part in parts)
        {
            foreach (var protectedSeg in ProtectedPathSegments)
            {
                if (string.Equals(part, protectedSeg, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static bool IsOwnedBySkippedApp(string path, ISet<string> skipBundleIds)
    {
        if (skipBundleIds.Count == 0) return false;
        foreach (var id in skipBundleIds)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (path.Contains(id, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";

        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = 0;
        value /= 1024.0;
        while (value >= 1024.0 && unit < units.Length - 1)
        {
            value /= 1024.0;
            unit++;
        }

        return string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1}", value, units[unit]);
    }

    private static string ShortenPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && path.StartsWith(home, StringComparison.Ordinal))
            return "~" + path[home.Length..];
        return path.Length > 64 ? "…" + path[^60..] : path;
    }
}
