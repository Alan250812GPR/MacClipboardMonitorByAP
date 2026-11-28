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
