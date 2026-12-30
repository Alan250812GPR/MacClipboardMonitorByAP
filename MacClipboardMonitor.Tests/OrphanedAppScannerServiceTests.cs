using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Tests;

public class OrphanedAppScannerServiceTests : IDisposable
{
    private readonly string _home;
    private readonly OrphanedAppScannerService _scanner = new();

    public OrphanedAppScannerServiceTests()
    {
        _home = Path.Combine(Path.GetTempPath(), "mcm-orphan-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Application Support"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Preferences"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Caches"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Logs"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Containers"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "LaunchAgents"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_home, recursive: true); } catch { /* temp */ }
    }

    [Fact]
    public void EmptyInventory_ProposesNothing()
    {
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Application Support", "GoneApp"));

        var result = _scanner.ScanUserLibrary(_home, Array.Empty<InstalledAppInfo>());

        Assert.False(result.InventoryAvailable);
        Assert.Empty(result.Groups);
    }

    [Fact]
    public void InstalledBundleId_IsNotProposed()
    {
        var leftover = Path.Combine(_home, "Library", "Caches", "com.alive.app");
        Directory.CreateDirectory(leftover);
        File.WriteAllText(Path.Combine(leftover, "data.bin"), "x");

        var installed = new[]
        {
            new InstalledAppInfo { AppPath = "/Applications/Alive.app", DisplayName = "Alive", BundleId = "com.alive.app" }
        };

        var result = _scanner.ScanUserLibrary(_home, installed);

        Assert.True(result.InventoryAvailable);
        Assert.DoesNotContain(result.Groups, g => g.BundleId == "com.alive.app");
    }

    [Fact]
    public void MissingBundleId_IsProposed()
    {
        var leftover = Path.Combine(_home, "Library", "Containers", "com.gone.app");
        Directory.CreateDirectory(leftover);
        File.WriteAllText(Path.Combine(leftover, "data.bin"), "payload");

        var installed = new[]
        {
            new InstalledAppInfo { AppPath = "/Applications/Alive.app", DisplayName = "Alive", BundleId = "com.alive.app" }
        };

        var result = _scanner.ScanUserLibrary(_home, installed);

        var group = Assert.Single(result.Groups);
        Assert.Equal("com.gone.app", group.BundleId);
        Assert.Contains(leftover, group.Paths);
    }

    [Fact]
    public void AppleAndThisApp_AreOmitted()
    {
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Caches", "com.apple.Safari"));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Application Support", AppPaths.AppFolderName));
        Directory.CreateDirectory(Path.Combine(_home, "Library", "Application Support", "Google"));

        var installed = new[]
        {
            new InstalledAppInfo { AppPath = "/Applications/Google Chrome.app", DisplayName = "Google Chrome", BundleId = "com.google.Chrome" }
        };

        var result = _scanner.ScanUserLibrary(_home, installed);

        Assert.Empty(result.Groups);
    }

    [Fact]
    public void VendorStillInstalled_HelperDetectsChrome()
    {
        var installed = new[]
        {
            new InstalledAppInfo { DisplayName = "Google Chrome", BundleId = "com.google.Chrome" }
        };

        Assert.True(OrphanedAppScannerService.IsVendorRoot("Google"));
        Assert.True(OrphanedAppScannerService.VendorStillInstalled("Google", installed));
        Assert.False(OrphanedAppScannerService.VendorStillInstalled("Adobe", installed));
    }

    [Fact]
    public void OrphanLaunchAgent_IsDetectedWhenExecutableMissing()
    {
        var plist = Path.Combine(_home, "Library", "LaunchAgents", "com.gone.helper.plist");
        File.WriteAllText(plist, """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key>
                <string>com.gone.helper</string>
                <key>ProgramArguments</key>
                <array>
                    <string>/Applications/GoneApp.app/Contents/MacOS/GoneApp</string>
                </array>
            </dict>
            </plist>
            """);

        Assert.True(OrphanedAppScannerService.IsOrphanLaunchAgent(plist));

        var installed = new[]
        {
            new InstalledAppInfo { AppPath = "/Applications/Alive.app", DisplayName = "Alive", BundleId = "com.alive.app" }
        };

        var result = _scanner.ScanUserLibrary(_home, installed);
        Assert.Contains(result.Groups, g => g.Paths.Contains(plist));
    }

    [Fact]
    public void LooksLikeBundleId_RequiresTwoSegments()
    {
        Assert.True(OrphanedAppScannerService.LooksLikeBundleId("com.example.app"));
        Assert.False(OrphanedAppScannerService.LooksLikeBundleId("Slack"));
        Assert.False(OrphanedAppScannerService.LooksLikeBundleId("Google"));
    }
}
