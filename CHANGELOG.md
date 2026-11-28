# Changelog

## 1.1.1

### Ask AI
- Thin bridge: prompt → **Cursor** (`@cursor/sdk` sidecar) or **OpenCode** (`opencode run`) → result copied to clipboard/history
- Overlay ✦ + tray item; cancelable runs; code fence extraction
- Docs: `docs/agents-bridge.md`

## 1.1.0

### Daily driver
- Configurable history limit and retention (text / images / files); sensible defaults (7d / 72h / 72h, limit 300)
- **Pin** items so they never expire or get pruned (without requiring encryption)
- **Pause capture** from the window, Settings, and tray menu
- **Ignore apps** list (password managers by default)
- **Enter** pastes and hides; **Shift+Enter** copies only
- Launch at login is now a Settings toggle (no longer always forced)
- Data moved to `~/Library/Application Support/MacClipboardMonitor/` (migrates legacy `~/` files)

### UX
- Type filters: All / Text / Images / Files
- Window positions near the menu bar
- Richer Settings (retention, MCP, autostart, ignore list, About)
- Tray: Pause + Preferences

### Privacy / MCP
- MCP integration defaults to **off** (opt-in)
- MCP server reads the new Application Support config path

### OSS
- `LICENSE` (MS-PL) for GitHub detection
- CI + unsigned Release workflow
- Docs: Gatekeeper, Homebrew tap template, MCP guide
- VersionGuard no longer kills other processes (single-instance lock only)

## 1.0.9

- Prior stable personal build (see git history)
