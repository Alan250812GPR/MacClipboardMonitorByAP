# Ask AI bridge (Cursor + OpenCode)

MacClipboardMonitor can run a **one-shot** agent and copy the result to the clipboard (and history). This is not a full chat UI.

## Flow

1. Open the app → **✦** (or tray → **Ask AI…**).
2. Choose **Cursor** or **OpenCode**.
3. Optional: set project folder (`cwd`).
4. Enter a prompt → **Enviar**.
5. When finished, the extracted code/text is written to the system clipboard and captured into history.

## Cursor

Prerequisites:

- Node.js 20+
- `CURSOR_API_KEY` (https://cursor.com/dashboard) — env var preferred; Ajustes also accepts an override
- Sidecar dependencies:

```bash
cd tools/cursor-agent-bridge
npm install
```

The .NET bridge launches `node tools/cursor-agent-bridge/run.mjs "<prompt>" "<cwd>"`.

## OpenCode

Prerequisites:

- OpenCode CLI on PATH (or set path in Ajustes), e.g. `~/.opencode/bin/opencode`
- Whatever provider API keys OpenCode itself needs

Command used:

```bash
opencode run --format json --auto "<prompt>"
```

Working directory = Ask AI `cwd` when set.

## Privacy

- Prompts and keys stay on your machine (and whatever the chosen agent provider already uses).
- Cursor API key in Settings is stored in Application Support config — treat this Mac account as trusted.
- Prefer `export CURSOR_API_KEY=...` in your shell / launch environment when possible.

## MCP vs Ask AI

| | MCP (`MacClipboardMcp`) | Ask AI |
|--|-------------------------|--------|
| Direction | Agent → clipboard | App → agent → clipboard |
| Use when | You already work in Cursor/Claude | You want a quick generation from the menu bar |
