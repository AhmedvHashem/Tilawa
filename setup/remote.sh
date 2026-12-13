#!/usr/bin/env bash
# Builds and checks the current sources on the Windows and Ubuntu machines from macOS, both at once.
# It flushes Mutagen first, so each machine builds exactly what is on disk here, and fails if either
# build fails. Hosts and remote checkouts come from mutagen.yml. Logs land in build/logs/.
#
#   ./setup/remote.sh                          # build and test both
#   ./setup/remote.sh --core                   # also rebuild the shared core and run its tests
#   ./setup/remote.sh --smoke                  # InteropSmoke on both
#   ./setup/remote.sh linux --flatpak-smoke    # one machine
#
# Flags are dev-linux.sh's; Windows gets the dev-win.ps1 equivalent. Nothing launches over SSH, so
# --build-only is implied. ./setup/screenshots.sh opens the apps on their desktops.
set -euo pipefail

repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# A Mutagen session's remote end, such as hashem-windows:C:/Code/Hashem/TilawaBuild.
beta() {
    awk -v session="  $1:" '$0 == session { found = 1 }
        found && /beta:/ { sub(/.*beta: *"/, ""); sub(/".*/, ""); print; exit }' "$repo_dir/mutagen.yml"
}

# screenshots.sh sources this file for beta().
[[ "${BASH_SOURCE[0]}" == "$0" ]] || return 0

targets=()
linux_args=(--build-only)
win_args=(-BuildOnly)
linux_only=""
for arg in "$@"; do
    case "$arg" in
        windows|linux) targets+=("$arg") ;;
        --build-only) ;;
        --core) linux_args+=("$arg"); win_args+=(-Core) ;;
        --no-test) linux_args+=("$arg"); win_args+=(-NoTest) ;;
        --smoke) linux_args+=("$arg"); win_args+=(-Smoke) ;;
        -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
        -*) linux_args+=("$arg"); linux_only+=" $arg" ;;
        *) echo "Unknown target: $arg" >&2; exit 2 ;;
    esac
done
[[ ${#targets[@]} -gt 0 ]] || targets=(windows linux)

if [[ -n "$linux_only" && " ${targets[*]} " == *" windows "* ]]; then
    echo "dev-win.ps1 has no$linux_only. Name the linux target alone for Linux-only flags." >&2
    exit 2
fi
[[ -f "$repo_dir/mutagen.yml" ]] || {
    echo "No mutagen.yml in $repo_dir. Run this from the checkout Mutagen syncs." >&2
    exit 1
}

hosts=()
commands=()
for target in "${targets[@]}"; do
    session=$([[ "$target" == windows ]] && echo windows || echo ubuntu)
    remote=$(beta "$session")
    [[ -n "$remote" ]] || { echo "mutagen.yml has no $session session." >&2; exit 1; }
    mutagen sync flush "$session" >/dev/null || {
        echo "Mutagen did not flush $session; not building stale sources." >&2
        exit 1
    }
    hosts+=("${remote%%:*}")
    path="${remote#*:}"
    if [[ "$target" == windows ]]; then
        commands+=("powershell -NoProfile -ExecutionPolicy Bypass -File $path/setup/dev-win.ps1 ${win_args[*]}")
    else
        commands+=("$path/setup/dev-linux.sh ${linux_args[*]}")
    fi
done

log_dir="$repo_dir/build/logs"
mkdir -p "$log_dir"
pids=()
for i in "${!targets[@]}"; do
    target="${targets[$i]}"
    echo "== $target on ${hosts[$i]}: ${commands[$i]}"
    (ssh "${hosts[$i]}" "${commands[$i]}" 2>&1 | tee "$log_dir/$target.log" | sed -u "s/^/[$target] /") &
    pids+=("$!")
done

status=0
for i in "${!targets[@]}"; do
    if wait "${pids[$i]}"; then
        echo "== ${targets[$i]} passed"
    else
        echo "== ${targets[$i]} failed; full log in build/logs/${targets[$i]}.log" >&2
        status=1
    fi
done
exit "$status"
