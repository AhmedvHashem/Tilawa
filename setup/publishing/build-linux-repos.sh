#!/usr/bin/env bash
set -euo pipefail

deb_dir=""
rpm_dir=""
output_dir=""
base_url="${TILAWA_UPDATES_BASE_URL:-https://ahmedvhashem.dev/Tilawa}"

usage() {
    cat <<'EOF'
Usage: setup/publishing/build-linux-repos.sh --output-dir <site> [--deb-dir <dir>] [--rpm-dir <dir>] [--base-url <url>]

Builds GPG-signed APT (`apt/`) and DNF/RPM (`rpm/x86_64/`) static repositories for GitHub Pages.
Requires LINUX_GPG_PRIVATE_KEY in the environment to publish signed repositories.
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --deb-dir) deb_dir="$2"; shift 2 ;;
        --rpm-dir) rpm_dir="$2"; shift 2 ;;
        --output-dir) output_dir="$2"; shift 2 ;;
        --base-url) base_url="$2"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done

if [[ -z "$output_dir" ]]; then
    echo "--output-dir is required." >&2
    exit 1
fi

base_url="${base_url%/}"
mkdir -p "$output_dir"

if [[ -z "${LINUX_GPG_PRIVATE_KEY:-}" ]]; then
    echo "LINUX_GPG_PRIVATE_KEY is not set; skipping APT/RPM repository generation." >&2
    exit 0
fi

command -v gpg >/dev/null || { echo "gpg is required." >&2; exit 1; }

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

gnupg_home="$stage/gnupg"
mkdir -p "$gnupg_home"
chmod 700 "$gnupg_home"
export GNUPGHOME="$gnupg_home"

printf '%s\n' "$LINUX_GPG_PRIVATE_KEY" | gpg --batch --import >/dev/null 2>&1
key_fpr=$(gpg --list-secret-keys --with-colons | awk -F: '/^fpr:/ {print $10; exit}')
if [[ -z "$key_fpr" ]]; then
    echo "Could not find secret key fingerprint in LINUX_GPG_PRIVATE_KEY." >&2
    exit 1
fi

gpg --batch --yes --armor --export "$key_fpr" > "$output_dir/gpg.asc"
gpg --batch --yes --export "$key_fpr" > "$output_dir/tilawa-archive-keyring.gpg"

cat > "$output_dir/tilawa.sources" <<EOF
Types: deb
URIs: $base_url/apt
Suites: stable
Components: main
Architectures: amd64
Signed-By: /usr/share/keyrings/tilawa-archive-keyring.gpg
EOF

cat > "$output_dir/tilawa.repo" <<EOF
[tilawa]
name=Tilawa
baseurl=$base_url/rpm/x86_64/
enabled=1
gpgcheck=1
repo_gpgcheck=1
gpgkey=$base_url/gpg.asc
EOF

# Build GPG-signed APT repository when .deb packages exist.
if [[ -n "$deb_dir" && -d "$deb_dir" ]] && compgen -G "$deb_dir/*.deb" >/dev/null; then
    command -v dpkg-scanpackages >/dev/null || { echo "dpkg-scanpackages (dpkg-dev) is required." >&2; exit 1; }
    command -v apt-ftparchive >/dev/null || { echo "apt-ftparchive (apt-utils) is required." >&2; exit 1; }

    apt_root="$output_dir/apt"
    pool_dir="$apt_root/pool/main/t/tilawa"
    bin_dir="$apt_root/dists/stable/main/binary-amd64"
    mkdir -p "$pool_dir" "$bin_dir"
    cp "$deb_dir"/*.deb "$pool_dir/"

    (
        cd "$apt_root"
        dpkg-scanpackages --arch amd64 --multiversion pool /dev/null > "$bin_dir/Packages"
        gzip -9cn "$bin_dir/Packages" > "$bin_dir/Packages.gz"
        apt-ftparchive \
            -o APT::FTPArchive::Release::Origin=Tilawa \
            -o APT::FTPArchive::Release::Label=Tilawa \
            -o APT::FTPArchive::Release::Suite=stable \
            -o APT::FTPArchive::Release::Codename=stable \
            -o APT::FTPArchive::Release::Architectures=amd64 \
            -o APT::FTPArchive::Release::Components=main \
            -o APT::FTPArchive::Release::Description="Tilawa Linux APT Repository" \
            release dists/stable > dists/stable/Release
        gpg --batch --yes --digest-algo SHA256 -u "$key_fpr" --clearsign \
            -o dists/stable/InRelease dists/stable/Release
        gpg --batch --yes --digest-algo SHA256 -u "$key_fpr" -abs \
            -o dists/stable/Release.gpg dists/stable/Release
    )
    gpg --batch --verify "$apt_root/dists/stable/InRelease" >/dev/null 2>&1
    gpg --batch --verify "$apt_root/dists/stable/Release.gpg" "$apt_root/dists/stable/Release" >/dev/null 2>&1
fi

# Build GPG-signed DNF/RPM repository when .rpm packages exist.
if [[ -n "$rpm_dir" && -d "$rpm_dir" ]] && compgen -G "$rpm_dir/*.rpm" >/dev/null; then
    command -v createrepo_c >/dev/null || { echo "createrepo_c is required." >&2; exit 1; }

    rpm_root="$output_dir/rpm/x86_64"
    mkdir -p "$rpm_root"
    cp "$rpm_dir"/*.rpm "$rpm_root/"

    createrepo_c --no-database "$rpm_root" >/dev/null
    gpg --batch --yes --digest-algo SHA256 -u "$key_fpr" --detach-sign --armor \
        -o "$rpm_root/repodata/repomd.xml.asc" "$rpm_root/repodata/repomd.xml"
    gpg --batch --verify "$rpm_root/repodata/repomd.xml.asc" "$rpm_root/repodata/repomd.xml" >/dev/null 2>&1
fi
