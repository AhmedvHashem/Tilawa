#!/usr/bin/env bash
set -euo pipefail

app_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
output=${1:-"$app_dir/bin/flatpak"}
mkdir -p "$output"
output=$(cd "$output" && pwd)
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
id=com.hashem.Tilawa

dotnet publish "$app_dir/TilawaLinux.csproj" -c Release -r linux-x64 --self-contained true \
    -p:RestorePackagesPath="$stage/packages" -o "$stage/publish"
cp "$app_dir/flatpak/$id."{yml,desktop,metainfo.xml} "$stage"
flatpak-builder --arch=x86_64 --state-dir="$stage/state" --repo="$stage/repo" "$stage/app" "$stage/$id.yml"
flatpak build-bundle --arch=x86_64 --runtime-repo=https://flathub.org/repo/flathub.flatpakrepo "$stage/repo" "$output/$id.flatpak" "$id"
printf '%s\n' "$output/$id.flatpak"
