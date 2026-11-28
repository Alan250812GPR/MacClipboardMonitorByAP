# MCP integration (Cursor / Claude / ChatGPT)

`MacClipboardMcp` is a local **stdio** MCP server that exposes `CopyToClipboard`. It writes text with `pbcopy` so MacClipboardMonitor can capture it into history.

## Enable in the app

1. Open MacClipboardMonitor → **Settings**.
2. Turn on **Integración MCP**.
3. Config is stored at:

`~/Library/Application Support/MacClipboardMonitor/MacClipboardMonitor.config.json`

```json
{
  "McpEnabled": true
}
```

Default is **`false`** (opt-in). There is no extra authentication — only enable on machines you trust.

## Run the server

```bash
dotnet run --project MacClipboardMcp
```

Or point your MCP client at the published binary.

## Cursor example (`mcp.json`)

```json
{
  "mcpServers": {
    "mac-clipboard": {
      "command": "dotnet",
      "args": ["run", "--project", "/ABSOLUTE/PATH/TO/MacClipboardMcp"]
    }
  }
}
```

Replace the absolute path with your clone. Prefer a published binary for daily use:

```bash
dotnet publish MacClipboardMcp -c Release -o ~/tools/MacClipboardMcp
```

```json
{
  "mcpServers": {
    "mac-clipboard": {
      "command": "/Users/YOU/tools/MacClipboardMcp/MacClipboardMcp"
    }
  }
}
```

## Tool

| Tool | Purpose |
|------|---------|
| `CopyToClipboard` | Writes `content` to the macOS clipboard via `pbcopy` |

If MCP is disabled in Settings, the tool returns a short message and does not write.
