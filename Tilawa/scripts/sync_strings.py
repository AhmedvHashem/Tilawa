#!/usr/bin/env python3
"""Write Strings.resx for the Windows and Linux apps from the interface text in their code.

Each C# app passes its English interface text to L.T, L.F and L.N. The English text is
the key, as in the macOS string catalog. This script collects those keys into the app's
neutral Strings.resx, the list a translation starts from. L.N adds one entry per English
plural form, keyed "<plural>|one" and "<plural>|other".

A translation, such as Strings.ar.resx, is edited by hand and keyed the same way, with one
entry per plural form of its language ("<plural>|few"). This script removes the keys the
app no longer uses from it and reports the keys it has yet to translate.

    python3 scripts/sync_strings.py           # rewrite Strings.resx and prune translations
    python3 scripts/sync_strings.py --check   # fail when a Strings.resx is out of date
"""
import html
import re
import sys
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parent.parent
APPS = ["windowsApp", "linuxApp"]

LITERAL = r'"((?:[^"\\\n]|\\.)*)"'
SINGLE = re.compile(r"\bL\.[TF]\(\s*" + LITERAL)
PLURAL = re.compile(r"\bL\.N\([^\"]*?,\s*" + LITERAL + r"\s*,\s*" + LITERAL)
# Any L call whose text is not a plain literal, which this script cannot see.
UNREADABLE = re.compile(r"\bL\.[TF]\((?!\s*\")|\bL\.N\([^\"(]*,(?!\s*\")")

NEUTRAL = "Written by scripts/sync_strings.py from the app's L.T, L.F and L.N calls. Do not edit."
TRANSLATION = "A translation of Strings.resx, edited by hand. scripts/sync_strings.py removes unused keys."
HEADER = """<?xml version="1.0" encoding="utf-8"?>
<!-- {comment} -->
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
"""


def unescape(literal: str) -> str:
    """The text of a regular C# string literal's body."""
    simple = {"\\": "\\", '"': '"', "'": "'", "n": "\n", "t": "\t", "0": "\0"}

    def replace(match: re.Match) -> str:
        code = match.group(1)
        if code[0] == "u":
            return chr(int(code[1:], 16))
        return simple[code]

    return re.sub(r"\\(u[0-9a-fA-F]{4}|.)", replace, literal)


def collect(app: Path) -> tuple[dict[str, str], list[str]]:
    strings: dict[str, str] = {}
    problems: list[str] = []
    sources = [p for p in app.rglob("*.cs") if not {"bin", "obj", "build"} & set(p.relative_to(app).parts)]
    # Both apps compile the code they share, so its text belongs to each.
    sources += (ROOT / "desktopShared").rglob("*.cs")
    for source in sorted(sources):
        if source.name == "L.cs":  # its doc comments show example calls
            continue
        text = source.read_text(encoding="utf-8")
        for match in SINGLE.finditer(text):
            key = unescape(match.group(1))
            strings[key] = key
        for match in PLURAL.finditer(text):
            one, other = unescape(match.group(1)), unescape(match.group(2))
            strings[f"{other}|one"] = one
            strings[f"{other}|other"] = other
        for match in UNREADABLE.finditer(text):
            line = text.count("\n", 0, match.start()) + 1
            problems.append(f"{source.relative_to(ROOT)}:{line}: L call without a literal string")
    seen: dict[str, str] = {}
    for key in strings:
        # .resx names are case-insensitive: "Yesterday" and "yesterday" collide.
        if (other := seen.setdefault(key.casefold(), key)) != key:
            problems.append(f"{app.name}: \"{other}\" and \"{key}\" differ only in case; reword one")
    return strings, problems


def resx(strings: dict[str, str], comment: str = NEUTRAL) -> str:
    body = "".join(
        f'  <data name="{escape(key, {chr(34): "&quot;"})}" xml:space="preserve"><value>{escape(value)}</value></data>\n'
        for key, value in sorted(strings.items(), key=lambda item: item[0].casefold())
    )
    return HEADER.format(comment=comment) + body + "</root>\n"


def read_resx(path: Path) -> dict[str, str]:
    data = re.compile(r'<data name="([^"]*)"[^>]*>\s*<value>(.*?)</value>', re.S)
    return {html.unescape(key): html.unescape(value) for key, value in data.findall(path.read_text(encoding="utf-8"))}


def prune(translation: dict[str, str], strings: dict[str, str]) -> tuple[dict[str, str], int]:
    """The translation's entries for keys the app uses, and how many keys it lacks."""
    used = {key: value for key, value in translation.items()
            if key in strings or (key.partition("|")[2] and f"{key.partition('|')[0]}|other" in strings)}
    untranslated = sum(1 for key in strings if key not in used and not key.endswith("|one"))
    return used, untranslated


def main() -> int:
    check = "--check" in sys.argv[1:]
    failed = False
    for name in APPS:
        app = ROOT / name
        strings, problems = collect(app)
        for problem in problems:
            print(problem, file=sys.stderr)
        failed |= bool(problems)
        target = app / "Strings.resx"
        content = resx(strings)
        current = target.read_text(encoding="utf-8") if target.exists() else None
        if current == content:
            print(f"{target.relative_to(ROOT)}: {len(strings)} strings, up to date")
        elif check:
            print(f"{target.relative_to(ROOT)} is out of date; run scripts/sync_strings.py", file=sys.stderr)
            failed = True
        else:
            target.write_text(content, encoding="utf-8")
            print(f"{target.relative_to(ROOT)}: {len(strings)} strings written")
        for path in sorted(app.glob("Strings.*.resx")):
            used, untranslated = prune(read_resx(path), strings)
            content = resx(used, TRANSLATION)
            note = f", {untranslated} untranslated" if untranslated else ""
            if path.read_text(encoding="utf-8") == content:
                print(f"{path.relative_to(ROOT)}: {len(used)} entries{note}")
            elif check:
                print(f"{path.relative_to(ROOT)} has unused keys; run scripts/sync_strings.py", file=sys.stderr)
                failed = True
            else:
                path.write_text(content, encoding="utf-8")
                print(f"{path.relative_to(ROOT)}: {len(used)} entries written{note}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
