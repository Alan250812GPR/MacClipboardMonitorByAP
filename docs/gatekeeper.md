# Opening unsigned builds (Gatekeeper)

MacClipboardMonitor Releases are **self-contained but not notarized** (no Apple Developer ID signing for distribution). macOS may show:

> “MacClipboardMonitor” cannot be opened because the developer cannot be verified.

## Recommended: right-click Open

1. Open Finder → Applications (or the mounted `.dmg`).
2. **Right-click** `MacClipboardMonitor.app` → **Open**.
3. Confirm **Open** in the dialog.

After the first successful open, subsequent launches work normally.

## Alternative: clear quarantine

```bash
xattr -cr /Applications/MacClipboardMonitor.app
```

## Build from source

If you prefer not to run unsigned binaries:

```bash
dotnet publish MacClipboardMonitor/MacClipboardMonitor.csproj -c Release -r osx-arm64 --self-contained true
./MacClipboardMonitor/run_app.sh
```

## Accessibility

Direct paste (`Enter` / double-click) needs:

**System Settings → Privacy & Security → Accessibility → MacClipboardMonitor**

Copy-on-click works without Accessibility.
