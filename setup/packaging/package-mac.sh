#!/usr/bin/env bash
set -euo pipefail

version=${1:?Usage: package-mac.sh <version> <output-directory>}
output=${2:?Usage: package-mac.sh <version> <output-directory>}
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Expected a numeric version such as 0.1.0." >&2
    exit 2
fi

link_mode="$(dirname "${BASH_SOURCE[0]}")/../../Tilawa/shared/build/SwiftPackage/Release/.link-mode"
if [[ $(cat "$link_mode" 2>/dev/null) != release ]]; then
    echo "The shared core is a development build. Run TILAWA_RELEASE=true ./setup/dev-mac.sh --build-only first." >&2
    exit 1
fi

mkdir -p "$output"
output=$(cd "$output" && pwd)
cd "$(dirname "${BASH_SOURCE[0]}")/../../Tilawa/macosApp"

swift build --configuration release --product TilawaMac
bin_dir=$(swift build --configuration release --show-bin-path)
[[ "$(lipo -archs "$bin_dir/TilawaMac")" == arm64 ]]

sparkle_fw="$bin_dir/Sparkle.framework"
if [[ ! -d "$sparkle_fw" ]]; then
    sparkle_fw=$(find .build/artifacts -maxdepth 6 -path '*/Sparkle.xcframework/macos-*/Sparkle.framework' | head -n 1)
fi
if [[ -z "$sparkle_fw" || ! -d "$sparkle_fw" ]]; then
    echo "Expected Sparkle.framework in $bin_dir or .build/artifacts." >&2
    exit 1
fi

app="$output/Tilawa.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$app/Contents/Frameworks"
install -m 755 "$bin_dir/TilawaMac" "$app/Contents/MacOS/TilawaMac"
install -m 644 Sources/TilawaMac/Resources/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"
install -m 644 Sources/TilawaMac/Resources/TilawaRuqaaInk-Regular.ttf "$app/Contents/Resources/TilawaRuqaaInk-Regular.ttf"
install -m 644 Sources/TilawaMac/Resources/TilawaRuqaaInk-OFL.txt "$app/Contents/Resources/TilawaRuqaaInk-OFL.txt"
install -m 644 Sources/TilawaMac/Resources/surah-name-v4.ttf "$app/Contents/Resources/surah-name-v4.ttf"
install -m 644 Sources/TilawaMac/Resources/surah-name-v4-NOTICE.txt "$app/Contents/Resources/surah-name-v4-NOTICE.txt"
install -m 644 Sources/TilawaMac/Resources/uthmanic_hafs_v20.ttf "$app/Contents/Resources/uthmanic_hafs_v20.ttf"
install -m 644 Sources/TilawaMac/Resources/uthmanic_hafs_v20-NOTICE.txt "$app/Contents/Resources/uthmanic_hafs_v20-NOTICE.txt"
ditto "$sparkle_fw" "$app/Contents/Frameworks/Sparkle.framework"
xcrun xcstringstool compile Localizable.xcstrings --output-directory "$app/Contents/Resources"

build_version="${SPARKLE_BUILD_VERSION:-${GITHUB_RUN_NUMBER:-1}}"
cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "https://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>com.hashem.Tilawa</string>
    <key>CFBundleExecutable</key><string>TilawaMac</string>
    <key>CFBundleName</key><string>Tilawa</string>
    <key>CFBundleDevelopmentRegion</key><string>en</string>
    <key>CFBundleLocalizations</key><array><string>en</string><string>ar</string></array>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleIconFile</key><string>AppIcon.icns</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>$build_version</string>
    <key>LSMinimumSystemVersion</key><string>15.0</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.music</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF

sparkle_key="${SPARKLE_PUBLIC_ED_KEY:-}"
sparkle_feed="${SPARKLE_FEED_URL:-https://ahmedvhashem.dev/Tilawa/appcast.xml}"
if [[ -n "$sparkle_key" && -n "$sparkle_feed" ]]; then
    plutil -insert SUFeedURL -string "$sparkle_feed" "$app/Contents/Info.plist"
    plutil -insert SUPublicEDKey -string "$sparkle_key" "$app/Contents/Info.plist"
    plutil -insert SUEnableAutomaticChecks -bool true "$app/Contents/Info.plist"
fi
# A DSN lets this build offer crash reports; without one Tilawa never asks.
if [[ -n "${SENTRY_DSN:-}" ]]; then
    plutil -insert SentryDSN -string "$SENTRY_DSN" "$app/Contents/Info.plist"
fi

plutil -lint "$app/Contents/Info.plist"
