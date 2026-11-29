#!/bin/bash
# Publica y abre MacClipboardMonitor.app SIN ventana de Terminal.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

APP_NAME="MacClipboardMonitor"
PUBLISH_DIR="./bin/Release/net8.0/osx-arm64/publish"
APP_BUNDLE_DIR="./InstallerBuild/${APP_NAME}.app"
PUBLISH_APP_DIR="${PUBLISH_DIR}/${APP_NAME}.app"

echo "🔢 Incrementando versión patch (M.M.P)..."
bash "$SCRIPT_DIR/increment_version.sh"
APP_VERSION=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$SCRIPT_DIR/MacClipboardMonitor.csproj" | head -n1 | tr -d '[:space:]')
echo "📌 Versión actual: $APP_VERSION"

echo "🔨 Publicando para macOS (arm64)..."
dotnet publish -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true

echo "📦 Empaquetando .app (sin Terminal al abrir)..."
bash "$SCRIPT_DIR/package_app_bundle.sh" "$PUBLISH_DIR/$APP_NAME" "$APP_BUNDLE_DIR" "$APP_VERSION"
# Copia también junto al publish para no confundir el binario suelto
rm -rf "$PUBLISH_APP_DIR"
cp -R "$APP_BUNDLE_DIR" "$PUBLISH_APP_DIR"

echo "🚀 Abriendo ${APP_NAME}.app (sin Terminal)..."
open "$APP_BUNDLE_DIR"
echo "Tip: no hagas doble clic en el binario suelto dentro de publish/ — usa el .app."
