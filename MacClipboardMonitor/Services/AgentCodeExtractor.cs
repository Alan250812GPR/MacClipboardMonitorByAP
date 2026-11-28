using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace MacClipboardMonitor.Services;

// Extrae el bloque de código más útil de la respuesta del agente.
public static class AgentCodeExtractor
{
    private static readonly Regex FenceRegex = new(
        @"```(?:[a-zA-Z0-9_+#.-]*)\s*\n([\s\S]*?)```",
        RegexOptions.Compiled);

    public static string Extract(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var text = raw.Trim();
        var matches = FenceRegex.Matches(text);
        if (matches.Count == 0)
            return text;

        var longest = matches
            .Cast<Match>()
            .Select(m => m.Groups[1].Value.Trim())
            .Where(s => s.Length > 0)
            .OrderByDescending(s => s.Length)
            .FirstOrDefault();

        return string.IsNullOrEmpty(longest) ? text : longest;
    }
}
