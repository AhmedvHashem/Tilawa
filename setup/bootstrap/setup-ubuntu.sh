#!/usr/bin/env bash
# One-time dev environment bootstrap for Ubuntu (x86_64, 26.04+).
# Checks each component before installing so it is safe to re-run.
set -euo pipefail

ok()   { printf '[ok]   %s\n' "$1"; }
info() { printf '==>    %s\n' "$1"; }

arch=$(uname -m)
if [[ "$arch" != "x86_64" ]]; then
    echo "Unsupported architecture: $arch (Tilawa Linux targets linux-x64 / x86_64 only)." >&2
    exit 1
fi

# 1. System packages (GTK 4 / libadwaita, GStreamer, Flatpak, SSH, build tools)
apt_packages=(
    git
    curl
    python3
    python3-gi
    openssh-client
    openssh-server
    elfutils
    rpm
    flatpak
    flatpak-builder
    libglib2.0-bin
    libglib2.0-dev-bin
    librsvg2-common
    libgtk-4-1
    libadwaita-1-0
    gstreamer1.0-plugins-base
    gstreamer1.0-plugins-good
    gstreamer1.0-plugins-ugly
    gstreamer1.0-libav
    fontconfig
    xvfb
    xauth
)

# Gradle provisions JDK 26 for its daemon. Use a local JDK to launch the wrapper.
if command -v java >/dev/null 2>&1 && java -version 2>&1 | grep -qE 'version "2[1-6](\.|")'; then
    ok "Gradle launcher ($(java -version 2>&1 | head -n1))"
else
    apt_packages+=(openjdk-21-jdk)
fi

missing_apt=()
for pkg in "${apt_packages[@]}"; do
    if dpkg -s "$pkg" >/dev/null 2>&1; then
        ok "apt: $pkg"
    else
        missing_apt+=("$pkg")
    fi
done

if (( ${#missing_apt[@]} > 0 )); then
    info "Installing missing apt packages: ${missing_apt[*]}"
    sudo apt-get update
    sudo apt-get install -y "${missing_apt[@]}"
else
    ok "All required apt packages are already installed."
fi

python3 "$(dirname "$0")/install_mutagen.py"

# 2. .NET 10 SDK
if [[ -x "$HOME/.dotnet/dotnet" ]] && ! command -v dotnet >/dev/null 2>&1; then
    export DOTNET_ROOT="$HOME/.dotnet"
    export PATH="$DOTNET_ROOT:$HOME/.dotnet/tools:$PATH"
fi

if command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks | grep -q '^10\.'; then
    ok ".NET 10 SDK ($(dotnet --list-sdks | awk '/^10\./ {print $1; exit}'))"
elif apt-cache show dotnet-sdk-10.0 >/dev/null 2>&1; then
    info "Installing dotnet-sdk-10.0 via apt..."
    sudo apt-get install -y dotnet-sdk-10.0
else
    info "Installing .NET 10 SDK to ~/.dotnet via dotnet-install.sh..."
    curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
    rm -f /tmp/dotnet-install.sh
    if ! grep -q 'DOTNET_ROOT' "$HOME/.bashrc" 2>/dev/null; then
        cat <<'EOF' >> "$HOME/.bashrc"

export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$HOME/.dotnet/tools:$PATH"
EOF
    fi
    export DOTNET_ROOT="$HOME/.dotnet"
    export PATH="$DOTNET_ROOT:$HOME/.dotnet/tools:$PATH"
fi

# 3. GNOME 51 Flatpak runtime & SDK (for Flatpak build & CI parity)
if flatpak remotes --user --columns=name 2>/dev/null | grep -qx 'flathub'; then
    ok "Flatpak user remote: flathub"
else
    info "Adding Flathub user remote..."
    flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo
fi

missing_flatpak=()
for ref in org.gnome.Platform//51 org.gnome.Sdk//51; do
    if flatpak info --user "$ref" >/dev/null 2>&1; then
        ok "Flatpak: $ref"
    else
        missing_flatpak+=("$ref")
    fi
done

if (( ${#missing_flatpak[@]} > 0 )); then
    info "Installing Flatpak refs: ${missing_flatpak[*]}"
    flatpak install --user -y flathub "${missing_flatpak[@]}"
fi

# 4. OpenSSH server
if systemctl is-active --quiet ssh && systemctl is-enabled --quiet ssh; then
    ok "OpenSSH server (active & enabled)"
else
    info "Enabling and starting OpenSSH server..."
    sudo systemctl enable --now ssh
fi

echo ""
echo "Ubuntu setup complete."
echo "  Java:   $(java -version 2>&1 | head -n1)"
echo "  .NET:   $(dotnet --version)"
echo "  Next:   setup/dev-linux.sh --core"
