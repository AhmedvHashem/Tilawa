#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo_dir=$(cd "$script_dir/../.." && pwd)
app_dir="$repo_dir/Tilawa/linuxApp"

version="${TILAWA_VERSION:-0.2.0}"
output=""
publish_dir=""
repo_url="${TILAWA_UPDATES_BASE_URL:-https://ahmedvhashem.dev/Tilawa}/rpm/x86_64/"
gpg_public_key_file=""
sign_rpm=false

usage() {
    cat <<'EOF'
Usage: setup/packaging/package-linux-rpm.sh [options]

Options:
  --version <X.Y.Z>        Package version (default: TILAWA_VERSION or 0.2.0)
  --output <path>          Output .rpm file or directory
  --publish-dir <dir>      Reuse an existing self-contained dotnet publish directory
  --repo-url <https-url>   DNF repository baseurl embedded in tilawa.repo
  --gpg-public-key <file>  ASCII-armored GPG public key (or set LINUX_GPG_PUBLIC_KEY env)
  --sign                   Sign the .rpm with LINUX_GPG_PRIVATE_KEY via rpmsign
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version) version="$2"; shift 2 ;;
        --output) output="$2"; shift 2 ;;
        --publish-dir) publish_dir="$2"; shift 2 ;;
        --repo-url) repo_url="$2"; shift 2 ;;
        --gpg-public-key) gpg_public_key_file="$2"; shift 2 ;;
        --sign) sign_rpm=true; shift ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done

if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Expected numeric semantic version X.Y.Z, got: $version" >&2
    exit 1
fi

command -v rpmbuild >/dev/null || { echo "rpmbuild (rpm package) is required." >&2; exit 1; }

if [[ -z "$output" ]]; then
    output="$app_dir/bin/packages/Tilawa-v$version-linux-x64.rpm"
elif [[ "$output" != *.rpm ]]; then
    mkdir -p "$output"
    output="${output%/}/Tilawa-v$version-linux-x64.rpm"
fi
mkdir -p "$(dirname "$output")"
output="$(cd "$(dirname "$output")" && pwd)/$(basename "$output")"

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

if [[ -z "$publish_dir" ]]; then
    if [[ $(cat "$repo_dir/Tilawa/shared/build/nuget/.link-mode" 2>/dev/null) != release ]]; then
        echo "The shared core is a development build. Run ./setup/dev-linux.sh --rpm first." >&2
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

topdir="$stage/rpmbuild"
mkdir -p "$topdir"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}

cp -a "$publish_dir" "$topdir/SOURCES/publish"
chmod 0755 "$topdir/SOURCES/publish/TilawaLinux"
cp "$app_dir/flatpak/com.hashem.Tilawa.desktop" "$topdir/SOURCES/com.hashem.Tilawa.desktop"
cp "$app_dir/flatpak/com.hashem.Tilawa.metainfo.xml" "$topdir/SOURCES/com.hashem.Tilawa.metainfo.xml"
python3 - "$topdir/SOURCES/com.hashem.Tilawa.metainfo.xml" "$version" <<'PY'
from datetime import datetime, timezone
from sys import argv
from xml.etree import ElementTree

path, ver = argv[1:]
metadata = ElementTree.parse(path)
releases = ElementTree.SubElement(metadata.getroot(), "releases")
ElementTree.SubElement(releases, "release", version=ver, date=datetime.now(timezone.utc).date().isoformat())
metadata.write(path, encoding="UTF-8", xml_declaration=True)
PY

repo_install=""
repo_files=""
pub_key_asc=""
if [[ -n "$gpg_public_key_file" ]]; then
    pub_key_asc="$gpg_public_key_file"
elif [[ -n "${LINUX_GPG_PUBLIC_KEY:-}" ]]; then
    pub_key_asc="$stage/gpg.asc"
    printf '%s\n' "$LINUX_GPG_PUBLIC_KEY" > "$pub_key_asc"
fi

if [[ -n "$pub_key_asc" && -s "$pub_key_asc" ]]; then
    cp "$pub_key_asc" "$topdir/SOURCES/RPM-GPG-KEY-tilawa"
    cat > "$topdir/SOURCES/tilawa.repo" <<EOF
[tilawa]
name=Tilawa
baseurl=$repo_url
enabled=1
gpgcheck=1
repo_gpgcheck=1
gpgkey=file:///etc/pki/rpm-gpg/RPM-GPG-KEY-tilawa
EOF
    repo_install=$(cat <<'EOF'
install -Dm644 %{_sourcedir}/RPM-GPG-KEY-tilawa %{buildroot}/etc/pki/rpm-gpg/RPM-GPG-KEY-tilawa
install -Dm644 %{_sourcedir}/tilawa.repo %{buildroot}/etc/yum.repos.d/tilawa.repo
EOF
)
    repo_files=$(cat <<'EOF'
/etc/pki/rpm-gpg/RPM-GPG-KEY-tilawa
%config(noreplace) /etc/yum.repos.d/tilawa.repo
EOF
)
fi

