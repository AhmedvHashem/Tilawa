#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/../.." && pwd)
app_dir="$repo_dir/Tilawa/linuxApp"

version="${TILAWA_VERSION:-0.2.0}"
output=""
publish_dir=""
repo_url="${TILAWA_UPDATES_BASE_URL:-https://ahmedvhashem.dev/Tilawa}/apt"
gpg_public_key_file=""

usage() {
    cat <<'EOF'
Usage: setup/packaging/package-linux-deb.sh [options]

Options:
  --version <X.Y.Z>        Package version (default: TILAWA_VERSION or 0.2.0)
  --output <path>          Output .deb file or directory
  --publish-dir <dir>      Reuse an existing self-contained dotnet publish directory
  --repo-url <https-url>   APT repository base URL embedded in tilawa.sources
  --gpg-public-key <file>  ASCII-armored GPG public key (or set LINUX_GPG_PUBLIC_KEY env)
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version) version="$2"; shift 2 ;;
        --output) output="$2"; shift 2 ;;
        --publish-dir) publish_dir="$2"; shift 2 ;;
        --repo-url) repo_url="$2"; shift 2 ;;
        --gpg-public-key) gpg_public_key_file="$2"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done

if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Expected numeric semantic version X.Y.Z, got: $version" >&2
    exit 1
fi

command -v dpkg-deb >/dev/null || { echo "dpkg-deb is required." >&2; exit 1; }

if [[ -z "$output" ]]; then
    output="$app_dir/bin/packages/Tilawa-v$version-linux-x64.deb"
elif [[ "$output" != *.deb ]]; then
    mkdir -p "$output"
    output="${output%/}/Tilawa-v$version-linux-x64.deb"
fi
mkdir -p "$(dirname "$output")"
output="$(cd "$(dirname "$output")" && pwd)/$(basename "$output")"

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

if [[ -z "$publish_dir" ]]; then
    if [[ $(cat "$repo_dir/Tilawa/shared/build/nuget/.link-mode" 2>/dev/null) != release ]]; then
        echo "The shared core is a development build. Run ./setup/dev-linux.sh --deb first." >&2
        exit 1
    fi
    publish_dir="$stage/publish"
    publish_options=("-p:Version=$version")
    if [[ -n "${TILAWA_UPDATE_FEED_URL:-}" ]]; then
        publish_options+=("-p:UpdateFeedUrl=$TILAWA_UPDATE_FEED_URL")
    fi
    if [[ -n "${SENTRY_DSN:-}" ]]; then
        publish_options+=("-p:SentryDsn=$SENTRY_DSN")
    fi
    dotnet publish "$app_dir/TilawaLinux.csproj" -c Release -r linux-x64 --self-contained true \
        -p:RestorePackagesPath="$stage/packages" -o "$publish_dir" "${publish_options[@]}" >&2
fi

test -x "$publish_dir/TilawaLinux"
test -f "$publish_dir/libkn_tilawa_core.so"
test -f "$publish_dir/tilawa.gresource"

pkg="$stage/pkg"
install -d \
    "$pkg/DEBIAN" \
    "$pkg/opt/tilawa" \
    "$pkg/usr/bin" \
    "$pkg/usr/share/applications" \
    "$pkg/usr/share/metainfo" \
    "$pkg/usr/share/icons/hicolor/scalable/apps" \
    "$pkg/usr/share/icons/hicolor/symbolic/apps"

cp -a "$publish_dir/." "$pkg/opt/tilawa/"
chmod 0755 "$pkg/opt/tilawa/TilawaLinux"
ln -s /opt/tilawa/TilawaLinux "$pkg/usr/bin/tilawa"

install -Dm644 "$app_dir/flatpak/com.hashem.Tilawa.desktop" \
    "$pkg/usr/share/applications/com.hashem.Tilawa.desktop"
install -Dm644 "$publish_dir/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg" \
    "$pkg/usr/share/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg"
