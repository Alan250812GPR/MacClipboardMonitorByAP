# MacClipboardMonitor — Gestor de historial de portapapeles para macOS

[![Version](https://img.shields.io/badge/version-1.1.0-blue)](MacClipboardMonitor/MacClipboardMonitor.csproj)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com)
[![Avalonia](https://img.shields.io/badge/Avalonia-11.3.6-8A2BE2)](https://avaloniaui.net)
[![Platform](https://img.shields.io/badge/platform-macOS%2013%2B-lightgrey)](https://www.apple.com/macos)
[![Licencia](https://img.shields.io/badge/licencia-MS--PL-green)](LICENSE)

[English](README.md) | **Español**

> La experiencia `Win + V` de Windows, nativa para macOS. Captura texto, imágenes y archivos, fija lo importante, pega con una tecla — y opcionalmente conecta agentes AI vía MCP.

---

## Privacidad

- **100% local** — SQLite en tu Mac, sin telemetría ni sync en la nube.
- Datos en `~/Library/Application Support/MacClipboardMonitor/`.
- Puedes **pausar** la captura; gestores de contraseñas se ignoran por defecto.
- La encriptación oculta texto en la DB; no es un cofre frente a quien tenga tu cuenta de macOS.

---

## Capturas de pantalla

<!-- TODO: Añade tus capturas en docs/screenshots/ — los placeholders se mostrarán cuando añadas las imágenes -->
| Ventana principal | Vista previa completa (clic derecho) | Diálogo de tag |
|---|---|---|
| ![Ventana principal](docs/screenshots/main.png) | ![Vista previa](docs/screenshots/preview.png) | ![Diálogo tag](docs/screenshots/tag-dialogue.png) |

*Coloca tus capturas en `docs/screenshots/`. Tamaño recomendado: 350×550 @2x.*

---

## Características

### Captura e historial
- **Captura automática por polling Rx (750 ms)** — detecta el formato del portapapeles con prioridad `Archivo > Imagen > Texto`.
- **Orden cronológico** — `CreatedAt DESC` + `Id DESC` como desempate; el elemento más reciente siempre arriba. Los duplicados no se descartan: se promocionan arriba (LIFO).
- **Deduplicación inteligente**
  - Texto: `Content` insensible a mayúsculas (`OrdinalIgnoreCase`)
  - Imagen: hash `SHA-256` (`ImageHash`)
  - Archivo: `FilePaths` ordenadas (el mismo conjunto de archivos es una sola entrada)
- **Retención configurable** (defaults 1.1)
  | Tipo | Deduplicación | Caducidad por defecto | Límite |
  |---|---|---|---|
  | Texto | `Content` ToLower | 7 días | 300 |
  | Imagen | `ImageHash` | 72 horas | 300 |
  | Archivo | `FilePaths` | 72 horas | 300 |
  | Encriptado / **Fijado** | n/a | **nunca** | exento de poda |
- **Purga automática** — cada 60 segundos; pins y encriptadas no caducan.
- **Pausa + apps ignoradas** — bandeja / Ajustes; lista por defecto incluye 1Password, Bitwarden, etc.

### Búsqueda y organización
- **Búsqueda instantánea** — debounce de 250 ms, filtra texto y nombres de archivo; las entradas encriptadas se buscan por su tag/título, no por el contenido.
- **Detección de lenguaje** — identificación heurística de fragmentos de código (`JSON`, `SQL`, `XML`, etc.) con distintivo en la tarjeta.
- **Tag/título para entradas encriptadas** — asigna un título legible (`EncryptedTag`) para identificar secretos sin revelarlos.

### Vistas previas (solo lectura)
- **Vista previa completa con clic derecho** — overlay con el contenido íntegro (sin truncado de `60 px`). Soporta texto, código, imágenes (zoom `Ctrl + rueda` 0.5×–4×) y listas de archivos. **Las entradas encriptadas están exentas** — el clic derecho no hace nada.
- **Vista previa de imágenes** — overlay dedicado con `LayoutTransformControl` y zoom. Se mantiene como overlay separado para un control más fino.

### Acciones
- **Clic simple** — copia al portapapeles (las encriptadas se descifran al vuelo).
- **Enter** — pega y oculta · **Shift+Enter** — solo copia · **Doble clic** — pega (`CGEvent Cmd+V`, requiere Accesibilidad).
- **📌 Fijar** — no caduca ni se poda sin exigir cifrado.
- **Borrar individual** y **Borrar historial** (conserva encriptadas y fijadas).
- **Encriptación** AES-256 en Application Support. Al copiar, el secreto vuelve al portapapeles en claro.

### Integración con el sistema
- **Atajo global configurable** — por defecto `Ctrl + Cmd + V`. Persistido en Application Support.
- **Tray** — Mostrar/Ocultar, Pausar, Ajustes, Borrar, Salir.
- **Inicio al login** — toggle en Ajustes (LaunchAgent, sin KeepAlive).
- **MCP** — opt-in; ver [docs/mcp.md](docs/mcp.md).
- **Ask AI** — ✦ prompt → Cursor u OpenCode → código al historial; [docs/agents-bridge.md](docs/agents-bridge.md).
- **Instalación unsigned** — [docs/gatekeeper.md](docs/gatekeeper.md).

---

## Requisitos

- macOS 13 o superior
- Permiso de Accesibilidad (Ajustes del Sistema → Privacidad y seguridad → Accesibilidad) — necesario para el atajo global y el pegado directo
- .NET 8 SDK — solo si quieres compilar desde el código fuente

---

## Instalación

### Opción A — GitHub Release (recomendado)

1. Descarga el `.dmg` de [Releases](../../releases).
2. Ábrelo y ejecuta la app (o cópiala a Aplicaciones).
3. El build es **unsigned** — sigue [docs/gatekeeper.md](docs/gatekeeper.md) (clic derecho → Abrir).

También puedes generar el `.dmg` localmente con `./MacClipboardMonitor/build_installer.sh`.

### Opción B — Desde el código fuente

```bash
# Recomendado: genera el .app y lo abre SIN ventana de Terminal
./MacClipboardMonitor/run_app.sh
```

**No hagas doble clic** en el binario `bin/.../MacClipboardMonitor`: macOS abre Terminal y, si la cierras, se cierra la app. Abre siempre **`MacClipboardMonitor.app`**.

---

## Uso

1. Copia cualquier cosa — aparece arriba (salvo pausa / app ignorada).
2. Pulsa `Ctrl + Cmd + V` o el ícono de la barra de menú.
3. **Enter** pega y oculta · **Shift+Enter** / clic copia · doble clic pega · clic derecho preview · **📌** fija · **⏸** pausa.
4. **🔒** encripta texto con tag · **✎** edita el tag.
5. Ajustes: atajo, login, retención, apps ignoradas, MCP, **Borrar caché seguro** y, por separado, **Buscar restos de apps** (revisión y confirmación antes de borrar).

**Atajos de teclado**

| Tecla | Acción |
|---|---|
| `↑` / `↓` | Navegar historial |
| `Enter` | Pegar y ocultar |
| `Shift + Enter` | Solo copiar |
| `Esc` | Cerrar overlays / ocultar |
| `Ctrl + rueda` | Zoom en vistas previas |

---

## Configuración y datos

Todo bajo `~/Library/Application Support/MacClipboardMonitor/` (migración automática desde `~/`):

| Archivo | Propósito |
|---|---|
| `MacClipboardMonitor.db` | Historial SQLite |
| `MacClipboardMonitor.config.json` | Atajo, retención, pause, MCP, etc. |
| `.MacClipboardMonitor.key` | Clave AES local |

Para reiniciar: cierra la app y borra esa carpeta.

---

## Arquitectura

```
Program.cs (Main + guard de instancia única)
 → App.axaml.cs (OnFrameworkInitializationCompleted)
     crea: MainWindow, AppDbContext, ClipboardRepository,
           PollingClipboardMonitorService, MainWindowViewModel
     conecta: DataContext + TrayIcon + AutoStartManager + HotkeyChanged

PollingClipboardMonitorService (Rx, 750 ms)
 → IObservable<ClipboardCapture> ClipboardChanged
     detecta: Archivo > Imagen > Texto
 → MainWindowViewModel suscrito
     → dedupe en memoria → Repository.AddItemAsync → SourceList<ClipboardItem> (History)

MainWindow (SharpHook global hook)
 → Ctrl+Cmd+V alterna visibilidad de la ventana

TrayIcon (App.axaml.cs)
 → Menú: Mostrar/Ocultar, Borrar historial, Salir
```

> Reglas completas para desarrolladores y responsabilidades por archivo: ver [AGENTS.md](AGENTS.md).

---

## Stack técnico

| Área | Tecnología |
|---|---|
| UI | Avalonia 11.3.6 (XAML) + FluentTheme + fuente Inter |
| MVVM | ReactiveUI (`ReactiveObject`, `ReactiveCommand`, Rx) + DynamicData |
| Persistencia | EF Core 9 + SQLite |
| Atajo global | SharpHook 7.1.1 (`TaskPoolGlobalHook`) |
| Bandeja | Avalonia `TrayIcon` (`NSStatusItem`) |
| Target | `net8.0` (`WinExe`) |

---

## Estructura del proyecto

<details>
<summary>Clic para expandir</summary>

```
MacClipboardMonitor/
├── Program.cs
├── App.axaml / App.axaml.cs        # FluentTheme, ViewLocator, DI, TrayIcon
├── ViewLocator.cs
├── Views/MainWindow.axaml(.cs)     # Única ventana + hook global + arrastre
├── ViewModels/
│   ├── ViewModelBase.cs
│   └── MainWindowViewModel.cs      # Toda la lógica de presentación (historial, búsqueda, previews, encriptación, hotkey)
├── Models/ClipboardItem.cs         # Entidad EF + enum + props UI [NotMapped] + EncryptedTag
├── Repositories/
│   ├── IClipboardRepository.cs
│   └── ClipboardRepository.cs      # Dedupe + caducidad + límite 100 + manejo de encriptadas
├── Services/
│   ├── PollingClipboardMonitorService.cs
│   ├── MacPasteService.cs          # CGEvent Cmd+V
│   ├── CodeDetectionService.cs
│   ├── AppConfigService.cs
│   ├── EncryptionService.cs        # AES-256-CBC, clave local (descifrado legado PBKDF2)
│   └── AutoStartManager.cs
├── Data/AppDbContext.cs
├── Assets/tray.png, avalonia-logo.ico
├── run_app.sh / compiler.sh / CompilerJustMac.sh / build_installer.sh
└── MacClipboardMonitor.csproj      # Versión 1.0.6
```

</details>

---

## Permisos

**Accesibilidad** — necesario para el atajo global `Ctrl + Cmd + V` y para el pegado directo.
Al primer arranque, si no está concedido, aparece un **modal de bienvenida** con tres opciones:

- **Abrir Ajustes del Sistema** → abre directamente `Privacidad y seguridad → Accesibilidad`.
- **Ya lo concedí — Verificar** → espera 1,5 s y vuelve a comprobar.
- **Omitir** → la app sigue funcionando con clic simple; el atajo y el doble clic se quedan inactivos y queda un
  **banner recordatorio** en la ventana, reabrible cuando quieras.

Para concederlo manualmente: `Ajustes del Sistema → Privacidad y seguridad → Accesibilidad → activa MacClipboardMonitor`.
La copia con clic simple y el historial funcionan en todo momento, con o sin el permiso.

---

## Firmar y notarizar (opcional, para distribución)

El instalador `.dmg` se genera sin firmar para desarrollo. Si vas a distribuir la app, firma con un
certificado Developer ID y notárízala para evitar las advertencias de Gatekeeper:

1. Consigue un certificado `Developer ID Application` en https://developer.apple.com e instálalo en
   la llave de sistema (Acceso a la llave).
2. Ejecuta el build con la variable:

   ```bash
   DEVELOPER_ID_APPLICATION="Developer ID Application: Tu Nombre" \
     ./MacClipboardMonitor/build_installer.sh
   ```

3. Para notarizar (recomendado), añade tus credenciales:

   ```bash
   DEVELOPER_ID_APPLICATION="Developer ID Application: Tu Nombre" \
     NOTARY_EMAIL="tu@appleid.com" \
     NOTARY_TEAM_ID="XXXXXXXXXX" \
     ./MacClipboardMonitor/build_installer.sh
   ```

  El `.dmg` se llama `MacClipboardMonitor_v1.0.7.dmg` (versión incrementada automáticamente).

---

## Changelog

### 1.0.7
- Modal de bienvenida para solicitar el permiso de Accesibilidad (atajo global + pegado directo)
- Banner recordatorio con botón «Conceder permiso» que abre Ajustes del Sistema
- Instalador `.dmg` versionado (`MacClipboardMonitor_vX.Y.Z.dmg`) con icono `.icns` generado desde `tray.png`
- Firma con Developer ID y notarización opcionales mediante variables de entorno
- Limpieza automática de `.dmg` y lock de versiones anteriores al publicar

### 1.0.6
- Overlay de vista previa completa con clic derecho (solo lectura, encriptadas exentas)
- Entradas encriptadas con tag/título personalizado + editor `✎` en la tarjeta + búsqueda por tag
- Orden estable `CreatedAt DESC, Id DESC`
- Previews separadas (imagen vs completa)
- Atajo global configurable persistido en `~/MacClipboardMonitor.config.json`

Ver `MacClipboardMonitor.csproj` (`Version`/`AssemblyVersion`) para el historial de versiones.

---

## Contribuir

¡Las contribuciones son bienvenidas! Por favor:

1. Lee [AGENTS.md](AGENTS.md) — MVVM estricto, bindings compilados (`x:DataType`), convención de ventana única, binding `#RootWindow`, colores `DynamicResource` de Fluent.
2. Mantén la lógica en `MainWindowViewModel.cs`; `.axaml` es solo presentación.
3. Ejecuta `dotnet build MacClipboardMonitor.sln -c Release` antes de enviar tu PR.

Reporta incidencias indicando versión de macOS, pasos para reproducir y si Accesibilidad está activado.

---

## Licencia

Licenciado bajo [Microsoft Public License (MS-PL)](LICENCE) — ver `LICENCE` para los detalles. Conserva todos los avisos de copyright y atribución al distribuir.

---

## Donaciones — Apoya el proyecto

MacClipboardMonitor es gratuito, de código abierto y sin telemetría. Si te ahorra tiempo, considera apoyar su desarrollo.

<!-- TODO: Reemplaza # con tus URLs reales -->

- **PayPal:** [https://paypal.me/AlanGilberto](https://paypal.me/AlanGilberto)

Cada donación — por pequeña que sea — se agradece sinceramente y ayuda a mantener el proyecto.

Contacto: [alan.2500gpr@gmail.com](mailto:alan.2500gpr@gmail.com)

---

## Agradecimientos

Construido con [Avalonia UI](https://avaloniaui.net), [ReactiveUI](https://reactiveui.net), [DynamicData](https://github.com/RolandPheasant/DynamicData), [Entity Framework Core](https://learn.microsoft.com/es-es/ef/core/) y [SharpHook](https://github.com/TolikPylypchuk/SharpHook). Gracias a todos los colaboradores y testers.

---

*Hecho para macOS, inspirado en Windows. Creado con dedicación.*
