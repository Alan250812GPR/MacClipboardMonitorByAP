using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MacClipboardMonitor.Models;

namespace MacClipboardMonitor.Services;

public sealed class InstalledAppInfo
{
    public string AppPath { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string? BundleId { get; init; }
}

/// <summary>
/// Detecta restos de apps que ya no están instaladas.
/// Independiente de <see cref="SafeCacheCleanerService"/>: no borra nada hasta que el usuario confirme.
/// </summary>
public sealed class OrphanedAppScannerService
{
    private const int MaxAppSearchDepth = 4;

    private static readonly string[] DefaultAppSearchRoots =
    [
        "/Applications",
        "/System/Applications",
        "/System/Volumes/Data/Applications"
    ];

    private static readonly string[] VendorRoots =
    [
        "Google", "Microsoft", "Adobe", "JetBrains", "Mozilla"
    ];

    private static readonly Dictionary<string, string[]> VendorTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Google"] = ["google", "chrome", "android"],
        ["Microsoft"] = ["microsoft", "com.microsoft"],
        ["Adobe"] = ["adobe", "com.adobe"],
        ["JetBrains"] = ["jetbrains", "com.jetbrains"],
        ["Mozilla"] = ["mozilla", "firefox", "org.mozilla"]
    };

    private static readonly HashSet<string> GenericFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Apple", "Apple Computer", "CloudDocs", "CrashReporter", "iCloud", "Mobile Documents",
        "AddressBook", "CallHistoryDB", "CallHistoryTransactions", "Knowledge", "SyncServices",
        "DifferentialPrivacy", "FaceTime", "HomeKit", "PassKit", "Family", "networkserviceproxy",
        "Animoji", "App Store", "AskPermission", "CloudKit", "CoreParsec", "DiskImages",
        "FileProvider", "iLifeMediaBrowser", "Metadata", "Safari", "sharedfilelistd",
        "Suggestions", "TCC", "Homebrew", "pip", "npm", "Yarn", "Caches", "Logs",
        "Application Support", "Containers", "Group Containers", AppPaths.AppFolderName
    };

    private static readonly HashSet<string> ProtectedRootNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Keychains", "Mail", "Messages", "Photos", "Calendars", "Contacts",
        "Cookies", "Safari", "Accounts", AppPaths.AppFolderName
    };

    private static readonly Regex BundleIdXmlRegex = new(
        @"<key>\s*CFBundleIdentifier\s*</key>\s*<string>\s*([^<]+?)\s*</string>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex BundleNameXmlRegex = new(
        @"<key>\s*CFBundle(?:Display)?Name\s*</key>\s*<string>\s*([^<]+?)\s*</string>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    public Task<OrphanScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var installed = DiscoverInstalledApps();
            var running = GetRunningBundleIds();
            return ScanUserLibrary(home, installed, running, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Escaneo testeable sobre un home sintético e inventario ya resuelto.</summary>
    public OrphanScanResult ScanUserLibrary(
        string home,
        IReadOnlyList<InstalledAppInfo> installed,
        ISet<string>? runningIds = null,
        CancellationToken cancellationToken = default)
    {
        if (installed is null || installed.Count == 0)
        {
            return new OrphanScanResult
            {
                InventoryAvailable = false,
                Message = "No se pudo inventariar las apps instaladas. No se proponen restos."
            };
        }

        runningIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var index = AppInventoryIndex.From(installed, runningIds);
        var leftovers = new Dictionary<string, LeftoverAccumulator>(StringComparer.OrdinalIgnoreCase);

        var library = Path.Combine(home, "Library");
        CollectNamedDirectories(leftovers, Path.Combine(library, "Application Support"), index, cancellationToken);
        CollectNamedDirectories(leftovers, Path.Combine(library, "Caches"), index, cancellationToken);
        CollectNamedDirectories(leftovers, Path.Combine(library, "Logs"), index, cancellationToken);
        CollectBundleDirectories(leftovers, Path.Combine(library, "Containers"), index, suffix: null, cancellationToken);
        CollectGroupContainers(leftovers, Path.Combine(library, "Group Containers"), index, cancellationToken);
        CollectBundleDirectories(leftovers, Path.Combine(library, "Saved Application State"), index, ".savedState", cancellationToken);
        CollectBundleDirectories(leftovers, Path.Combine(library, "HTTPStorages"), index, suffix: null, cancellationToken);
        CollectBundleDirectories(leftovers, Path.Combine(library, "WebKit"), index, suffix: null, cancellationToken);
        CollectPreferences(leftovers, Path.Combine(library, "Preferences"), index, cancellationToken);
        CollectPreferences(leftovers, Path.Combine(library, "Preferences", "ByHost"), index, cancellationToken);
        CollectLaunchAgents(leftovers, Path.Combine(library, "LaunchAgents"), index, cancellationToken);

        var groups = leftovers.Values
            .Select(a => a.ToGroup())
            .Where(g => g.Paths.Count > 0)
            .OrderByDescending(g => g.Bytes)
            .ThenBy(g => g.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new OrphanScanResult
        {
            InventoryAvailable = true,
            Groups = groups,
            Message = groups.Count == 0 ? "No se encontraron restos de apps desinstaladas." : null
        };
    }

    public Task<OrphanDeleteResult> DeleteSelectedAsync(
        IEnumerable<OrphanedAppGroup> groups,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => DeleteSelectedCore(groups, cancellationToken), cancellationToken);
    }

    public IReadOnlyList<InstalledAppInfo> DiscoverInstalledApps()
    {
        var found = new Dictionary<string, InstalledAppInfo>(StringComparer.OrdinalIgnoreCase);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new List<string>(DefaultAppSearchRoots)
        {
            Path.Combine(home, "Applications")
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var appPath in EnumerateAppBundles(root, MaxAppSearchDepth))
                TryAddApp(found, appPath);
        }

        foreach (var appPath in DiscoverAppsViaSpotlight())
            TryAddApp(found, appPath);

        return found.Values.ToList();
    }

    public static bool LooksLikeBundleId(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (name.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts.All(p => p.Length > 0 && p.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
    }

    public static bool IsVendorRoot(string name) =>
        VendorRoots.Any(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase));

    public static bool VendorStillInstalled(string vendor, IEnumerable<InstalledAppInfo> installed)
    {
        if (!VendorTokens.TryGetValue(vendor, out var tokens)) return false;
        foreach (var app in installed)
        {
            foreach (var token in tokens)
            {
                if (!string.IsNullOrWhiteSpace(app.BundleId) &&
                    app.BundleId.Contains(token, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrWhiteSpace(app.DisplayName) &&
                    app.DisplayName.Contains(token, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    public static bool IsOrphanLaunchAgent(string plistPath, ISet<string>? existingAppPaths = null)
    {
        try
        {
            var fileName = Path.GetFileName(plistPath);
            if (fileName.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase))
                return false;
            if (fileName.Contains("macclipboardmonitor", StringComparison.OrdinalIgnoreCase))
                return false;

            var program = TryReadLaunchAgentProgram(plistPath);
            if (string.IsNullOrWhiteSpace(program))
                return false;

            if (program.StartsWith("/usr/", StringComparison.Ordinal) ||
                program.StartsWith("/bin/", StringComparison.Ordinal) ||
                program.StartsWith("/System/", StringComparison.Ordinal))
                return false;

            if (File.Exists(program) || Directory.Exists(program))
                return false;

            var appBundle = ExtractAppBundlePath(program);
            if (!string.IsNullOrEmpty(appBundle))
            {
                if (existingAppPaths != null && existingAppPaths.Contains(appBundle))
                    return false;
                return !Directory.Exists(appBundle);
            }

            return program.Contains(".app/", StringComparison.OrdinalIgnoreCase) ||
                   program.Contains("/Applications/", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private OrphanDeleteResult DeleteSelectedCore(
        IEnumerable<OrphanedAppGroup> groups,
        CancellationToken cancellationToken)
    {
        var selected = groups.Where(g => g.IsSelected).ToList();
        var installed = DiscoverInstalledApps();
        if (installed.Count == 0)
        {
            return new OrphanDeleteResult { GroupsSkipped = selected.Count };
        }

        var running = GetRunningBundleIds();
        var index = AppInventoryIndex.From(installed, running);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var libraryRoot = Path.GetFullPath(Path.Combine(home, "Library"));

        var deleted = 0;
        long freed = 0;
        var errors = 0;
        var skippedGroups = 0;

        foreach (var group in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (index.IsStillPresent(group.BundleId, group.DisplayName))
            {
                skippedGroups++;
                continue;
            }

            foreach (var path in group.Paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsSafeUserLibraryPath(path, libraryRoot))
                {
                    errors++;
                    continue;
                }

                try
                {
                    var size = MeasurePath(path);
                    if (TryMoveToTrash(path) || TryDeletePath(path))
                    {
                        deleted++;
                        freed += size;
                    }
                    else
                    {
                        errors++;
                    }
                }
                catch
                {
                    errors++;
                }
            }
        }

        return new OrphanDeleteResult
        {
            PathsDeleted = deleted,
            BytesFreed = freed,
            ErrorsSkipped = errors,
            GroupsSkipped = skippedGroups
        };
    }

    private void CollectNamedDirectories(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string root,
        AppInventoryIndex index,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return;

        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(root); }
        catch { return; }

        foreach (var dir in dirs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(dir)) continue;

            var name = Path.GetFileName(dir);
            if (!TryResolveOrphanIdentity(name, index, out var key, out var display, out var bundleId))
                continue;

            AddPath(leftovers, key, display, bundleId, dir);
        }
    }

    private void CollectBundleDirectories(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string root,
        AppInventoryIndex index,
        string? suffix,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return;

        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(root); }
        catch { return; }

        foreach (var dir in dirs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(dir)) continue;

            var name = Path.GetFileName(dir);
            if (!string.IsNullOrEmpty(suffix) && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                name = name[..^suffix.Length];

            if (!LooksLikeBundleId(name)) continue;
            if (!TryResolveOrphanIdentity(name, index, out var key, out var display, out var bundleId))
                continue;

            AddPath(leftovers, key, display, bundleId, dir);
        }
    }

    private void CollectGroupContainers(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string root,
        AppInventoryIndex index,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return;

        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(root); }
        catch { return; }

        foreach (var dir in dirs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(dir)) continue;

            var name = Path.GetFileName(dir);
            var bundleId = ExtractBundleIdFromGroupContainer(name);
            if (string.IsNullOrEmpty(bundleId)) continue;
            if (!TryResolveOrphanIdentity(bundleId, index, out var key, out var display, out var resolvedBundle))
                continue;

            AddPath(leftovers, key, display, resolvedBundle, dir);
        }
    }

    private void CollectPreferences(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string root,
        AppInventoryIndex index,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return;

        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(root, "*.plist"); }
        catch { return; }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(file);
            // ByHost: bundle.UUID
            var bundleCandidate = name;
            var lastDot = name.LastIndexOf('.');
            if (lastDot > 0)
            {
                var tail = name[(lastDot + 1)..];
                if (tail.Length >= 8 && tail.All(ch => char.IsLetterOrDigit(ch) || ch == '-'))
                {
                    var withoutHost = name[..lastDot];
                    if (LooksLikeBundleId(withoutHost))
                        bundleCandidate = withoutHost;
                }
            }

            if (!LooksLikeBundleId(bundleCandidate)) continue;
            if (!TryResolveOrphanIdentity(bundleCandidate, index, out var key, out var display, out var bundleId))
                continue;

            AddPath(leftovers, key, display, bundleId, file);
        }
    }

    private void CollectLaunchAgents(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string root,
        AppInventoryIndex index,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return;

        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(root, "*.plist"); }
        catch { return; }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsOrphanLaunchAgent(file, index.AppPaths))
                continue;

            var label = Path.GetFileNameWithoutExtension(file);
            if (index.IsStillPresent(LooksLikeBundleId(label) ? label : null, label))
                continue;

            var key = LooksLikeBundleId(label) ? label : "agent:" + label;
            AddPath(leftovers, key, label, LooksLikeBundleId(label) ? label : null, file);
        }
    }

    private static bool TryResolveOrphanIdentity(
        string name,
        AppInventoryIndex index,
        out string key,
        out string display,
        out string? bundleId)
    {
        key = string.Empty;
        display = name;
        bundleId = null;

        if (string.IsNullOrWhiteSpace(name)) return false;
        if (name.StartsWith(".", StringComparison.Ordinal)) return false;
        if (name.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase)) return false;
        if (GenericFolderNames.Contains(name) || ProtectedRootNames.Contains(name)) return false;
        if (string.Equals(name, AppPaths.AppFolderName, StringComparison.OrdinalIgnoreCase)) return false;

        if (IsVendorRoot(name))
        {
            // Solo se omite: si el vendor sigue instalado no se toca; si no, tampoco
            // proponemos la raíz compartida (puede contener restos de varios productos).
            return false;
        }

        if (LooksLikeBundleId(name))
        {
            if (index.IsStillPresent(name, null)) return false;
            key = name;
            bundleId = name;
            display = name;
            return true;
        }

        // Nombre visible: solo si no coincide con ninguna app instalada/en ejecución.
        if (index.IsStillPresent(null, name)) return false;

        // Confianza mínima: evitar carpetas de una sola palabra genérica demasiado corta.
        if (name.Length < 3) return false;

        key = "name:" + name;
        display = name;
        return true;
    }

    private static void AddPath(
        Dictionary<string, LeftoverAccumulator> leftovers,
        string key,
        string display,
        string? bundleId,
        string path)
    {
        if (!leftovers.TryGetValue(key, out var acc))
        {
            acc = new LeftoverAccumulator(key, display, bundleId);
            leftovers[key] = acc;
        }

        acc.Add(path);
    }

    private static string? ExtractBundleIdFromGroupContainer(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (name.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase)) return null;

        // TEAMID.com.company.app  o  group.com.company.app
        var groupIdx = name.IndexOf("group.", StringComparison.OrdinalIgnoreCase);
        if (groupIdx >= 0)
        {
            var candidate = name[(groupIdx + "group.".Length)..];
            return LooksLikeBundleId(candidate) ? candidate : null;
        }

        var firstDot = name.IndexOf('.');
        if (firstDot <= 0 || firstDot >= name.Length - 1) return null;
        var rest = name[(firstDot + 1)..];
        return LooksLikeBundleId(rest) ? rest : null;
    }

    private static IEnumerable<string> EnumerateAppBundles(string root, int maxDepth)
    {
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((root, 0));

        while (stack.Count > 0)
        {
            var (current, depth) = stack.Pop();
            IEnumerable<string> children;
            try { children = Directory.EnumerateDirectories(current); }
            catch { continue; }

            foreach (var child in children)
            {
                if (child.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                {
                    yield return child;
                    continue;
                }

                if (depth + 1 < maxDepth)
                    stack.Push((child, depth + 1));
            }
        }
    }

    private static IEnumerable<string> DiscoverAppsViaSpotlight()
    {
        var output = RunCapture("/usr/bin/mdfind", "kMDItemContentType == 'com.apple.application-bundle'", 8000);
        if (string.IsNullOrWhiteSpace(output))
            yield break;

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(line))
                yield return line;
        }
    }

    private static void TryAddApp(Dictionary<string, InstalledAppInfo> found, string appPath)
    {
        try
        {
            var info = ReadAppInfo(appPath);
            var key = !string.IsNullOrWhiteSpace(info.BundleId) ? info.BundleId! : appPath;
            found[key] = info;
        }
        catch
        {
            // App ilegible: se omite.
        }
    }

    private static InstalledAppInfo ReadAppInfo(string appPath)
    {
        var display = Path.GetFileNameWithoutExtension(appPath);
        var bundleId = TryReadPlistValue(appPath, "CFBundleIdentifier", BundleIdXmlRegex);
        var plistName = TryReadPlistValue(appPath, "CFBundleDisplayName", BundleNameXmlRegex)
                        ?? TryReadPlistValue(appPath, "CFBundleName", BundleNameXmlRegex);
        if (!string.IsNullOrWhiteSpace(plistName))
            display = plistName!;

        return new InstalledAppInfo
        {
            AppPath = appPath,
            DisplayName = display,
            BundleId = bundleId
        };
    }

    private static string? TryReadPlistValue(string appPath, string key, Regex xmlFallback)
    {
        var plistPath = Path.Combine(appPath, "Contents", "Info.plist");
        if (!File.Exists(plistPath)) return null;

        var viaPlutil = RunCapture("/usr/bin/plutil", $"-extract {key} raw -o - \"{plistPath}\"", 1500);
        if (!string.IsNullOrWhiteSpace(viaPlutil) &&
            !viaPlutil.Contains("Could not", StringComparison.OrdinalIgnoreCase))
            return viaPlutil.Trim();

        try
        {
            using var fs = File.OpenRead(plistPath);
            Span<byte> header = stackalloc byte[8];
            var read = fs.Read(header);
            if (read >= 6 && header[0] == (byte)'b' && header[1] == (byte)'p')
                return null;

            fs.Position = 0;
            using var reader = new StreamReader(fs);
            var text = reader.ReadToEnd();
            var match = xmlFallback.Match(text);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public static string? TryReadLaunchAgentProgram(string plistPath)
    {
        try
        {
            var viaPlutil = RunCapture("/usr/bin/plutil", $"-extract Program raw -o - \"{plistPath}\"", 1500);
            if (!string.IsNullOrWhiteSpace(viaPlutil) && FileLooksLikePath(viaPlutil))
                return viaPlutil.Trim();

            var arg0 = RunCapture("/usr/bin/plutil", $"-extract ProgramArguments.0 raw -o - \"{plistPath}\"", 1500);
            if (!string.IsNullOrWhiteSpace(arg0) && FileLooksLikePath(arg0))
                return arg0.Trim();
        }
        catch
        {
            // caer al parseo XML
        }

        try
        {
            var text = File.ReadAllText(plistPath);
            if (text.Contains("bplist", StringComparison.Ordinal))
                return null;

            var doc = XDocument.Parse(text);
            XElement? pending = null;
            foreach (var el in doc.Descendants())
            {
                if (el.Name.LocalName == "key")
                {
                    pending = el;
                    continue;
                }

                if (pending == null) continue;
                var key = pending.Value?.Trim();
                if (string.Equals(key, "Program", StringComparison.Ordinal) && el.Name.LocalName == "string")
                    return el.Value?.Trim();

                if (string.Equals(key, "ProgramArguments", StringComparison.Ordinal) && el.Name.LocalName == "array")
                {
                    var first = el.Elements().FirstOrDefault(x => x.Name.LocalName == "string");
                    return first?.Value?.Trim();
                }

                pending = null;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool FileLooksLikePath(string value) =>
        value.Contains('/') || value.Contains('\\');

    private static string? ExtractAppBundlePath(string programPath)
    {
        var idx = programPath.IndexOf(".app", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        return programPath[..(idx + 4)];
    }

    private static HashSet<string> GetRunningBundleIds()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var output = RunCapture(
                "/usr/bin/osascript",
                "-e \"tell application \\\"System Events\\\" to get the bundle identifier of every application process\"",
                4000);
            if (string.IsNullOrWhiteSpace(output)) return set;

            foreach (var part in output.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var id = part.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(id) && id.Contains('.', StringComparison.Ordinal))
                    set.Add(id);
            }
        }
        catch
        {
            // Sin procesos: el inventario de disco sigue siendo la fuente principal.
        }

        return set;
    }

    private static bool IsSafeUserLibraryPath(string path, string libraryRoot)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!full.StartsWith(libraryRoot, StringComparison.OrdinalIgnoreCase))
                return false;

            var dataDir = Path.GetFullPath(AppPaths.DataDirectory);
            if (full.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase))
                return false;

            if (full.Contains($"{Path.DirectorySeparatorChar}Keychains{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                full.EndsWith($"{Path.DirectorySeparatorChar}Keychains", StringComparison.OrdinalIgnoreCase))
                return false;

            return File.Exists(full) || Directory.Exists(full);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryMoveToTrash(string path)
    {
        try
        {
            var escaped = path.Replace("\\", "\\\\").Replace("\"", "\\\"");
            var output = RunCapture(
                "/usr/bin/osascript",
                $"-e \"tell application \\\"Finder\\\" to delete POSIX file \\\"{escaped}\\\"\"",
                8000);
            return output != null && !File.Exists(path) && !Directory.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryDeletePath(string path)
    {
        try
        {
            if (IsReparsePoint(path)) return false;

            if (File.Exists(path))
            {
                File.Delete(path);
                return !File.Exists(path);
            }

            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
                return !Directory.Exists(path);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static long MeasurePath(string path)
    {
        try
        {
            if (File.Exists(path))
                return new FileInfo(path).Length;

            if (!Directory.Exists(path) || IsReparsePoint(path))
                return 0;

            long total = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; }
                catch { /* omitir */ }
            }

            return total;
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            return attrs.HasFlag(FileAttributes.ReparsePoint);
        }
        catch
        {
            return true;
        }
    }

    private static string? RunCapture(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            if (!File.Exists(fileName) && fileName.StartsWith('/'))
                return null;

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
            if (!process.WaitForExit(timeoutMs))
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

    private sealed class AppInventoryIndex
    {
        public HashSet<string> BundleIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> AppPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static AppInventoryIndex From(IReadOnlyList<InstalledAppInfo> installed, ISet<string> runningIds)
        {
            var index = new AppInventoryIndex();
            foreach (var app in installed)
            {
                if (!string.IsNullOrWhiteSpace(app.BundleId))
                    index.BundleIds.Add(app.BundleId!);
                if (!string.IsNullOrWhiteSpace(app.DisplayName))
                    index.Names.Add(app.DisplayName);
                if (!string.IsNullOrWhiteSpace(app.AppPath))
                {
                    index.AppPaths.Add(app.AppPath);
                    try { index.Names.Add(Path.GetFileNameWithoutExtension(app.AppPath)); }
                    catch { /* ignore */ }
                }
            }

            foreach (var id in runningIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    index.BundleIds.Add(id);
            }

            return index;
        }

        public bool IsStillPresent(string? bundleId, string? displayName)
        {
            if (!string.IsNullOrWhiteSpace(bundleId) && BundleIds.Contains(bundleId))
                return true;
            if (!string.IsNullOrWhiteSpace(displayName) && Names.Contains(displayName))
                return true;
            if (!string.IsNullOrWhiteSpace(bundleId) && Names.Contains(bundleId))
                return true;
            return false;
        }
    }

    private sealed class LeftoverAccumulator
    {
        private readonly List<string> _paths = [];
        private long _bytes;

        public string Key { get; }
        public string DisplayName { get; }
        public string? BundleId { get; }

        public LeftoverAccumulator(string key, string displayName, string? bundleId)
        {
            Key = key;
            DisplayName = displayName;
            BundleId = bundleId;
        }

        public void Add(string path)
        {
            if (_paths.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
            _paths.Add(path);
            _bytes += MeasurePath(path);
        }

        public OrphanedAppGroup ToGroup() =>
            new(Key, DisplayName, BundleId, _paths.ToList(), _bytes);
    }
}
