"""Catch forbidden dependencies in the shared domain and native feature folders."""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOMAIN = ROOT / "shared/src/commonMain/kotlin/com/hashem/tilawa/domain"
APP_ROOTS = (
    ROOT / "macosApp/Sources/TilawaMac",
    ROOT / "iosApp/iosApp",
    ROOT / "androidApp/src/main/java/com/hashem/tilawa",
    ROOT / "windowsApp",
    ROOT / "linuxApp",
)
# Screens and the reusable rows and cards they share. Kotlin packages are lowercase.
PRESENTATION = tuple(root / folder for root in APP_ROOTS for folder in ("Features", "features", "Components", "components"))
# Windows retired its static Services registry; keep every file off a global lookup.
WINDOWS_APP = ROOT / "windowsApp"
OUTER_IMPORT = re.compile(
    r"^\s*import\s+(?:com\.hashem\.tilawa\.(?:api|application|data)|io\.ktor|kotlinx\.io|platform|android)\."
)
LIBRARY_CONSTRUCTION = re.compile(r"\bQuranLibrary\s*\(")
SERVICE_LOOKUP = re.compile(r"(?<![.\w])Services\s*\.")


def violations():
    for path in DOMAIN.rglob("*.kt"):
        for number, line in enumerate(path.read_text().splitlines(), 1):
            if OUTER_IMPORT.search(line):
                yield path, number, "Keep data, application and platform imports out of the domain."

    for folder in PRESENTATION:
        for path in folder.rglob("*"):
            if path.suffix not in {".swift", ".cs", ".kt"}:
                continue
            for number, line in enumerate(path.read_text().splitlines(), 1):
                if LIBRARY_CONSTRUCTION.search(line.partition("//")[0]):
                    yield path, number, "Construct QuranLibrary once at app startup."

    for path in WINDOWS_APP.rglob("*.cs"):
        if {"bin", "obj"} & set(path.relative_to(WINDOWS_APP).parts):
            continue
        for number, line in enumerate(path.read_text().splitlines(), 1):
            if SERVICE_LOOKUP.search(line.partition("//")[0]):
                yield path, number, "Pass dependencies in; there is no global service registry."


if __name__ == "__main__":
    errors = list(violations())
    for path, number, message in errors:
        print(f"{path.relative_to(ROOT)}:{number}: {message}", file=sys.stderr)
    if errors:
        sys.exit(1)
    print("Shared domain and native feature dependency checks passed.")
