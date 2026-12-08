#!/usr/bin/env python3
"""Derive Tilawa's reciter-lettering font from Aref Ruqaa Ink.

Aref Ruqaa Ink paints each stroke with a red (and a few blue) ink gradient. Tilawa
draws reciter names in the app accent instead, so every palette colour becomes the
text foreground colour at its original opacity: strokes stay full-strength and
fade to half-strength exactly as the ink does, in whatever colour the text has.

  uv run --with fonttools python3 Tilawa/scripts/build_reciter_font.py ArefRuqaaInk-Regular.ttf

Writes design/fonts/TilawaRuqaaInk-Regular.ttf. The source is the unmodified upstream
file from https://github.com/google/fonts/tree/main/ofl/arefruqaaink (SIL OFL 1.1).
"""
import re
import sys
from pathlib import Path

from fontTools.ttLib import TTFont
from fontTools.ttLib.reorderGlyphs import reorderGlyphs
from fontTools.ttLib.tables._g_l_y_f import Glyph

FAMILY = "Tilawa Ruqaa Ink"
POSTSCRIPT = "TilawaRuqaaInk-Regular"
FOREGROUND = 0xFFFF
ROOT = Path(__file__).resolve().parents[2]


def ensure_empty_gid1(font: TTFont) -> None:
    """Keep GID 1 empty for Windows DirectWrite's color-font placeholder slot.

    DirectWrite's TranslateColorGlyphRun emits GID 1 as a blank spacing placeholder
    in the non-color TrueType layer whenever a color run also contains a non-color
    glyph such as U+0020 space. Upstream Aref Ruqaa Ink places uni0623 (أ) at GID 1,
    which caused DirectWrite to stamp أ over every letter of multi-word names.
    Moving that glyph to the end keeps every SVG glyph ID (2..N-1) unchanged.
    """
    for tag in list(font.keys()):
        _ = font[tag]
    for name in font.getGlyphOrder():
        _ = font["glyf"][name]

    order = list(font.getGlyphOrder())
    gid1 = order[1]
    if font["glyf"][gid1].numberOfContours == 0:
        return
    assert not any(d.startGlyphID <= 1 <= d.endGlyphID for d in font["SVG "].docList), (
        f"Unexpected SVG entry covering GID 1 ({gid1})"
    )

    with_null = order + [".null"]
    font.setGlyphOrder(with_null)
    font["glyf"][".null"] = Glyph()
    font["hmtx"][".null"] = (0, 0)
    font["maxp"].numGlyphs = len(with_null)

    reordered = list(with_null)
    reordered[1], reordered[-1] = reordered[-1], reordered[1]
    reorderGlyphs(font, reordered)


def main(source: str) -> None:
    font = TTFont(source)
    ensure_empty_gid1(font)
    palette = font["CPAL"].palettes[0]

    def walk(table):
        for sub in table.iterSubTables():
            stop = sub.value
            if sub.name == "ColorStop":
                stop.Alpha *= palette[stop.PaletteIndex].alpha / 255
                stop.PaletteIndex = FOREGROUND
            else:
                walk(stop)

    walk(font["COLR"].table)

    # OpenType-SVG glyphs (used by Core Text) follow the same rule through currentColor.
    inks = {f"#{c.red:02X}{c.green:02X}{c.blue:02X}": c.alpha / 255 for c in palette}
    for doc in font["SVG "].docList:
        doc.data = re.sub(r'="(#[0-9A-F]{6})"', lambda m: '="currentColor"' if m[1] in inks else m[0], doc.data)

    names = font["name"]
    for record in list(names.names):
        if record.nameID in (1, 4, 16, 21):
            names.setName(FAMILY if record.nameID != 4 else f"{FAMILY} Regular", record.nameID,
                          record.platformID, record.platEncID, record.langID)
        elif record.nameID in (3, 6, 20):
            names.setName(POSTSCRIPT, record.nameID, record.platformID, record.platEncID, record.langID)
    # Modified Version notice, as the SIL OFL asks of derivatives.
    for record in names.names:
        if record.nameID == 0:
            names.setName(f"{record.toUnicode()} Modified for Tilawa: palette colours follow the text colour.",
                          0, record.platformID, record.platEncID, record.langID)

    out = ROOT / "design" / "fonts" / f"{POSTSCRIPT}.ttf"
    out.parent.mkdir(parents=True, exist_ok=True)
    font.save(out)
    print(out.relative_to(ROOT))


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "ArefRuqaaInk-Regular.ttf")
