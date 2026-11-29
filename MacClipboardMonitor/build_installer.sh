#!/bin/bash
set -e

APP_NAME="MacClipboardMonitor"
PUBLISH_DIR="./bin/Release/net8.0/osx-arm64/publish"
APP_BUNDLE_DIR="./InstallerBuild/${APP_NAME}.app"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ASSETS_DIR="$SCRIPT_DIR/Assets"

echo "🔢 Incrementando versión patch (M.M.P)..."
bash "$SCRIPT_DIR/increment_version.sh"
APP_VERSION=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$SCRIPT_DIR/MacClipboardMonitor.csproj" | head -n1 | tr -d '[:space:]')
echo "📌 Versión actual: $APP_VERSION"

echo "🧹 Limpiando residuos de versiones anteriores..."
rm -f /tmp/MacClipboardMonitor.lock
rm -f "$SCRIPT_DIR/MacClipboardMonitor_v*.dmg"
rm -rf "$APP_BUNDLE_DIR"
mkdir -p "$APP_BUNDLE_DIR/Contents/MacOS"
mkdir -p "$APP_BUNDLE_DIR/Contents/Resources"

echo "🔨 Compilando el proyecto en modo Release (arm64)..."
dotnet publish -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true

echo "📦 Empaquetando .app (LSUIElement — sin Dock ni Terminal)..."
bash "$SCRIPT_DIR/package_app_bundle.sh" "$PUBLISH_DIR/$APP_NAME" "$APP_BUNDLE_DIR" "$APP_VERSION"
# También junto a publish/ para no abrir el binario suelto por error
rm -rf "$PUBLISH_DIR/$APP_NAME.app"
cp -R "$APP_BUNDLE_DIR" "$PUBLISH_DIR/$APP_NAME.app"

if [ -n "$DEVELOPER_ID_APPLICATION" ]; then
  echo "🔐 Firmar con Developer ID: $DEVELOPER_ID_APPLICATION"
  codesign --deep --force --sign "$DEVELOPER_ID_APPLICATION" "$APP_BUNDLE_DIR/Contents/MacOS/$APP_NAME"
  codesign --deep --force --sign "$DEVELOPER_ID_APPLICATION" "$APP_BUNDLE_DIR"
fi

echo "💿 Creando imagen de disco (.dmg)..."
DMG_NAME="${APP_NAME}_v${APP_VERSION}.dmg"
hdiutil create -volname "${APP_NAME} v${APP_VERSION} by AlanParra" \
  -srcfolder "./InstallerBuild" -ov -format UDZO "$DMG_NAME"

if [ -n "$DEVELOPER_ID_APPLICATION" ]; then
  echo "🔍 Validando firma (Gatekeeper)..."
  xcrun spctl --assess --type run "$APP_BUNDLE_DIR/Contents/MacOS/$APP_NAME" && echo "✅ La app pasa Gatekeeper." || echo "⚠️  La app mostró advertencias de seguridad."
fi

echo "✅ ¡Listo! El instalador se llama $DMG_NAME"
ls -lh "$DMG_NAME"
