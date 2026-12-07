#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/.." && pwd)
tilawa_dir="$repo_dir/Tilawa"
xcf="$tilawa_dir/shared/build/XCFrameworks/release/Shared.xcframework"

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
  --core        Rebuild the shared Release XCFramework for macOS (runs macosArm64Test first)
  --no-test     With --core, skip :shared:macosArm64Test for faster iteration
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

if [[ ! -d "$xcf" ]]; then
    echo "Shared.xcframework not found; enabling --core build."
    build_core=true
fi

if [[ "$regen_tokens" == true ]]; then
    python3 "$tilawa_dir/scripts/generate_tokens.py"
fi

if [[ "$build_core" == true ]]; then
    gradle_tasks=(:shared:assembleSharedReleaseXCFramework)
    if [[ "$run_tests" == true ]]; then
        gradle_tasks=(:shared:macosArm64Test "${gradle_tasks[@]}")
    fi
    (cd "$tilawa_dir" && ./gradlew -Ptilawa.macosOnlyXCFramework "${gradle_tasks[@]}")
fi

cd "$tilawa_dir/macosApp"
if [[ "$build_only" == true ]]; then
    swift build
elif [[ "$smoke" == true ]]; then
    swift run InteropSmoke
elif [[ "$attach" == true ]]; then
    swift build --product TilawaMac
    bin_dir=$(swift build --show-bin-path)
    if [[ ! -d "$bin_dir/Sparkle.framework" ]]; then
        sparkle_fw=$(find .build/artifacts -maxdepth 6 -path '*/Sparkle.xcframework/macos-*/Sparkle.framework' | head -n 1)
        if [[ -n "$sparkle_fw" ]]; then
            ditto "$sparkle_fw" "$bin_dir/Sparkle.framework"
        fi
    fi
    exec "$bin_dir/TilawaMac"
else
    swift build --product TilawaMac
    bin_dir=$(swift build --show-bin-path)
    if [[ ! -d "$bin_dir/Sparkle.framework" ]]; then
        sparkle_fw=$(find .build/artifacts -maxdepth 6 -path '*/Sparkle.xcframework/macos-*/Sparkle.framework' | head -n 1)
        if [[ -n "$sparkle_fw" ]]; then
            ditto "$sparkle_fw" "$bin_dir/Sparkle.framework"
        fi
    fi
    bin_path="$bin_dir/TilawaMac"
    nohup "$bin_path" </dev/null >/dev/null 2>&1 &
    pid=$!
    disown "$pid" 2>/dev/null || true
    echo "Launched TilawaMac (PID $pid)."
fi
