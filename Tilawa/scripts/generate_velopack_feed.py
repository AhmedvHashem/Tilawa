#!/usr/bin/env python3
"""Merge published GitHub Releases' Velopack manifests into a GitHub Pages releases.win.json feed."""

from __future__ import annotations

import argparse
import json
import re
from pathlib import Path
from typing import Any

SEMVER_RE = re.compile(r"^v?(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$")


def parse_semver(raw: Any) -> tuple[int, int, int] | None:
    if not isinstance(raw, str):
        return None
    match = SEMVER_RE.match(raw.strip())
    if not match:
        return None
    return (int(match.group(1)), int(match.group(2)), int(match.group(3)))


def normalize_asset_type(raw: Any) -> str | None:
    if isinstance(raw, str):
        lowered = raw.strip().lower()
        if lowered == "full":
            return "Full"
        if lowered == "delta":
            return "Delta"
    elif isinstance(raw, int):
        if raw == 0:
            return "Full"
        if raw == 1:
            return "Delta"
    return None


def select_releases(releases: list[Any]) -> list[dict[str, Any]]:
    published: list[dict[str, Any]] = []
    for release in releases:
        if not isinstance(release, dict) or release.get("draft", False):
            continue
        assets = release.get("assets")
        if not isinstance(assets, list):
            continue
        has_feed = any(
            isinstance(asset, dict) and asset.get("name") == "releases.win.json"
            for asset in assets
        )
        if has_feed:
            published.append(release)

    # Once any stable release publishes a Velopack feed, exclude prereleases so previews never shadow stable.
    stable = [r for r in published if not bool(r.get("prerelease", False))]
    return stable if stable else published


def build_asset_url_map(releases: list[dict[str, Any]]) -> dict[str, str]:
    # Sort oldest-to-newest so newer releases win on filename collisions.
    ordered = sorted(
        releases,
        key=lambda r: (parse_semver(r.get("tag_name")) or (0, 0, 0), str(r.get("published_at") or "")),
    )
    urls: dict[str, str] = {}
    for release in ordered:
        for asset in release.get("assets") or []:
            if not isinstance(asset, dict):
                continue
            name = asset.get("name")
            url = asset.get("browser_download_url")
            if isinstance(name, str) and isinstance(url, str) and url.startswith("https://"):
                urls[name] = url
    return urls


def merge_feeds(releases: list[Any], input_dir: Path) -> dict[str, Any]:
    selected = select_releases(releases)
    selected_tags = {
        str(r.get("tag_name")).strip()
        for r in selected
        if isinstance(r.get("tag_name"), str)
    }
    asset_urls = build_asset_url_map(selected)

    merged: dict[tuple[tuple[int, int, int], str, str], dict[str, Any]] = {}
    for path in sorted(input_dir.glob("*.json")):
        if selected_tags and path.stem not in selected_tags:
            continue
        payload = json.loads(path.read_text(encoding="utf-8"))
        raw_assets = payload.get("Assets") if isinstance(payload, dict) else None
        if not isinstance(raw_assets, list):
            continue
        for entry in raw_assets:
            if not isinstance(entry, dict):
                continue
            asset_type = normalize_asset_type(entry.get("Type"))
            if asset_type is None:
                continue
            semver = parse_semver(entry.get("Version"))
            if semver is None:
                continue
            filename = entry.get("FileName")
            if not isinstance(filename, str) or filename not in asset_urls:
                continue
            package_id = entry.get("PackageId")
            sha1 = entry.get("SHA1")
            size = entry.get("Size")
            if not isinstance(package_id, str) or not isinstance(sha1, str) or not isinstance(size, int) or size <= 0:
                continue

            item: dict[str, Any] = {
                "PackageId": package_id,
                "Version": f"{semver[0]}.{semver[1]}.{semver[2]}",
                "Type": asset_type,
                "FileName": filename,
                "SHA1": sha1,
                "Size": size,
                "DownloadUrl": asset_urls[filename],
            }
            if isinstance(entry.get("SHA256"), str) and entry["SHA256"]:
                item["SHA256"] = entry["SHA256"]
            if isinstance(entry.get("NotesMarkdown"), str) and entry["NotesMarkdown"]:
                item["NotesMarkdown"] = entry["NotesMarkdown"]
            if isinstance(entry.get("NotesHTML"), str) and entry["NotesHTML"]:
                item["NotesHTML"] = entry["NotesHTML"]

            key = (semver, asset_type, filename)
            merged[key] = item

    # Sort descending by semver, with Full before Delta for the same version.
    ordered_assets = [
        item
        for _, item in sorted(
            merged.items(),
            key=lambda pair: (pair[0][0], 1 if pair[0][1] == "Full" else 0, pair[0][2]),
            reverse=True,
        )
    ]
    return {"Assets": ordered_assets}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--releases", required=True, type=Path, help="Path to GitHub Releases JSON array")
    parser.add_argument("--input-dir", required=True, type=Path, help="Directory containing <tag>.json Velopack manifests")
    parser.add_argument("--output", required=True, type=Path, help="Destination releases.win.json path")
    args = parser.parse_args()

    releases = json.loads(args.releases.read_text(encoding="utf-8"))
    if not isinstance(releases, list):
        raise ValueError(f"{args.releases}: expected a JSON array of releases")

    feed = merge_feeds(releases, args.input_dir)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(feed, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
