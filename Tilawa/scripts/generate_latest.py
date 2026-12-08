#!/usr/bin/env python3
"""Generate latest.json from GitHub Releases API output for desktop update checks."""

from __future__ import annotations

import argparse
import json
import re
from pathlib import Path
from typing import Any

TAG_RE = re.compile(r"^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$")

ASSET_SUFFIXES = (
    ("macos", "-macos-arm64.zip"),
    ("windowsSetup", "-windows-x64-Setup.exe"),
    ("windowsMsix", "-windows-x64.msix"),
    ("windowsPortable", "-windows-x64-portable.zip"),
    ("linuxDeb", "-linux-x64.deb"),
    ("linuxRpm", "-linux-x64.rpm"),
    ("linuxFlatpak", "-linux-x64.flatpak"),
)


def parse_tag(tag: Any) -> tuple[int, int, int] | None:
    if not isinstance(tag, str):
        return None
    match = TAG_RE.match(tag.strip())
    if not match:
        return None
    return (int(match.group(1)), int(match.group(2)), int(match.group(3)))


def extract_assets(release: dict[str, Any]) -> dict[str, str]:
    found: dict[str, str] = {}
    raw_assets = release.get("assets")
    if not isinstance(raw_assets, list):
        return found
    for asset in raw_assets:
        if not isinstance(asset, dict):
            continue
        name = asset.get("name")
        url = asset.get("browser_download_url")
        if not isinstance(name, str) or not isinstance(url, str) or not url.startswith("https://"):
            continue
        for key, suffix in ASSET_SUFFIXES:
            if name.endswith(suffix) and key not in found:
                found[key] = url
    return found


def select_latest(releases: list[Any]) -> dict[str, Any]:
    candidates: list[tuple[tuple[int, int, int], str, bool, dict[str, Any]]] = []
    for item in releases:
        if not isinstance(item, dict):
            continue
        if item.get("draft", False):
            continue
        semver = parse_tag(item.get("tag_name"))
        if semver is None:
            continue
        release_url = item.get("html_url")
        if not isinstance(release_url, str) or not release_url.startswith("https://"):
            continue
        published_at = item.get("published_at")
        published_key = published_at if isinstance(published_at, str) else ""
        is_prerelease = bool(item.get("prerelease", False))
        candidates.append((semver, published_key, is_prerelease, item))

    if not candidates:
        return {}

    # Prefer published stable releases once any exist so prereleases never shadow them.
    stable = [entry for entry in candidates if not entry[2]]
    pool = stable if stable else candidates
    semver, published_at, is_prerelease, chosen = max(pool, key=lambda entry: (entry[0], entry[1]))
    version = f"{semver[0]}.{semver[1]}.{semver[2]}"

    payload: dict[str, Any] = {
        "version": version,
        "tag": str(chosen["tag_name"]).strip(),
        "prerelease": is_prerelease,
        "releaseUrl": str(chosen["html_url"]).strip(),
        "assets": extract_assets(chosen),
    }
    if published_at:
        payload["publishedAt"] = published_at
    return payload


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--releases", required=True, type=Path, help="Path to GitHub Releases JSON array")
    parser.add_argument("--output", required=True, type=Path, help="Destination latest.json path")
    args = parser.parse_args()

    raw = json.loads(args.releases.read_text(encoding="utf-8"))
    if not isinstance(raw, list):
        raise ValueError(f"{args.releases}: expected a JSON array of releases")

    payload = select_latest(raw)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
