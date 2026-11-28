namespace MacClipboardMonitor.Services;

public enum AgentProvider
{
    Cursor = 0,
    OpenCode = 1
}

public sealed class AgentBridgeRequest
{
    public AgentProvider Provider { get; init; }
    public string Prompt { get; init; } = string.Empty;
    public string? WorkingDirectory { get; init; }
}

public sealed class AgentBridgeResult
{
    public bool Success { get; init; }
    public string OutputText { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }

    public static AgentBridgeResult Ok(string text) => new()
    {
        Success = true,
        OutputText = text
    };

    public static AgentBridgeResult Fail(string error) => new()
    {
        Success = false,
        ErrorMessage = error
    };
}
