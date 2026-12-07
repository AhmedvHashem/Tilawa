#!/usr/bin/env bash
# One-time dev environment bootstrap for macOS (Apple Silicon).
# Checks each component before installing so it is safe to re-run.
set -euo pipefail

ok()   { printf '[ok]   %s\n' "$1"; }
info() { printf '==>    %s\n' "$1"; }
warn() { printf '[warn] %s\n' "$1" >&2; }

arch=$(uname -m)
if [[ "$arch" != "arm64" ]]; then
    echo "Unsupported architecture: $arch (Tilawa macOS targets macosArm64 / Apple Silicon only)." >&2
    exit 1
fi

# 1. Xcode / Command Line Tools
if command -v xcodebuild >/dev/null 2>&1 && xcode_ver=$(xcodebuild -version 2>/dev/null | awk 'NR==1 {print $2}'); then
    xcode_major=${xcode_ver%%.*}
    if [[ "$xcode_major" =~ ^[0-9]+$ ]] && (( xcode_major >= 26 )); then
        ok "Xcode $xcode_ver"
    else
        warn "Xcode $xcode_ver found, but Tilawa requires Xcode 26+ (for macOS 26 SDK / Liquid Glass)."
    fi
else
    warn "Full Xcode 26+ not detected. Install Xcode 26+ from the App Store or developer.apple.com."
    if xcode-select -p >/dev/null 2>&1; then
        ok "Xcode Command Line Tools ($(xcode-select -p))"
    else
        info "Triggering Xcode Command Line Tools installer..."
        xcode-select --install || true
    fi
fi

# 2. Homebrew
if command -v brew >/dev/null 2>&1; then
    ok "Homebrew ($(brew --version | head -n1))"
elif [[ -x /opt/homebrew/bin/brew ]]; then
    eval "$(/opt/homebrew/bin/brew shellenv)"
    ok "Homebrew ($(brew --version | head -n1))"
else
    info "Installing Homebrew..."
    /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"
    eval "$(/opt/homebrew/bin/brew shellenv)"
fi

# 3. JDK 21 (Temurin)
if /usr/libexec/java_home -v 21 >/dev/null 2>&1; then
    java21_home=$(/usr/libexec/java_home -v 21)
    ok "JDK 21 ($java21_home)"
elif command -v java >/dev/null 2>&1 && java -version 2>&1 | grep -qE 'version "21(\.|")'; then
    ok "JDK 21 ($(java -version 2>&1 | head -n1))"
else
    info "Installing Temurin JDK 21 via Homebrew..."
    brew install --cask temurin@21
fi

# 4. Python 3
if command -v python3 >/dev/null 2>&1; then
    ok "Python 3 ($(python3 --version))"
else
    info "Installing Python 3 via Homebrew..."
    brew install python
fi

# 5. Mutagen (live one-way sync to Windows & Ubuntu build hosts)
if command -v mutagen >/dev/null 2>&1; then
    ok "Mutagen ($(mutagen version))"
else
    info "Installing Mutagen via Homebrew..."
    brew install mutagen-io/mutagen/mutagen
fi

# 6. Android SDK (optional, informational check)
android_sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Library/Android/sdk}}"
if [[ -d "$android_sdk" ]]; then
    ok "Android SDK ($android_sdk)"
else
    warn "Android SDK not found at $android_sdk (optional until building androidApp)."
fi

echo ""
echo "macOS setup complete."
echo "  Next: setup/dev-mac.sh --core"
