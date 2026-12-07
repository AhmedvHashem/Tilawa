#!/usr/bin/env bash
set -euo pipefail

# Signs Tilawa.app and Sparkle.framework inside-out (never with `codesign --deep`,
# which breaks Sparkle's nested XPC services and helper apps under notarization).
app=${1:?Usage: sign-mac.sh <path/to/Tilawa.app> <identity-or-dash> [keychain]}
identity=${2:?Usage: sign-mac.sh <path/to/Tilawa.app> <identity-or-dash> [keychain]}
keychain=${3:-}

flags=(--force --sign "$identity")
if [[ "$identity" != "-" ]]; then
    flags+=(--options runtime --timestamp)
fi
if [[ -n "$keychain" ]]; then
    flags+=(--keychain "$keychain")
fi

sparkle="$app/Contents/Frameworks/Sparkle.framework"
if [[ -d "$sparkle" ]]; then
    for nested in \
        "$sparkle/Versions/B/XPCServices/Installer.xpc" \
        "$sparkle/Versions/B/XPCServices/Downloader.xpc" \
        "$sparkle/Versions/B/Autoupdate" \
        "$sparkle/Versions/B/Updater.app"
    do
        if [[ -e "$nested" ]]; then
            codesign "${flags[@]}" "$nested"
        fi
    done
    codesign "${flags[@]}" "$sparkle"
fi

codesign "${flags[@]}" "$app"
codesign --verify --deep --strict "$app"
