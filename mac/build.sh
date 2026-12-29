#!/bin/bash
# Builds "Material Lyrics.app" for Apple Silicon and Intel Macs. Needs Xcode or its command line tools.
set -euo pipefail
cd "$(dirname "$0")"
app="build/Material Lyrics.app"
rm -rf build
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
for arch in arm64 x86_64; do
  swiftc -O -swift-version 5 -target "$arch-apple-macos12.0" -o "build/$arch" src/main.swift src/BeatListener.swift src/Voice.swift \
    -framework AppKit -framework WebKit -framework AVFoundation -Xlinker -weak_framework -Xlinker ScreenCaptureKit
done
lipo -create build/arm64 build/x86_64 -output "$app/Contents/MacOS/MaterialLyrics"
cp Info.plist "$app/Contents/"
cp -R web "$app/Contents/Resources/"
{ printf "window.WORDS=\`"; cat ../words.txt; printf "\`;\n"; } > "$app/Contents/Resources/web/words.js"
codesign --force --sign - "$app"
codesign --verify --strict "$app"
ditto -c -k --keepParent "$app" build/MaterialLyrics-mac.zip
echo "Built mac/$app"
