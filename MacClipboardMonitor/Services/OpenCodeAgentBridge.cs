using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacClipboardMonitor.Services;

public sealed class OpenCodeAgentBridge : IAgentBridge
{
    private readonly AppConfigService _config;

    public OpenCodeAgentBridge(AppConfigService config)
    {
        _config = config;
    }

    public AgentProvider Provider => AgentProvider.OpenCode;

    public async Task<AgentBridgeResult> RunAsync(AgentBridgeRequest request, CancellationToken cancellationToken)
    {
        var exe = ResolveExecutable();
        if (string.IsNullOrWhiteSpace(exe))
            return AgentBridgeResult.Fail("No se encontró opencode. Instálalo o configura la ruta en Ajustes.");

        var prompt = AgentPromptBuilder.WrapUserPrompt(request.Prompt);
        if (string.IsNullOrWhiteSpace(prompt))
            return AgentBridgeResult.Fail("El prompt está vacío.");

        var cwd = string.IsNullOrWhiteSpace(request.WorkingDirectory)
            ? Directory.GetCurrentDirectory()
            : request.WorkingDirectory!;

        // opencode run --format json --auto "prompt"
        var args = $"run --format json --auto {Quote(prompt)}";

        try
        {
            var (exit, stdout, stderr) = await ProcessAgentRunner.RunAsync(
                exe,
                args,
                cwd,
                cancellationToken).ConfigureAwait(false);

            var text = ExtractFromJsonStream(stdout);
            if (string.IsNullOrWhiteSpace(text))
                text = stdout.Trim();

            if (exit != 0 && string.IsNullOrWhiteSpace(text))
                return AgentBridgeResult.Fail(TrimError(stderr, stdout) ?? $"OpenCode salió con código {exit}.");

            var extracted = AgentCodeExtractor.Extract(text);
            if (string.IsNullOrWhiteSpace(extracted))
                return AgentBridgeResult.Fail(TrimError(stderr, null) ?? "OpenCode no devolvió texto.");

            return AgentBridgeResult.Ok(extracted);
        }
        catch (OperationCanceledException)
        {
            return AgentBridgeResult.Fail("Cancelado.");
        }
        catch (Exception ex)
        {
            return AgentBridgeResult.Fail(ex.Message);
        }
    }

    private string? ResolveExecutable()
    {
        if (!string.IsNullOrWhiteSpace(_config.OpenCodeExecutable))
        {
            var configured = _config.OpenCodeExecutable.Trim();
            if (File.Exists(configured) || configured == "opencode")
                return configured;
            if (File.Exists(configured)) return configured;
            return configured; // PATH name
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new[]
        {
            "opencode",
            Path.Combine(home, ".opencode", "bin", "opencode"),
            "/usr/local/bin/opencode",
            "/opt/homebrew/bin/opencode"
        };

        foreach (var c in candidates)
        {
            if (c == "opencode") return c;
            if (File.Exists(c)) return c;
        }

        return "opencode";
    }

    // NDJSON / líneas JSON: toma el último texto de tipo message/assistant/text.
    public static string? ExtractFromJsonStream(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout)) return null;

        string? lastText = null;
        foreach (var rawLine in stdout.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || !line.StartsWith('{')) continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;

                // Formatos posibles: { type, part: { type, text } } o { type, message: { ... } } o { text }
                if (root.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                {
                    var t = textProp.GetString();
                    if (!string.IsNullOrWhiteSpace(t)) lastText = t;
                }

                if (root.TryGetProperty("part", out var part) &&
                    part.TryGetProperty("text", out var partText) &&
                    partText.ValueKind == JsonValueKind.String)
                {
                    var t = partText.GetString();
                    if (!string.IsNullOrWhiteSpace(t)) lastText = t;
                }

                if (root.TryGetProperty("message", out var message))
                {
                    if (message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                    {
                        var t = content.GetString();
                        if (!string.IsNullOrWhiteSpace(t)) lastText = t;
                    }
                }

                // Algunas versiones: type=text con properties.content
                if (root.TryGetProperty("type", out var typeProp) &&
                    typeProp.GetString() is "text" or "message" or "assistant")
                {
                    if (root.TryGetProperty("content", out var c2) && c2.ValueKind == JsonValueKind.String)
                    {
                        var t = c2.GetString();
                        if (!string.IsNullOrWhiteSpace(t)) lastText = t;
                    }
                }
            }
            catch
            {
                // línea no JSON
            }
        }

        return lastText;
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string? TrimError(string? stderr, string? stdout)
    {
        var s = (stderr ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(s)) return s.Length > 500 ? s[..500] + "…" : s;
        s = (stdout ?? string.Empty).Trim();
        return string.IsNullOrEmpty(s) ? null : (s.Length > 500 ? s[..500] + "…" : s);
    }
}
