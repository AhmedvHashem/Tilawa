#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/.." && pwd)
tilawa_dir="$repo_dir/Tilawa"
manifest="$tilawa_dir/shared/build/SwiftPackage/Release/Package.swift"
link_mode="$tilawa_dir/shared/build/SwiftPackage/Release/.link-mode"

build_core=false
run_tests=true
regen_tokens=false
smoke=false
build_only=false
attach=false

usage() {
    cat <<'EOF'
Usage: setup/dev-mac.sh [options]

Options:
  --core        Rebuild the shared Release Swift package for macOS and run shared tests
  --no-test     Skip shared tests and the --build-only Swift test suite
  --tokens      Regenerate design tokens from design/tokens.json before building
  --smoke       Run InteropSmoke instead of launching TilawaMac
  --build-only  Compile without launching
  --attach      Keep TilawaMac attached to this terminal (default launches detached)
  -h, --help    Show this help
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --core) build_core=true ;;
        --no-test) run_tests=false ;;
        --tokens) regen_tokens=true ;;
        --smoke) smoke=true ;;
        --build-only) build_only=true ;;
        --attach) attach=true ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
    shift
done

if [[ ! -f "$manifest" ]]; then
    echo "Shared Swift package not found; enabling --core build."
    build_core=true
elif [[ -n $(find "$tilawa_dir"/{shared,toolchain,libs.versions.toml,project.yaml,kotlin} -path "$tilawa_dir/shared/build" -prune -o ! -name '*.md' -newer "$manifest" -print -quit) ]]; then
    echo "Shared core sources changed since the last core build; enabling --core build."
    build_core=true
elif [[ ${TILAWA_RELEASE:-} == true && $(cat "$link_mode" 2>/dev/null) != release ]]; then
    echo "TILAWA_RELEASE requests an optimized core; enabling --core build."
    build_core=true
fi

if [[ "$regen_tokens" == true ]]; then
    python3 "$tilawa_dir/scripts/generate_tokens.py"
fi

if [[ "$build_core" == true ]]; then
    cd "$tilawa_dir"
    if [[ "$run_tests" == true ]]; then
        ./kotlin test -m shared -p macosArm64
    fi
    ./kotlin do exportSwiftPackage
    touch "$manifest"
fi

cd "$tilawa_dir/macosApp"

# Interface text: the compiler lists every localizable string it builds, as in
# Xcode. The catalog gains new keys and marks removed ones stale, then compiles
# into the dev .app bundle's Resources directory so macOS gives Tilawa a full
# app menu bar (including Settings ⌘,), bundle ID, icon, and localization.
strings_dir="$PWD/.build/strings"
app="$PWD/.build/Tilawa.app"
swift_flags=(-Xswiftc -emit-localized-strings -Xswiftc -emit-localized-strings-path -Xswiftc "$strings_dir")

bundle_app() {
    local bin_dir
    bin_dir=$(swift build --show-bin-path)

    # A deleted source leaves its strings behind, which would keep them from going stale.
    local source strings=()
    while IFS= read -r source; do
        source="$strings_dir/$(basename "$source" .swift).stringsdata"
        [[ -f "$source" ]] && strings+=("$source")
    done < <(find Sources -name '*.swift')
    xcrun xcstringstool sync Localizable.xcstrings --stringsdata "${strings[@]}"

    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    install -m 755 "$bin_dir/TilawaMac" "$app/Contents/MacOS/TilawaMac"
    install -m 644 Sources/TilawaMac/Resources/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"
    install -m 644 Sources/TilawaMac/Resources/TilawaRuqaaInk-Regular.ttf "$app/Contents/Resources/TilawaRuqaaInk-Regular.ttf"
    install -m 644 Sources/TilawaMac/Resources/TilawaRuqaaInk-OFL.txt "$app/Contents/Resources/TilawaRuqaaInk-OFL.txt"
    install -m 644 Sources/TilawaMac/Resources/surah-name-v4.ttf "$app/Contents/Resources/surah-name-v4.ttf"
    install -m 644 Sources/TilawaMac/Resources/surah-name-v4-NOTICE.txt "$app/Contents/Resources/surah-name-v4-NOTICE.txt"
    install -m 644 Sources/TilawaMac/Resources/uthmanic_hafs_v20.ttf "$app/Contents/Resources/uthmanic_hafs_v20.ttf"
    install -m 644 Sources/TilawaMac/Resources/uthmanic_hafs_v20-NOTICE.txt "$app/Contents/Resources/uthmanic_hafs_v20-NOTICE.txt"
    if [[ -d "$bin_dir/TilawaMac_TilawaMac.bundle" ]]; then
        rm -rf "$app/Contents/Resources/TilawaMac_TilawaMac.bundle"
        cp -R "$bin_dir/TilawaMac_TilawaMac.bundle" "$app/Contents/Resources/"
    fi
    xcrun xcstringstool compile Localizable.xcstrings --output-directory "$app/Contents/Resources"
    local sparkle_fw="$bin_dir/Sparkle.framework"
    if [[ ! -d "$sparkle_fw" ]]; then
        sparkle_fw=$(find .build/artifacts -maxdepth 6 -path '*/Sparkle.xcframework/macos-*/Sparkle.framework' | head -n 1)
    fi
    mkdir -p "$app/Contents/Frameworks"
    rm -rf "$app/Contents/Frameworks/Sparkle.framework"
    ditto "$sparkle_fw" "$app/Contents/Frameworks/Sparkle.framework"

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
    <key>CFBundleShortVersionString</key><string>dev</string>
    <key>CFBundleVersion</key><string>1</string>
    <key>LSMinimumSystemVersion</key><string>15.0</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.music</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF
    plutil -lint "$app/Contents/Info.plist" >/dev/null
    "$repo_dir/setup/packaging/sign-mac.sh" "$app" - >/dev/null 2>&1
}

if [[ "$build_only" == true ]]; then
    swift build "${swift_flags[@]}"
    bundle_app
    if [[ "$run_tests" == true ]]; then
        swift test "${swift_flags[@]}"
    fi
elif [[ "$smoke" == true ]]; then
    swift run "${swift_flags[@]}" InteropSmoke
elif [[ "$attach" == true ]]; then
    swift build "${swift_flags[@]}" --product TilawaMac
    bundle_app
    "$app/Contents/MacOS/TilawaMac"
else
    swift build "${swift_flags[@]}" --product TilawaMac
    bin_dir=$(swift build --show-bin-path)
    pkill -f "^$app/Contents/MacOS/TilawaMac" 2>/dev/null || true
    pkill -f "^$bin_dir/TilawaMac" 2>/dev/null || true
    bundle_app

    open_args=(-n "$app")
    if [[ -n "${SENTRY_DSN:-}" ]]; then
        open_args=(--env "SENTRY_DSN=$SENTRY_DSN" "${open_args[@]}")
    fi
    open "${open_args[@]}"
    echo "Launched $app."
fi
