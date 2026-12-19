#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
dest="$PWD/artifacts/Dexarium.app/Contents"
mkdir -p "$dest/MacOS"
dotnet publish src/Dexarium.App -c Release -r osx-arm64 --self-contained true -o "$dest/MacOS" "$@"
cat > "$dest/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>org.dexarium.desktop</string>
<key>CFBundleName</key><string>Dexarium</string>
<key>CFBundleIconFile</key><string>Dexarium.icns</string>
<key>CFBundleExecutable</key><string>Dexarium.App</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleVersion</key><string>1</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
mkdir -p "$dest/Resources"
cp -R LICENSE THIRD_PARTY_NOTICES.md notices "$dest/Resources/"
cp assets/interface/Dexarium.icns "$dest/Resources/"
codesign --force --deep -s - "$dest/.."