install -Dm644 "$publish_dir/icons/hicolor/symbolic/apps/com.hashem.Tilawa-symbolic.svg" \
    "$pkg/usr/share/icons/hicolor/symbolic/apps/com.hashem.Tilawa-symbolic.svg"

cp "$app_dir/flatpak/com.hashem.Tilawa.metainfo.xml" \
    "$pkg/usr/share/metainfo/com.hashem.Tilawa.metainfo.xml"
python3 - "$pkg/usr/share/metainfo/com.hashem.Tilawa.metainfo.xml" "$version" <<'PY'
from datetime import datetime, timezone
from sys import argv
from xml.etree import ElementTree

path, ver = argv[1:]
metadata = ElementTree.parse(path)
releases = ElementTree.SubElement(metadata.getroot(), "releases")
ElementTree.SubElement(releases, "release", version=ver, date=datetime.now(timezone.utc).date().isoformat())
metadata.write(path, encoding="UTF-8", xml_declaration=True)
PY
chmod 0644 "$pkg/usr/share/metainfo/com.hashem.Tilawa.metainfo.xml"

pub_key_asc=""
if [[ -n "$gpg_public_key_file" ]]; then
    pub_key_asc="$gpg_public_key_file"
elif [[ -n "${LINUX_GPG_PUBLIC_KEY:-}" ]]; then
    pub_key_asc="$stage/gpg.asc"
    printf '%s\n' "$LINUX_GPG_PUBLIC_KEY" > "$pub_key_asc"
fi

if [[ -n "$pub_key_asc" && -s "$pub_key_asc" ]]; then
    command -v gpg >/dev/null || { echo "gpg is required to embed the APT keyring." >&2; exit 1; }
    install -d "$pkg/usr/share/keyrings" "$pkg/etc/apt/sources.list.d"
    gpg --batch --yes --dearmor -o "$pkg/usr/share/keyrings/tilawa-archive-keyring.gpg" "$pub_key_asc"
    chmod 0644 "$pkg/usr/share/keyrings/tilawa-archive-keyring.gpg"
    cat > "$pkg/etc/apt/sources.list.d/tilawa.sources" <<EOF
Types: deb
URIs: $repo_url
Suites: stable
Components: main
Architectures: amd64
Signed-By: /usr/share/keyrings/tilawa-archive-keyring.gpg
EOF
    chmod 0644 "$pkg/etc/apt/sources.list.d/tilawa.sources"
    printf '%s\n' '/etc/apt/sources.list.d/tilawa.sources' > "$pkg/DEBIAN/conffiles"
fi

installed_size=$(du -sk "$pkg" | awk '{print $1}')
cat > "$pkg/DEBIAN/control" <<EOF
Package: tilawa
Version: $version
Section: sound
Priority: optional
Architecture: amd64
Maintainer: Ahmed Hashem <ahmedvhashem@users.noreply.github.com>
Homepage: https://github.com/AhmedvHashem/Tilawa
Installed-Size: $installed_size
Depends: libgtk-4-1 (>= 4.14), libadwaita-1-0 (>= 1.7), libgstreamer1.0-0, libgstreamer-plugins-base1.0-0, gstreamer1.0-plugins-base, gstreamer1.0-plugins-good, libfontconfig1, adwaita-icon-theme
Recommends: gstreamer1.0-libav | gstreamer1.0-plugins-ugly, gstreamer1.0-pipewire | gstreamer1.0-pulseaudio
Description: Listen to Quran recitations
 Browse Quran reciters, choose a riwayah and recording style, and stream
 complete surahs. Keep favorite recitations and reciters, create collections,
 and resume listening from your history.
EOF

cat > "$pkg/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
fi
EOF
chmod 0755 "$pkg/DEBIAN/postinst"

cat > "$pkg/DEBIAN/postrm" <<'EOF'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
fi
EOF
chmod 0755 "$pkg/DEBIAN/postrm"

dpkg-deb --root-owner-group --build "$pkg" "$output" >/dev/null
printf '%s\n' "$output"
