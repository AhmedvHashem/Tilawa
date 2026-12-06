#!/usr/bin/env bash
# One-time dev environment bootstrap for Ubuntu 26.04 (x86_64).
set -euo pipefail

arch=$(uname -m)
if [[ "$arch" != "x86_64" ]]; then
    echo "Unsupported architecture: $arch (Tilawa Linux targets linux-x64 / x86_64 only)." >&2
    exit 1
fi

echo "==> Installing base build, GTK 4 / libadwaita, GStreamer, Flatpak, and SSH packages..."
sudo apt-get update
sudo apt-get install -y \
    git \
    curl \
    python3 \
    openssh-server \
    openjdk-21-jdk \
    elfutils \
    flatpak \
    flatpak-builder \
    libglib2.0-bin \
    libglib2.0-dev-bin \
    librsvg2-common \
    libgtk-4-1 \
    libadwaita-1-0 \
    gstreamer1.0-plugins-base \
    gstreamer1.0-plugins-good \
    gstreamer1.0-plugins-ugly \
    gstreamer1.0-libav \
    fontconfig \
    xvfb \
    xauth

echo "==> Installing .NET 10 SDK..."
if command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks | grep -q '^10\.'; then
    echo ".NET 10 SDK already installed: $(dotnet --version)"
elif apt-cache show dotnet-sdk-10.0 >/dev/null 2>&1; then
    sudo apt-get install -y dotnet-sdk-10.0
else
    echo "dotnet-sdk-10.0 not in apt; installing to ~/.dotnet via dotnet-install.sh..."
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

echo "==> Installing GNOME 49 Flatpak runtime & SDK (for Flatpak build & CI parity)..."
flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo
flatpak install --user -y flathub org.gnome.Platform//49 org.gnome.Sdk//49

echo "==> Enabling OpenSSH server..."
sudo systemctl enable --now ssh

echo ""
echo "Ubuntu 26.04 setup complete."
echo "  Java:   $(java -version 2>&1 | head -n1)"
echo "  .NET:   $(dotnet --version)"
echo "  Next:   Tilawa/scripts/dev-linux.sh --core"
