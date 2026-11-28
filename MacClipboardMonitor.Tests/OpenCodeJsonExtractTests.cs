using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Tests;

public class OpenCodeJsonExtractTests
{
    [Fact]
    public void ExtractFromJsonStream_TakesLastText()
    {
        var stdout = """
            {"type":"start"}
            {"type":"text","text":"first"}
            {"part":{"text":"final code here"}}
            """;

        var result = OpenCodeAgentBridge.ExtractFromJsonStream(stdout);
        Assert.Equal("final code here", result);
    }

    [Fact]
    public void ExtractFromJsonStream_Empty_ReturnsNull()
    {
        Assert.Null(OpenCodeAgentBridge.ExtractFromJsonStream(""));
        Assert.Null(OpenCodeAgentBridge.ExtractFromJsonStream("not json\nat all"));
    }
}
