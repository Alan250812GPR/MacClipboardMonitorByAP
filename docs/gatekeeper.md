# Opening unsigned builds (Gatekeeper)

## Important: open the `.app`, never the raw binary

If you double-click `MacClipboardMonitor` inside `bin/.../osx-arm64/` (the Unix executable), macOS opens **Terminal**. Closing that window kills the app.

Always launch:

```bash
open MacClipboardMonitor/InstallerBuild/MacClipboardMonitor.app
# or
./MacClipboardMonitor/run_app.sh
```

Or double-click **`MacClipboardMonitor.app`** (the package with the icon), not the file named only `MacClipboardMonitor`.

---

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
