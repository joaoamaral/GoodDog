#!/bin/bash
# Build GoodDog.app from source.
#
# Usage:
#   ./build.sh            # native build for this Mac (arm64 on Apple Silicon, x86_64 on Intel)
#   ./build.sh intel      # Intel (x86_64) build
#   ./build.sh arm        # Apple Silicon (arm64) build
#   ./build.sh universal  # Universal binary (arm64 + x86_64)
set -euo pipefail

cd "$(dirname "$0")"

APP="GoodDog.app"
NAME="GoodDog"
# macOS 13+ avoids libswiftCompatibility56 (needed for the Swift 5.6 runtime in
# macOS 12), which newer Command Line Tools ship for arm64 only, so an x86_64
# build targeting macOS 12 fails to link.
MIN_MACOS="13.0"
MODE="${1:-native}"

case "$MODE" in
  native)    ARCHS=("$(uname -m)") ;;
  arm|arm64) ARCHS=(arm64) ;;
  intel|x86_64) ARCHS=(x86_64) ;;
  universal) ARCHS=(arm64 x86_64) ;;
  *) echo "Unknown option: $MODE (use: native | arm | intel | universal)" >&2; exit 1 ;;
esac

if ! command -v swiftc >/dev/null 2>&1; then
  echo "swiftc not found. Install Xcode Command Line Tools: xcode-select --install" >&2
  exit 1
fi

SDK="$(xcrun --sdk macosx --show-sdk-path)"
BUILD_DIR="$(mktemp -d)"
trap 'rm -rf "$BUILD_DIR"' EXIT

echo "Building $NAME for: ${ARCHS[*]}"
SLICES=()
for ARCH in "${ARCHS[@]}"; do
  OUT="$BUILD_DIR/$NAME-$ARCH"
  swiftc -O -sdk "$SDK" -target "$ARCH-apple-macos$MIN_MACOS" GoodDog.swift -o "$OUT"
  SLICES+=("$OUT")
done

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

if [ "${#SLICES[@]}" -gt 1 ]; then
  lipo -create "${SLICES[@]}" -output "$APP/Contents/MacOS/$NAME"
else
  cp "${SLICES[0]}" "$APP/Contents/MacOS/$NAME"
fi

# Menu bar paw logo (loaded via Bundle.main at runtime)
cp logo.svg "$APP/Contents/Resources/logo.svg"

# App icon: use the committed AppIcon.icns; otherwise render logo.svg (best effort)
ICON_LINE="    <key>CFBundleIconFile</key>
    <string>AppIcon</string>"
ICONSET="$BUILD_DIR/AppIcon.iconset"
if [ -f AppIcon.icns ]; then
  cp AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
elif qlmanage -t -s 1024 -o "$BUILD_DIR" logo.svg >/dev/null 2>&1 && [ -f "$BUILD_DIR/logo.svg.png" ]; then
  mkdir -p "$ICONSET"
  for SIZE in 16 32 128 256 512; do
    sips -z $SIZE $SIZE "$BUILD_DIR/logo.svg.png" --out "$ICONSET/icon_${SIZE}x${SIZE}.png" >/dev/null
    sips -z $((SIZE*2)) $((SIZE*2)) "$BUILD_DIR/logo.svg.png" --out "$ICONSET/icon_${SIZE}x${SIZE}@2x.png" >/dev/null
  done
  iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns" 2>/dev/null || ICON_LINE=""
else
  ICON_LINE=""
fi

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>$NAME</string>
    <key>CFBundleIdentifier</key>
    <string>com.github.gooddog</string>
    <key>CFBundleName</key>
    <string>$NAME</string>
$ICON_LINE
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>LSMinimumSystemVersion</key>
    <string>$MIN_MACOS</string>
    <key>LSUIElement</key>
    <true/>
</dict>
</plist>
PLIST

# Ad-hoc sign so the app launches cleanly on Apple Silicon
codesign --force --deep --sign - "$APP" >/dev/null 2>&1 || echo "Warning: ad-hoc codesign failed" >&2

echo "Built $APP ($(lipo -archs "$APP/Contents/MacOS/$NAME"))"
echo "Install with: cp -r $APP /Applications/"
