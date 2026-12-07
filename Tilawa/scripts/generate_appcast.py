#!/usr/bin/env python3
"""Generate a Sparkle 2 appcast.xml from per-release .sparkle.json metadata files."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
from typing import Any
from xml.etree import ElementTree as ET

SPARKLE_NS = "http://www.andymatuschak.org/xml-namespaces/sparkle"
DC_NS = "http://purl.org/dc/elements/1.1/"

REQUIRED_STRINGS = (
    "tag",
    "version",
    "shortVersion",
    "minimumSystemVersion",
    "pubDate",
    "downloadUrl",
    "edSignature",
)


def sparkle(tag: str) -> str:
    return f"{{{SPARKLE_NS}}}{tag}"


def parse_semver(value: str) -> tuple[int, ...]:
    parts: list[int] = []
    for segment in value.split("."):
        try:
            parts.append(int(segment))
        except ValueError:
            parts.append(0)
    return tuple(parts)


def sort_key(entry: dict[str, Any]) -> tuple[int, tuple[int, ...], str]:
    raw_version = str(entry["version"])
    numeric_build = int(raw_version) if raw_version.isdigit() else 0
    return (numeric_build, parse_semver(str(entry["shortVersion"])), raw_version)


def load_entries(input_dir: Path) -> list[dict[str, Any]]:
    entries: list[dict[str, Any]] = []
    for path in sorted(input_dir.glob("*.sparkle.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(data, dict):
            raise ValueError(f"{path}: expected a JSON object")
        for key in REQUIRED_STRINGS:
            value = data.get(key)
            if not isinstance(value, str) or not value.strip():
                raise ValueError(f"{path}: missing or empty '{key}'")
        if not data["downloadUrl"].startswith("https://"):
            raise ValueError(f"{path}: downloadUrl must use https://")
        length = data.get("length")
        if not isinstance(length, int) or length <= 0:
            raise ValueError(f"{path}: length must be a positive integer")
        entries.append(data)

    entries.sort(key=sort_key, reverse=True)
    seen_versions: set[str] = set()
    unique: list[dict[str, Any]] = []
    for entry in entries:
        ver = str(entry["version"])
        if ver in seen_versions:
            continue
        seen_versions.add(ver)
        unique.append(entry)
    return unique


def build_appcast(entries: list[dict[str, Any]], repo: str) -> ET.ElementTree:
    ET.register_namespace("sparkle", SPARKLE_NS)
    ET.register_namespace("dc", DC_NS)

    rss = ET.Element("rss", {"version": "2.0"})
    channel = ET.SubElement(rss, "channel")
    ET.SubElement(channel, "title").text = "Tilawa"
    ET.SubElement(channel, "link").text = f"https://github.com/{repo}"
    ET.SubElement(channel, "description").text = "Updates for Tilawa on macOS."
    ET.SubElement(channel, "language").text = "en"

    for entry in entries:
        item = ET.SubElement(channel, "item")
        ET.SubElement(item, "title").text = f"Tilawa {entry['shortVersion']}"
        ET.SubElement(item, "pubDate").text = entry["pubDate"]
        ET.SubElement(item, sparkle("version")).text = str(entry["version"])
        ET.SubElement(item, sparkle("shortVersionString")).text = entry["shortVersion"]
        ET.SubElement(item, sparkle("minimumSystemVersion")).text = entry["minimumSystemVersion"]
        release_notes_url = entry.get("releaseNotesUrl")
        if isinstance(release_notes_url, str) and release_notes_url.startswith("https://"):
            ET.SubElement(item, sparkle("releaseNotesLink")).text = release_notes_url
        ET.SubElement(
            item,
            "enclosure",
            {
                "url": entry["downloadUrl"],
                "length": str(entry["length"]),
                "type": "application/octet-stream",
                sparkle("edSignature"): entry["edSignature"],
            },
        )

    tree = ET.ElementTree(rss)
    ET.indent(tree, space="  ")
    return tree


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input-dir", required=True, type=Path, help="Directory of *.sparkle.json files")
    parser.add_argument("--output", required=True, type=Path, help="Destination appcast.xml path")
    parser.add_argument("--repo", default="AhmedvHashem/Tilawa", help="GitHub repository (owner/name)")
    args = parser.parse_args()

    entries = load_entries(args.input_dir)
    tree = build_appcast(entries, args.repo)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    tree.write(args.output, encoding="utf-8", xml_declaration=True)
    with args.output.open("a", encoding="utf-8") as handle:
        handle.write("\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
