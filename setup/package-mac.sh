#!/usr/bin/env bash
set -euo pipefail

version=${1:?Usage: package-mac.sh <version> <output-directory>}
output=${2:?Usage: package-mac.sh <version> <output-directory>}
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Expected a numeric version such as 0.1.0." >&2
    exit 2
fi

mkdir -p "$output"
output=$(cd "$output" && pwd)
cd "$(dirname "${BASH_SOURCE[0]}")/../Tilawa/macosApp"

swift build --configuration release --product TilawaMac
bin_dir=$(swift build --configuration release --show-bin-path)
[[ "$(lipo -archs "$bin_dir/TilawaMac")" == arm64 ]]

app="$output/Tilawa.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
install -m 755 "$bin_dir/TilawaMac" "$app/Contents/MacOS/TilawaMac"
install -m 644 Sources/TilawaMac/Resources/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"
cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "https://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>com.hashem.Tilawa</string>
    <key>CFBundleExecutable</key><string>TilawaMac</string>
    <key>CFBundleName</key><string>Tilawa</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleIconFile</key><string>AppIcon.icns</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>${GITHUB_RUN_NUMBER:-1}</string>
    <key>LSMinimumSystemVersion</key><string>13.0</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.music</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF
plutil -lint "$app/Contents/Info.plist"
