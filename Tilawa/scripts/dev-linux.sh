#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
tilawa_dir=$(cd "$script_dir/.." && pwd)
nuget_out="$tilawa_dir/shared/build/nuget"
nuget_cache="${NUGET_PACKAGES:-$HOME/.nuget/packages}/tilawa.core"

build_core=false
run_tests=true
smoke=false
flatpak_mode=false
flatpak_smoke=false
build_only=false

usage() {
    cat <<'EOF'
Usage: Tilawa/scripts/dev-linux.sh [options]

Options:
  --core           Rebuild shared KMP core, pack Tilawa.Core NuGet, and evict NuGet cache
  --no-test        With --core, skip :shared:linuxX64Test for faster iteration
  --smoke          Run InteropSmoke against linux-x64 libShared.so
  --flatpak        Build, install, and launch the x64 Flatpak (use --build-only to skip launch)
  --flatpak-smoke  Build, install, and run headless MPRIS Flatpak smoke test (same as CI)
  --build-only     Build without launching
  -h, --help       Show this help
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --core) build_core=true ;;
        --no-test) run_tests=false ;;
        --smoke) smoke=true ;;
        --flatpak) flatpak_mode=true ;;
        --flatpak-smoke) flatpak_smoke=true ;;
        --build-only) build_only=true ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
    shift
done

if ! compgen -G "$nuget_out/Tilawa.Core.*.nupkg" >/dev/null; then
    echo "Tilawa.Core NuGet package not found; enabling --core build."
    build_core=true
fi

cd "$tilawa_dir"

if [[ "$build_core" == true ]]; then
    gradle_tasks=(:shared:packNuget)
    if [[ "$run_tests" == true ]]; then
        gradle_tasks=(:shared:linuxX64Test "${gradle_tasks[@]}")
    fi
    ./gradlew "${gradle_tasks[@]}"

    # Tilawa.Core stays on a fixed version (0.2.0) during dev, so evict the global NuGet cache
    # to ensure dotnet picks up the freshly packed .so and C# bindings.
    rm -rf "$nuget_cache"
fi

if [[ "$flatpak_smoke" == true ]]; then
    linuxApp/flatpak/build.sh
    flatpak install --user --noninteractive --reinstall --bundle linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
    xvfb-run -a dbus-run-session -- linuxApp/flatpak/smoke.sh \
        flatpak run --env=G_DEBUG=fatal-criticals --env=GSK_RENDERER=cairo --env=GTK_A11Y=none com.hashem.Tilawa
elif [[ "$flatpak_mode" == true ]]; then
    linuxApp/flatpak/build.sh
    flatpak install --user --noninteractive --reinstall --bundle linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
    if [[ "$build_only" == false ]]; then
        flatpak run com.hashem.Tilawa
    fi
elif [[ "$smoke" == true ]]; then
    dotnet run --project interopSmoke/InteropSmoke.csproj -r linux-x64
elif [[ "$build_only" == true ]]; then
    dotnet build linuxApp/TilawaLinux.csproj
else
    dotnet run --project linuxApp/TilawaLinux.csproj
fi
