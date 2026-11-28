namespace MacClipboardMonitor.Services;

public static class AgentPromptBuilder
{
    public const string SystemSuffix =
        "\n\n---\nInstructions for your final answer: respond with the code (or text) ready to paste. " +
        "Prefer a single markdown fenced code block. Do not ask follow-up questions; deliver the usable result.";

    public static string WrapUserPrompt(string prompt)
    {
        var trimmed = (prompt ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
            return trimmed;
        return trimmed + SystemSuffix;
    }
}
