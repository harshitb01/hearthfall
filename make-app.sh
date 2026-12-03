#!/bin/zsh -f
set -euo pipefail
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
source_dir=$(cd "$(dirname "$0")" && pwd)
cd "$source_dir"
/usr/bin/python3 -I scripts/check-privacy.py
destination="${1:-$source_dir/build}"
mkdir -p "$destination"
destination=$(cd "$destination" && pwd)
app="$destination/Hearthfall.app"
if [[ -e "$app" ]]; then
    print -u2 "Hearthfall.app already exists in $destination. Choose another build directory."
    exit 1
fi

stage=$(mktemp -d "$destination/.hearthfall.XXXXXXXX")
trap 'rm -rf "$stage"' EXIT
bundle="$stage/Hearthfall.app"
music_dir="$bundle/Contents/Resources/Music"
mkdir -p "$bundle/Contents/MacOS" "$music_dir"
cp assets/music/*.mp3 "$music_dir/"
if ! (cd "$music_dir" && shasum -a 256 *.mp3 | LC_ALL=C sort | cmp -s "$source_dir/assets/music.sha256" -); then
    print -u2 "The bundled recordings do not match the five reviewed MP3 files."
    exit 1
fi

# Compile both architectures independently to keep builds practical on Intel.
swiftc -O -target arm64-apple-macos13.0 Sources/*.swift -o "$stage/hearthfall-arm64" &
arm_job=$!
swiftc -O -target x86_64-apple-macos13.0 Sources/*.swift -o "$stage/hearthfall-x86_64" &
intel_job=$!
compile_result=0
wait "$arm_job" || compile_result=1
wait "$intel_job" || compile_result=1
(( compile_result == 0 )) || exit 1
lipo -create "$stage/hearthfall-arm64" "$stage/hearthfall-x86_64" -output "$bundle/Contents/MacOS/Hearthfall"
strip -x "$bundle/Contents/MacOS/Hearthfall"

cp LICENSE THIRD-PARTY-NOTICES.md "$bundle/Contents/Resources/"
if [[ -f assets/Hearthfall.icns ]]; then
    cp assets/Hearthfall.icns "$bundle/Contents/Resources/"
fi

cat > "$bundle/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Hearthfall</string>
    <key>CFBundleDisplayName</key><string>Hearthfall</string>
    <key>CFBundleExecutable</key><string>Hearthfall</string>
    <key>CFBundleIdentifier</key><string>local.hearthfall.desktop</string>
    <key>CFBundleIconFile</key><string>Hearthfall</string>
    <key>CFBundleShortVersionString</key><string>0.1.2</string>
    <key>CFBundleVersion</key><string>3</string>
    <key>CFBundleDevelopmentRegion</key><string>en</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>LSMinimumSystemVersion</key><string>13.0</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
codesign --force --sign - --options runtime --entitlements Privacy.entitlements "$bundle"
/usr/bin/python3 -I scripts/check-privacy.py "$bundle"
mv "$bundle" "$app"
print "$app"
