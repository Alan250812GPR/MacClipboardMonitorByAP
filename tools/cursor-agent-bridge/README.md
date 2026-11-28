# Cursor agent bridge

Sidecar Node for MacClipboardMonitor **Ask AI**.

## Setup

```bash
cd tools/cursor-agent-bridge
npm install
```

Requires Node 20+ and a `CURSOR_API_KEY` (https://cursor.com/dashboard → API keys).

## Manual test

```bash
export CURSOR_API_KEY=...
node run.mjs "Write a hello world in Swift" "$HOME"
```
