#!/usr/bin/env bash
# Builds, opens and captures the macOS, Windows and Linux apps on their signed-in desktops:
# the full screen and the app window. The PNGs land in build/screenshots/ on macOS.
# Remote hosts and checkouts come from mutagen.yml, which also syncs the helper scripts.
#
#   ./setup/screenshots.sh                    # macOS, Windows and Linux
#   ./setup/screenshots.sh mac                # macOS only
#   ./setup/screenshots.sh linux --wait 15    # one machine, longer for the catalog to load
set -euo pipefail

repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
out_dir="$repo_dir/build/screenshots"
wait=10
targets=()

while [[ $# -gt 0 ]]; do
    case "$1" in
        mac|windows|linux) targets+=("$1") ;;
        --wait)
            [[ $# -ge 2 ]] || { echo "--wait requires a number of seconds." >&2; exit 2; }
            wait="$2"
            shift
            ;;
        -h|--help) sed -n '2,8p' "$0"; exit 0 ;;
        *) echo "Unknown option: $1" >&2; exit 2 ;;
    esac
    shift
done
[[ ${#targets[@]} -gt 0 ]] || targets=(mac windows linux)

has_remote=false
for target in "${targets[@]}"; do
    if [[ "$target" != mac ]]; then
        has_remote=true
        break
    fi
done

if [[ "$has_remote" == true ]]; then
    # shellcheck source=/dev/null
    source "$repo_dir/setup/remote.sh" # beta()
    mutagen sync flush --all >/dev/null || echo "Mutagen did not flush; the remote builds may be stale." >&2
fi

mkdir -p "$out_dir"

for target in "${targets[@]}"; do
    if [[ "$target" == mac ]]; then
        echo "== mac (local)"
        "$repo_dir/setup/screenshot-mac.sh" "$out_dir" "$wait"
        continue
    fi
    session=$([[ "$target" == windows ]] && echo windows || echo ubuntu)
    remote=$(beta "$session")
    [[ -n "$remote" ]] || { echo "mutagen.yml has no $session session." >&2; exit 1; }
    host="${remote%%:*}"
    path="${remote#*:}"
    echo "== $target on $host"
    if [[ "$target" == windows ]]; then
        ssh "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File $path/setup/screenshot-windows.ps1 -Wait $wait"
    else
        ssh "$host" "python3 $path/setup/screenshot-linux.py $path/build/screenshots $wait"
    fi
    scp -q "$host:$path/build/screenshots/$target-*.png" "$out_dir/"
done

# Files copied from Windows carry modes derived from their ACLs.
chmod 644 "$out_dir"/*.png
echo "Screenshots in $out_dir:"
ls -1 "$out_dir"
