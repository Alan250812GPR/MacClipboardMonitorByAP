using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Tests;

public class AppConfigServiceTests
{
    [Fact]
    public void Normalize_ClampsMaxItems()
    {
        var cfg = new AppConfigService { MaxItems = 10 };
        cfg.Normalize();
        Assert.Equal(50, cfg.MaxItems);

        cfg.MaxItems = 5000;
        cfg.Normalize();
        Assert.Equal(2000, cfg.MaxItems);
    }

    [Fact]
    public void IsAppIgnored_MatchesPasswordManagers()
    {
        var cfg = new AppConfigService();
        cfg.Normalize();
        Assert.True(cfg.IsAppIgnored("1Password"));
        Assert.True(cfg.IsAppIgnored("Bitwarden"));
        Assert.False(cfg.IsAppIgnored("Safari"));
    }

    [Fact]
    public void McpEnabled_DefaultsToFalse()
    {
        var cfg = new AppConfigService();
        Assert.False(cfg.McpEnabled);
    }

    [Fact]
    public void AskAiEnabled_DefaultsToFalse()
    {
        var cfg = new AppConfigService();
        Assert.False(cfg.AskAiEnabled);
    }

    [Fact]
    public void DefaultRetention_IsLessAggressiveThanLegacy()
    {
        var cfg = new AppConfigService();
        Assert.True(cfg.TextRetentionHours >= 48);
        Assert.True(cfg.ImageRetentionHours >= 24);
        Assert.True(cfg.FileRetentionHours >= 24);
        Assert.True(cfg.MaxItems >= 100);
    }
}
