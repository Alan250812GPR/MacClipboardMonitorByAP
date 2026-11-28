using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Tests;

public class AppPathsTests
{
    [Fact]
    public void DataDirectory_IsUnderApplicationSupport()
    {
        Assert.Contains("Application Support", AppPaths.DataDirectory);
        Assert.EndsWith("MacClipboardMonitor", AppPaths.DataDirectory);
    }

    [Fact]
    public void KeyAndDb_LiveUnderDataDirectory()
    {
        Assert.StartsWith(AppPaths.DataDirectory, AppPaths.DbPath);
        Assert.StartsWith(AppPaths.DataDirectory, AppPaths.ConfigPath);
        Assert.StartsWith(AppPaths.DataDirectory, AppPaths.KeyPath);
    }
}
