using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacClipboardMonitor.Services;

public sealed class CursorAgentBridge : IAgentBridge
{
    private readonly AppConfigService _config;

    public CursorAgentBridge(AppConfigService config)
    {
        _config = config;
    }

    public AgentProvider Provider => AgentProvider.Cursor;

    public async Task<AgentBridgeResult> RunAsync(AgentBridgeRequest request, CancellationToken cancellationToken)
    {
        var apiKey = ResolveApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            return AgentBridgeResult.Fail("Falta CURSOR_API_KEY (entorno o Ajustes).");

        var sidecar = ResolveSidecarPath();
        if (string.IsNullOrWhiteSpace(sidecar) || !File.Exists(sidecar))
            return AgentBridgeResult.Fail(
                "No se encontró el sidecar Cursor. Ejecuta npm install en tools/cursor-agent-bridge.");

        var node = ResolveNodePath();
        if (string.IsNullOrWhiteSpace(node))
            return AgentBridgeResult.Fail("No se encontró node en PATH. Instala Node.js 20+.");

        var prompt = AgentPromptBuilder.WrapUserPrompt(request.Prompt);
        if (string.IsNullOrWhiteSpace(prompt))
            return AgentBridgeResult.Fail("El prompt está vacío.");

        var cwd = string.IsNullOrWhiteSpace(request.WorkingDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : request.WorkingDirectory!;

        // argv: run.mjs <prompt> <cwd>
        var args = $"\"{Escape(sidecar)}\" {Quote(prompt)} {Quote(cwd)}";
        try
        {
            var envApiKey = apiKey;
            var psiFile = node;
            var (exit, stdout, stderr) = await RunWithEnvAsync(
                psiFile,
                args,
                Path.GetDirectoryName(sidecar),
                envApiKey,
                cancellationToken).ConfigureAwait(false);

            var parsed = TryParseJson(stdout);
            if (parsed != null)
            {
                if (parsed.Ok && !string.IsNullOrWhiteSpace(parsed.Text))
                    return AgentBridgeResult.Ok(AgentCodeExtractor.Extract(parsed.Text));
                return AgentBridgeResult.Fail(parsed.Error ?? "Cursor devolvió un error.");
            }

            if (exit != 0)
                return AgentBridgeResult.Fail(TrimError(stderr, stdout) ?? $"Cursor salió con código {exit}.");

            var extracted = AgentCodeExtractor.Extract(stdout);
            if (string.IsNullOrWhiteSpace(extracted))
                return AgentBridgeResult.Fail(TrimError(stderr, null) ?? "Cursor no devolvió texto.");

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

    private string? ResolveApiKey()
    {
        var fromEnv = Environment.GetEnvironmentVariable("CURSOR_API_KEY");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();
        return string.IsNullOrWhiteSpace(_config.CursorApiKey) ? null : _config.CursorApiKey.Trim();
    }

    private string? ResolveNodePath()
    {
        if (!string.IsNullOrWhiteSpace(_config.NodeExecutable))
            return _config.NodeExecutable.Trim();
        return "node";
    }

    private string? ResolveSidecarPath()
    {
        if (!string.IsNullOrWhiteSpace(_config.CursorSidecarPath) && File.Exists(_config.CursorSidecarPath))
            return _config.CursorSidecarPath;

        // Relativo al binario / repo: buscar tools/cursor-agent-bridge/run.mjs
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "tools", "cursor-agent-bridge", "run.mjs")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "tools", "cursor-agent-bridge", "run.mjs")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "RiderProjects", "MacClipboardMonitorByAP", "tools", "cursor-agent-bridge", "run.mjs")
        };

        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        // Buscar desde el cwd del proceso hacia arriba
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var p = Path.Combine(dir.FullName, "tools", "cursor-agent-bridge", "run.mjs");
            if (File.Exists(p)) return p;
            dir = dir.Parent;
        }

        return null;
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunWithEnvAsync(
        string fileName,
        string arguments,
        string? workingDirectory,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            psi.WorkingDirectory = workingDirectory;
        psi.Environment["CURSOR_API_KEY"] = apiKey;

        using var process = new System.Diagnostics.Process { StartInfo = psi };
        var stdout = new System.Text.StringBuilder();
        var stderr = new System.Text.StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };

        if (!process.Start())
            throw new InvalidOperationException($"No se pudo iniciar: {fileName}");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            throw;
        }

        return (process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    private static SidecarPayload? TryParseJson(string stdout)
    {
        var line = stdout.Trim();
        if (string.IsNullOrEmpty(line)) return null;

        // Última línea JSON si hay ruido
        var lines = line.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var candidate = lines[i];
            if (!candidate.StartsWith('{')) continue;
            try
            {
                return JsonSerializer.Deserialize<SidecarPayload>(candidate, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch
            {
                // next
            }
        }

        return null;
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Escape(string path) => path.Replace("\"", "\\\"");

    private static string? TrimError(string? stderr, string? stdout)
    {
        var s = (stderr ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(s)) return s.Length > 500 ? s[..500] + "…" : s;
        s = (stdout ?? string.Empty).Trim();
        return string.IsNullOrEmpty(s) ? null : (s.Length > 500 ? s[..500] + "…" : s);
    }

    private sealed class SidecarPayload
    {
        public bool Ok { get; set; }
        public string? Text { get; set; }
        public string? Error { get; set; }
    }
}
