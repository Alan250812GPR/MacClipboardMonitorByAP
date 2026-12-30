# MacClipboardMonitor — Clipboard History Manager for macOS

[![Version](https://img.shields.io/badge/version-1.1.0-blue)](MacClipboardMonitor/MacClipboardMonitor.csproj)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com)
[![Avalonia](https://img.shields.io/badge/Avalonia-11.3.6-8A2BE2)](https://avaloniaui.net)
[![Platform](https://img.shields.io/badge/platform-macOS%2013%2B-lightgrey)](https://www.apple.com/macos)
[![Licence](https://img.shields.io/badge/licence-MS--PL-green)](LICENSE)

**English** | [Español](README.es.md)

> The Windows `Win + V` experience, remade for macOS. Capture text, images and files, pin what matters, paste anywhere with one keystroke — and optionally bridge AI tools via MCP.

---

## Privacy

- **100% local** — SQLite on your Mac, no telemetry, no cloud sync.
- Data lives in `~/Library/Application Support/MacClipboardMonitor/`.
- Optional AES-256 for tagged secrets hides text in the DB; it is **not** a vault against someone with your macOS account. Copying puts plaintext back on the system clipboard.
- Capture can be **paused**; password managers are ignored by default.

---

## Screenshots

Add captures under `docs/screenshots/` (see that folder’s README). Recommended: main window, preview, settings.

| Main window | Full preview | Settings |
|---|---|---|
| ![Main window](docs/screenshots/main.png) | ![Full preview](docs/screenshots/preview.png) | ![Settings](docs/screenshots/tag-dialogue.png) |

---

## Features (1.1)

- Automatic capture (text / images / files) with smart dedupe and LIFO promote
- Configurable retention & history size; **pin** forever without encryption
- Pause capture + ignore-app list
- Global hotkey (default `Ctrl + Cmd + V`) + menu bar tray
- **Enter** = paste & hide · **Shift+Enter** = copy only · double-click paste
- Search + type filters (All / Text / Images / Files)
- Optional encryption with tags; encrypted/pinned survive “Clear history”
- Optional **MCP** server for Cursor / Claude (`docs/mcp.md`) — off by default
- **Ask AI** bridge: prompt → Cursor SDK or OpenCode → code copied to history (`docs/agents-bridge.md`)

---

## Installation

### Option A — GitHub Release (recommended)

1. Download the latest `.dmg` from [Releases](../../releases).
2. Open the disk image and run the app (or copy to Applications).
3. First launch is **unsigned** — follow [docs/gatekeeper.md](docs/gatekeeper.md) (right-click → Open).

### Option B — Homebrew (personal tap)

See the cask template in [`docs/homebrew/macclipboardmonitor.rb`](docs/homebrew/macclipboardmonitor.rb). After you publish a Release and fill in `url` / `sha256`:

```bash
brew tap YOURUSER/macclipboardmonitor
brew install --cask macclipboardmonitor
```

### Option C — From source

```bash
# Recommended: builds .app and opens it WITHOUT a Terminal window
./MacClipboardMonitor/run_app.sh

# Or DMG installer
./MacClipboardMonitor/build_installer.sh
```

Do **not** double-click the raw binary under `bin/.../MacClipboardMonitor` — macOS will open Terminal and closing it quits the app. Always open **`MacClipboardMonitor.app`**.

Requires .NET 8 SDK to build. End-user Release binaries are self-contained.

---

## Usage

1. Copy anything — it appears at the top of the history (unless paused / ignored app).
2. Press `Ctrl + Cmd + V` or click the menu bar icon.
3. **Enter** paste & hide · **Shift+Enter** / click to copy · double-click paste · right-click preview.
4. **📌** pins an item · **🔒** encrypts text with a tag · **⏸** pauses capture.
5. Settings: hotkey, launch at login, retention, ignore apps, MCP, **safe cache clean**, and a separate **Find leftover apps** review (nothing is deleted until you confirm).

**Accessibility** is required only for direct paste. Copy-on-click works without it.

---

## Configuration & data

| File | Location |
|---|---|
| Database | `~/Library/Application Support/MacClipboardMonitor/MacClipboardMonitor.db` |
| Config | `~/Library/Application Support/MacClipboardMonitor/MacClipboardMonitor.config.json` |
| Encryption key | `~/Library/Application Support/MacClipboardMonitor/.MacClipboardMonitor.key` |

Legacy files in `~/` are migrated automatically on first launch of 1.1+.

Default retention: text **7 days**, images/files **72 hours**, limit **300**. Encrypted and pinned items never expire.

---

## MCP (AI bridge)

See [docs/mcp.md](docs/mcp.md). Enable in Settings, then point Cursor/Claude at `MacClipboardMcp`.

## Ask AI (app → agent → clipboard)

See [docs/agents-bridge.md](docs/agents-bridge.md). Menu bar **✦** or tray **Ask AI…**. Requires Node + `@cursor/sdk` sidecar and/or OpenCode CLI.

---

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) and [AGENTS.md](AGENTS.md). Security reports: [SECURITY.md](SECURITY.md). Changelog: [CHANGELOG.md](CHANGELOG.md).

```bash
dotnet build MacClipboardMonitor.sln -c Release
```

---

## Licence

[Microsoft Public License (MS-PL)](LICENSE) — also kept as `LICENCE`.

---

## Donations

No telemetry, free and open source. Support via [PayPal](https://paypal.me/AlanGilberto). Contact: alan.2500gpr@gmail.com

---

*Made for macOS, inspired by Windows.*
