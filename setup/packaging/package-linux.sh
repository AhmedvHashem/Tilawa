#!/usr/bin/env bash
set -euo pipefail

app_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/../../Tilawa/linuxApp" && pwd)
output=${1:-"$app_dir/bin/flatpak"}
mkdir -p "$output"
output=$(cd "$output" && pwd)
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
id=com.hashem.Tilawa

publish_options=()
if [[ -n "${TILAWA_VERSION:-}" ]]; then
    publish_options+=("-p:Version=$TILAWA_VERSION")
fi
if [[ -n "${TILAWA_UPDATE_FEED_URL:-}" ]]; then
    publish_options+=("-p:UpdateFeedUrl=$TILAWA_UPDATE_FEED_URL")
fi
if [[ -n "${SENTRY_DSN:-}" ]]; then
    publish_options+=("-p:SentryDsn=$SENTRY_DSN")
fi
dotnet publish "$app_dir/TilawaLinux.csproj" -c Release -r linux-x64 --self-contained true \
    -p:RestorePackagesPath="$stage/packages" -o "$stage/publish" "${publish_options[@]}"
cp "$app_dir/flatpak/$id."{yml,desktop,metainfo.xml} "$stage"
if [[ -n "${TILAWA_VERSION:-}" ]]; then
    python3 - "$stage/$id.metainfo.xml" "$TILAWA_VERSION" <<'PY'
from datetime import datetime, timezone
from sys import argv
from xml.etree import ElementTree

path, version = argv[1:]
metadata = ElementTree.parse(path)
releases = ElementTree.SubElement(metadata.getroot(), "releases")
ElementTree.SubElement(releases, "release", version=version, date=datetime.now(timezone.utc).date().isoformat())
metadata.write(path, encoding="UTF-8", xml_declaration=True)
PY
fi
flatpak-builder --arch=x86_64 --state-dir="$stage/state" --repo="$stage/repo" "$stage/app" "$stage/$id.yml"
flatpak build-bundle --arch=x86_64 --runtime-repo=https://flathub.org/repo/flathub.flatpakrepo "$stage/repo" "$output/$id.flatpak" "$id"
printf '%s\n' "$output/$id.flatpak"
