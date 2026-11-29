using System;
using System.IO;
using System.Text.Json;

namespace MacClipboardMonitor.Services;

// Configuración persistente de la app (JSON en Application Support).
public class AppConfigService
{
    private static string ConfigPath
    {
        get
        {
            AppPaths.EnsureInitialized();
            return AppPaths.ConfigPath;
        }
    }

    // Atajo global: modificadores separados por "|" y tecla individual.
    // Modificadores válidos: Control, Meta (Cmd), Shift, Alt. Tecla: A-Z o F1-F12.
    public string HotkeyModifiers { get; set; } = "Control|Meta";
    public string HotkeyKey { get; set; } = "V";

    // Versión M.M.M última vista/registrada. Solo la última puede ejecutarse.
    public string LatestVersion { get; set; } = string.Empty;

    // Modal de bienvenida por permisos: si ya se mostró al primer arranque.
    public bool HasWelcomeDialogShown { get; set; } = false;

    // Se indicó al usuario que debe conceder el permiso de Accesibilidad.
    public bool AccessibilityPermissionRequested { get; set; } = false;

    // Integración MCP: opt-in (desactivada por defecto).
    public bool McpEnabled { get; set; } = false;

    // Iniciar al iniciar sesión (LaunchAgent).
    public bool LaunchAtLogin { get; set; } = true;

    // Pausar captura del portapapeles.
    public bool IsPaused { get; set; } = false;

    // Límite global de historial (excluye pinned/encrypted al podar).
    public int MaxItems { get; set; } = 300;

    // Retención en horas (0 = nunca caduca).
    public int TextRetentionHours { get; set; } = 168;   // 7 días
    public int ImageRetentionHours { get; set; } = 72;  // 3 días
    public int FileRetentionHours { get; set; } = 72;   // 3 días

    // Apps a ignorar al capturar (nombres separados por |).
    public string IgnoreApps { get; set; } =
        "1Password|1Password 7|1Password 8|Bitwarden|KeePassXC|Keychain Access|Authy Desktop";

    // Ask AI bridge (opt-in: oculto hasta activarlo en Ajustes).
    public bool AskAiEnabled { get; set; } = false;

    // Ask AI bridge
    public string AgentProvider { get; set; } = "Cursor"; // Cursor | OpenCode
    public string AgentWorkingDirectory { get; set; } = string.Empty;
    // Prefer env CURSOR_API_KEY; this is an optional local override (machine-trusted).
    public string CursorApiKey { get; set; } = string.Empty;
    public string OpenCodeExecutable { get; set; } = "opencode";
    public string NodeExecutable { get; set; } = "node";
    public string CursorSidecarPath { get; set; } = string.Empty;

    public AgentProvider ResolveAgentProvider() =>
        string.Equals(AgentProvider, "OpenCode", StringComparison.OrdinalIgnoreCase)
            ? Services.AgentProvider.OpenCode
            : Services.AgentProvider.Cursor;

    public static AppConfigService Load()
    {
        try
        {
            AppPaths.EnsureInitialized();
            if (File.Exists(ConfigPath))
            {
                var loaded = JsonSerializer.Deserialize<AppConfigService>(File.ReadAllText(ConfigPath));
                if (loaded != null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // Config corrupta o ilegible: usar valores por defecto.
        }

        var defaults = new AppConfigService();
        defaults.Normalize();
        return defaults;
    }

    public void Save()
    {
        try
        {
            Normalize();
            AppPaths.EnsureInitialized();
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Sin permisos de escritura: la configuración no se persiste en esta sesión.
        }
    }

    public void Normalize()
    {
        if (MaxItems < 50) MaxItems = 50;
        if (MaxItems > 2000) MaxItems = 2000;
        if (TextRetentionHours < 0) TextRetentionHours = 0;
        if (ImageRetentionHours < 0) ImageRetentionHours = 0;
        if (FileRetentionHours < 0) FileRetentionHours = 0;
        if (string.IsNullOrWhiteSpace(IgnoreApps))
            IgnoreApps = "1Password|1Password 7|1Password 8|Bitwarden|KeePassXC|Keychain Access|Authy Desktop";
        if (string.IsNullOrWhiteSpace(AgentProvider))
            AgentProvider = "Cursor";
        if (string.IsNullOrWhiteSpace(OpenCodeExecutable))
            OpenCodeExecutable = "opencode";
        if (string.IsNullOrWhiteSpace(NodeExecutable))
            NodeExecutable = "node";
    }

    public bool IsAppIgnored(string? appName)
    {
        if (string.IsNullOrWhiteSpace(appName)) return false;
        var parts = IgnoreApps.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (string.Equals(part, appName, StringComparison.OrdinalIgnoreCase))
                return true;
            if (appName.Contains(part, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
