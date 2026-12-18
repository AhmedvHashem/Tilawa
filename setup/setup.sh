#!/usr/bin/env bash
# Auto-detect the host OS and run the matching Tilawa setup script.
# Works on macOS, Ubuntu Linux, and Windows (via Git Bash / MSYS2 / Cygwin).
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
os=$(uname -s)

case "$os" in
    Darwin)
        echo "Detected macOS -> running setup/bootstrap/setup-mac.sh"
        exec bash "$script_dir/bootstrap/setup-mac.sh" "$@"
        ;;
    Linux)
        if grep -qiE 'microsoft|wsl' /proc/version 2>/dev/null; then
            echo "WSL detected. Run setup/bootstrap/setup-windows.ps1 from native Windows PowerShell for the Windows port, or run setup/bootstrap/setup-ubuntu.sh on native Ubuntu desktop for the Linux port." >&2
            exit 1
        fi
        if [[ -r /etc/os-release ]] && ! grep -qiE '^(ID|ID_LIKE)=.*(ubuntu|debian)' /etc/os-release; then
            echo "Warning: non-Ubuntu/Debian Linux detected; setup-ubuntu.sh uses apt." >&2
        fi
        echo "Detected Linux -> running setup/bootstrap/setup-ubuntu.sh"
        exec bash "$script_dir/bootstrap/setup-ubuntu.sh" "$@"
        ;;
    MINGW*|MSYS*|CYGWIN*)
        echo "Detected Windows -> running setup/bootstrap/setup-windows.ps1"
        win_script="$script_dir/bootstrap/setup-windows.ps1"
        if command -v cygpath >/dev/null 2>&1; then
            win_script=$(cygpath -w "$win_script")
        fi
        exec powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$win_script" "$@"
        ;;
    *)
        echo "Unsupported OS: $os" >&2
        exit 1
        ;;
esac
