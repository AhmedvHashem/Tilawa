#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/.." && pwd)
tilawa_dir="$repo_dir/Tilawa"
nuget_out="$tilawa_dir/shared/build/nuget"
link_mode="$nuget_out/.link-mode"
nuget_cache="${NUGET_PACKAGES:-$tilawa_dir/build/nuget-packages}/tilawa.core"

build_core=false
run_tests=true
smoke=false
deb_mode=false
rpm_mode=false
flatpak_mode=false
flatpak_smoke=false
build_only=false
attach=false

usage() {
    cat <<'EOF'
Usage: setup/dev-linux.sh [options]

Options:
  --core           Rebuild shared KMP core, pack Tilawa.Core NuGet, and evict NuGet cache
  --no-test        Skip shared tests and the native Linux test suite
  --smoke          Run InteropSmoke against linux-x64 libkn_tilawa_core.so
  --deb            Build x64 .deb installer package
  --rpm            Build x64 .rpm installer package
  --flatpak        Build, install, and launch the x64 Flatpak (use --build-only to skip launch)
  --flatpak-smoke  Build, install, and run headless MPRIS Flatpak smoke test (same as CI)
  --build-only     Build without launching
  --attach         Keep TilawaLinux attached to this terminal (default launches detached)
  -h, --help       Show this help
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --core) build_core=true ;;
        --no-test) run_tests=false ;;
        --smoke) smoke=true ;;
        --deb) deb_mode=true ;;
        --rpm) rpm_mode=true ;;
        --flatpak) flatpak_mode=true ;;
        --flatpak-smoke) flatpak_smoke=true ;;
        --build-only) build_only=true ;;
        --attach) attach=true ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
    shift
done

# Installer packages always ship an optimized core.
if [[ "$deb_mode" == true || "$rpm_mode" == true || "$flatpak_mode" == true ]]; then
    export TILAWA_RELEASE=true
fi

if ! compgen -G "$nuget_out/Tilawa.Core.*.nupkg" >/dev/null; then
    echo "Tilawa.Core NuGet package not found; enabling --core build."
    build_core=true
elif [[ -n $(find "$tilawa_dir/shared/src" "$tilawa_dir/libs.versions.toml" "$tilawa_dir/toolchain" "$tilawa_dir/project.yaml" "$tilawa_dir/kotlin" ! -name '*.md' ! -name android.yaml ! -path '*/android-test-support/*' -newer "$nuget_out" -print -quit) ]]; then
    echo "Shared core sources changed since the last core build; enabling --core build."
    build_core=true
elif [[ ${TILAWA_RELEASE:-} == true && $(cat "$link_mode" 2>/dev/null) != release ]]; then
    echo "TILAWA_RELEASE requests an optimized core; enabling --core build."
    build_core=true
fi

cd "$tilawa_dir"

if [[ "$build_core" == true ]]; then
    TILAWA_RUN_TESTS="$run_tests" ./kotlin do packNuget
    touch "$nuget_out"
fi

# Match NuGet.config and refresh the fixed-version core on every build.
rm -rf "$nuget_cache"

if [[ "$deb_mode" == true ]]; then
    "$script_dir/packaging/package-linux-deb.sh"
elif [[ "$rpm_mode" == true ]]; then
    "$script_dir/packaging/package-linux-rpm.sh"
elif [[ "$flatpak_smoke" == true ]]; then
    "$script_dir/packaging/package-linux-flatpak.sh"
    flatpak install --user --noninteractive --reinstall --bundle linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
    xvfb-run -a dbus-run-session -- linuxApp/flatpak/smoke.sh \
        flatpak run --env=G_DEBUG=fatal-criticals --env=GSK_RENDERER=cairo --env=GTK_A11Y=none com.hashem.Tilawa
elif [[ "$flatpak_mode" == true ]]; then
    "$script_dir/packaging/package-linux-flatpak.sh"
    flatpak install --user --noninteractive --reinstall --bundle linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
    if [[ "$build_only" == false ]]; then
        if [[ "$attach" == true ]]; then
            flatpak run com.hashem.Tilawa
        else
            nohup flatpak run com.hashem.Tilawa </dev/null >/dev/null 2>&1 &
            pid=$!
            disown "$pid" 2>/dev/null || true
            echo "Launched Flatpak com.hashem.Tilawa (PID $pid)."
        fi
    fi
elif [[ "$smoke" == true ]]; then
    dotnet run --project interopSmoke/InteropSmoke.csproj -r linux-x64
else
    dotnet build linuxApp/TilawaLinux.csproj
    if [[ "$run_tests" == true ]]; then
        dotnet run --project linuxTests/TilawaLinuxTests.csproj
    fi
    if [[ "$build_only" == false ]]; then
        if [[ "$attach" == true ]]; then
            dotnet run --no-build --project linuxApp/TilawaLinux.csproj
        else
            target_dll=$(dotnet msbuild linuxApp/TilawaLinux.csproj -nologo -getProperty:TargetPath | tr -d '\r')
            bin_path="${target_dll%.dll}"
            nohup "$bin_path" </dev/null >/dev/null 2>&1 &
            pid=$!
            disown "$pid" 2>/dev/null || true
            echo "Launched TilawaLinux (PID $pid)."
        fi
    fi
fi
