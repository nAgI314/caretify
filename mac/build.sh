#!/bin/bash
# Caretify.app を作り、アドホック署名して zip にする。macOS 上で実行する。
set -euo pipefail
cd "$(dirname "$0")"

VERSION="${1:-0.1.0}"
VERSION="${VERSION#v}"

swift build -c release --arch arm64 --arch x86_64
BIN="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"

APP=dist/Caretify.app
rm -rf dist
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN/Caretify" "$APP/Contents/MacOS/Caretify"
cp ../src/Caretify/Assets/sample.gif "$APP/Contents/Resources/sample.gif"
sed "s/__VERSION__/$VERSION/g" Info.plist.in > "$APP/Contents/Info.plist"

# 無料で配布するためApple Developer IDは使わない。Apple Silicon で動かすには最低限アドホック署名が要る。
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"

ditto -c -k --keepParent "$APP" dist/Caretify-mac.zip
echo "built: mac/dist/Caretify-mac.zip"