cat > "$topdir/SPECS/tilawa.spec" <<EOF
%global debug_package %{nil}
%global _build_id_links none
%define __os_install_post %{nil}

Name:           tilawa
Version:        $version
Release:        1
Summary:        Listen to Quran recitations
License:        LicenseRef-Waqf-1.0
URL:            https://github.com/AhmedvHashem/Tilawa
AutoReqProv:    no
Requires:       gtk4 >= 4.14
Requires:       libadwaita >= 1.7
Requires:       gstreamer1
Requires:       gstreamer1-plugins-base
Requires:       gstreamer1-plugins-good
Requires:       fontconfig
Requires:       adwaita-icon-theme
Recommends:     pipewire-gstreamer

%description
Browse Quran reciters, choose a riwayah and recording style, and stream
complete surahs. Keep favorite recitations and reciters, create collections,
and resume listening from your history.

%install
install -d %{buildroot}/opt/tilawa %{buildroot}/usr/bin
cp -a %{_sourcedir}/publish/. %{buildroot}/opt/tilawa/
chmod 0755 %{buildroot}/opt/tilawa/TilawaLinux
ln -s /opt/tilawa/TilawaLinux %{buildroot}/usr/bin/tilawa
install -Dm644 %{_sourcedir}/com.hashem.Tilawa.desktop %{buildroot}/usr/share/applications/com.hashem.Tilawa.desktop
install -Dm644 %{_sourcedir}/com.hashem.Tilawa.metainfo.xml %{buildroot}/usr/share/metainfo/com.hashem.Tilawa.metainfo.xml
install -Dm644 %{_sourcedir}/publish/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg %{buildroot}/usr/share/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg
install -Dm644 %{_sourcedir}/publish/icons/hicolor/symbolic/apps/com.hashem.Tilawa-symbolic.svg %{buildroot}/usr/share/icons/hicolor/symbolic/apps/com.hashem.Tilawa-symbolic.svg
$repo_install

%post
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || :
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || :
fi

%postun
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q /usr/share/applications || :
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || :
fi

%files
/opt/tilawa
/usr/bin/tilawa
/usr/share/applications/com.hashem.Tilawa.desktop
/usr/share/metainfo/com.hashem.Tilawa.metainfo.xml
/usr/share/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg
/usr/share/icons/hicolor/symbolic/apps/com.hashem.Tilawa-symbolic.svg
$repo_files
EOF

rpmbuild --define "_topdir $topdir" --target x86_64 -bb "$topdir/SPECS/tilawa.spec" >/dev/null
built_rpm=$(find "$topdir/RPMS/x86_64" -maxdepth 1 -name '*.rpm' | head -n 1)
if [[ -z "$built_rpm" || ! -f "$built_rpm" ]]; then
    echo "rpmbuild did not produce an x86_64 .rpm package." >&2
    exit 1
fi
cp "$built_rpm" "$output"

if [[ "$sign_rpm" == true ]]; then
    if [[ -z "${LINUX_GPG_PRIVATE_KEY:-}" ]]; then
        echo "LINUX_GPG_PRIVATE_KEY must be set when using --sign." >&2
        exit 1
    fi
    command -v rpmsign >/dev/null || { echo "rpmsign is required when using --sign." >&2; exit 1; }
    command -v gpg >/dev/null || { echo "gpg is required when using --sign." >&2; exit 1; }
    gnupg_home="$stage/gnupg"
    mkdir -p "$gnupg_home"
    chmod 700 "$gnupg_home"
    export GNUPGHOME="$gnupg_home"
    printf '%s\n' "$LINUX_GPG_PRIVATE_KEY" | gpg --batch --import >/dev/null 2>&1
    key_fpr=$(gpg --list-secret-keys --with-colons | awk -F: '/^fpr:/ {print $10; exit}')
    if [[ -z "$key_fpr" ]]; then
        echo "Could not find secret key fingerprint after importing LINUX_GPG_PRIVATE_KEY." >&2
        exit 1
    fi
    rpmsign \
        --define "_gpg_name $key_fpr" \
        --define "_gpg_path $gnupg_home" \
        --define "__gpg_sign_cmd %{__gpg} gpg --batch --no-verbose --no-armor --no-secmem-warning -u \"%{_gpg_name}\" -sbo %{__signature_filename} --digest-algo sha256 %{__plaintext_filename}" \
        --addsign "$output" >/dev/null
    rpm_db="$stage/rpmdb"
    mkdir -p "$rpm_db"
    gpg --batch --armor --export "$key_fpr" > "$stage/sign-pub.asc"
    rpm --dbpath "$rpm_db" --import "$stage/sign-pub.asc"
    rpm --dbpath "$rpm_db" --checksig "$output" >/dev/null
fi

printf '%s\n' "$output"
