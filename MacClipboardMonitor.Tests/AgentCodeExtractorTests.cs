using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Tests;

public class AgentCodeExtractorTests
{
    [Fact]
    public void Extract_NoFence_ReturnsTrimmedText()
    {
        var result = AgentCodeExtractor.Extract("  hello world  ");
        Assert.Equal("hello world", result);
    }

    [Fact]
    public void Extract_SingleFence_ReturnsInner()
    {
        var raw = "Here you go:\n```swift\nprint(\"hi\")\n```\n";
        Assert.Equal("print(\"hi\")", AgentCodeExtractor.Extract(raw));
    }

    [Fact]
    public void Extract_MultipleFences_ReturnsLongest()
    {
        var raw = "```\na\n```\n```python\ndef foo():\n    return 1\n```\n";
        var extracted = AgentCodeExtractor.Extract(raw);
        Assert.Contains("def foo()", extracted);
        Assert.DoesNotContain("```", extracted);
    }

    [Fact]
    public void Extract_Empty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, AgentCodeExtractor.Extract(null));
        Assert.Equal(string.Empty, AgentCodeExtractor.Extract("   "));
    }
}
