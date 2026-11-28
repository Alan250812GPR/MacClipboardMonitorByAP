# Security Policy

MacClipboardMonitor stores clipboard history **locally** on your Mac (SQLite + optional AES-256 for tagged secrets). There is **no telemetry** and **no cloud sync**.

## Supported versions

| Version | Supported |
|---------|-----------|
| 1.1.x   | Yes |
| &lt; 1.1   | Best-effort |

## Data locations

All under `~/Library/Application Support/MacClipboardMonitor/`:

- `MacClipboardMonitor.db` — history (images as blobs)
- `MacClipboardMonitor.config.json` — settings
- `.MacClipboardMonitor.key` — machine-local encryption key (mode `0600`)

Encryption hides text in SQLite; it is **not** a vault against someone with access to your macOS account. Copying an encrypted item puts plaintext back on the system clipboard.

## Reporting a vulnerability

Please email **alan.2500gpr@gmail.com** with:

- macOS version and app version
- Impact (e.g. unintended capture of secrets, key exposure)
- Steps to reproduce

Do **not** open a public GitHub issue for sensitive reports.
