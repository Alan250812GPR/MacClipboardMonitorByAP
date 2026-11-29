#!/bin/bash
# Crea un .app de macOS a partir del binario publicado.
# Uso:
#   ./package_app_bundle.sh <ruta-al-binario> <carpeta-salida.app> [versión]
# Ejemplo:
#   ./package_app_bundle.sh ./bin/Release/net8.0/osx-arm64/publish/MacClipboardMonitor \
#       ./InstallerBuild/MacClipboardMonitor.app 1.1.3
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ASSETS_DIR="$SCRIPT_DIR/Assets"

BINARY_PATH="${1:-}"
APP_BUNDLE_DIR="${2:-}"
APP_VERSION="${3:-}"

if [[ -z "$BINARY_PATH" || -z "$APP_BUNDLE_DIR" ]]; then
  echo "Uso: $0 <binario> <salida.app> [versión]" >&2
  exit 1
fi

if [[ ! -f "$BINARY_PATH" ]]; then
  echo "No existe el binario: $BINARY_PATH" >&2
  exit 1
fi

if [[ -z "$APP_VERSION" ]]; then
  APP_VERSION=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$SCRIPT_DIR/MacClipboardMonitor.csproj" | head -n1 | tr -d '[:space:]')
  APP_VERSION="${APP_VERSION:-0.0.0}"
fi

APP_NAME="MacClipboardMonitor"

rm -rf "$APP_BUNDLE_DIR"
mkdir -p "$APP_BUNDLE_DIR/Contents/MacOS"
mkdir -p "$APP_BUNDLE_DIR/Contents/Resources"

cp "$BINARY_PATH" "$APP_BUNDLE_DIR/Contents/MacOS/$APP_NAME"
chmod +x "$APP_BUNDLE_DIR/Contents/MacOS/$APP_NAME"

# Icono opcional
ICONSET="$APP_BUNDLE_DIR/Contents/Resources/icon.iconset"
mkdir -p "$ICONSET"
if [[ -f "$ASSETS_DIR/tray.png" ]] && command -v sips >/dev/null 2>&1; then
  for size in 16 32 128 256 512 1024; do
    cp "$ASSETS_DIR/tray.png" "$ICONSET/icon_${size}x${size}.png"
    sips -z "$size" "$size" "$ICONSET/icon_${size}x${size}.png" >/dev/null 2>&1 || true
  done
  if [[ -f "$ICONSET/icon_1024x1024.png" ]]; then
    iconutil -c icns "$ICONSET" -o "$APP_BUNDLE_DIR/Contents/Resources/$APP_NAME.icns" 2>/dev/null || true
  fi
fi
rm -rf "$ICONSET"

ICON_ENTRY=""
if [[ -f "$APP_BUNDLE_DIR/Contents/Resources/$APP_NAME.icns" ]]; then
  ICON_ENTRY="    <key>CFBundleIconFile</key>
    <string>$APP_NAME.icns</string>"
fi

cat > "$APP_BUNDLE_DIR/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>$APP_NAME</string>
    <key>CFBundleIdentifier</key>
    <string>com.smartraccoon.macclipboardmonitor</string>
    <key>CFBundleName</key>
    <string>$APP_NAME</string>
${ICON_ENTRY}
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>$APP_VERSION</string>
    <key>CFBundleVersion</key>
    <string>$APP_VERSION</string>
    <key>LSMinimumSystemVersion</key>
    <string>13.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSAccessibilityUsageDescription</key>
    <string>Necesario para el atajo global y el pegado directo en otras apps.</string>
</dict>
</plist>
EOF

# Firma ad-hoc: ayuda un poco; no sustituye notarización.
codesign --force --deep -s - "$APP_BUNDLE_DIR" >/dev/null 2>&1 || true

# Aviso junto al binario suelto (si el padre es publish/)
PUBLISH_PARENT="$(cd "$(dirname "$BINARY_PATH")" && pwd)"
cat > "$PUBLISH_PARENT/NO_ABRAS_EL_BINARIO.txt" <<'TXT'
No abras el archivo "MacClipboardMonitor" (binario) con doble clic.
macOS abrirá Terminal y, si cierras esa ventana, se cierra la app.

Abre en su lugar:
  MacClipboardMonitor.app
(o el .app en InstallerBuild / Applications)

Desde terminal:
  open ruta/a/MacClipboardMonitor.app
TXT

echo "✅ .app listo: $APP_BUNDLE_DIR"
