"""Validate Tilawa brand tokens against macOS source of truth and emit platform outputs."""
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOKENS_PATH = ROOT / "design/tokens.json"
THEME_SWIFT = ROOT / "Tilawa/macosApp/Sources/TilawaMac/DesignSystem/Theme.swift"
MACOS_HOME = ROOT / "design/macOS/Home.dc.html"

OUT_CSS = ROOT / "design/tokens.css"
OUT_XAML = ROOT / "design/windows/TilawaTokens.xaml"
OUT_GTK_CSS = ROOT / "design/linux/tilawa-tokens.css"


def hex_to_rgb(h: str) -> tuple[int, int, int]:
    h = h.lstrip("#")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


def rel_luminance(h: str) -> float:
    def lin(c: int) -> float:
        s = c / 255.0
        return s / 12.92 if s <= 0.04045 else ((s + 0.055) / 1.055) ** 2.4

    r, g, b = hex_to_rgb(h)
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)


def contrast_ratio(fg: str, bg: str) -> float:
    l1, l2 = rel_luminance(fg), rel_luminance(bg)
    hi, lo = max(l1, l2), min(l1, l2)
    return (hi + 0.05) / (lo + 0.05)


def verify_against_macos(tokens: dict) -> None:
    swift = THEME_SWIFT.read_text()
    home = MACOS_HOME.read_text()
    brand = tokens["brand"]

    def swift_pair(name: str) -> tuple[str, str]:
        m = re.search(rf"let {name}\s*=\s*Color\(light:\s*0x([0-9A-Fa-f]{{6}}),\s*dark:\s*0x([0-9A-Fa-f]{{6}})\)", swift)
        assert m, f"Missing {name} in Theme.swift"
        return f"#{m.group(1).upper()}", f"#{m.group(2).upper()}"

    for key, swift_name in [
        ("mushafSurface", "mushafSurface"),
        ("ornamentSurface", "ornamentSurface"),
        ("ornamentBorder", "ornamentBorder"),
    ]:
        sl, sd = swift_pair(swift_name)
        assert brand["surfaces"][key]["light"].upper() == sl, f"{key}.light mismatch vs Theme.swift"
        assert brand["surfaces"][key]["dark"].upper() == sd, f"{key}.dark mismatch vs Theme.swift"

    for name, swift_name in [("green", "greenColor"), ("gold", "goldColor")]:
        sl, sd = swift_pair(swift_name)
        assert brand["accents"][name]["light"].upper() == sl, f"{name}.light mismatch vs Theme.swift"
        assert brand["accents"][name]["dark"].upper() == sd, f"{name}.dark mismatch vs Theme.swift"
        assert sl in home.upper() and sd in home.upper(), f"{name} missing from Home.dc.html"

    swift_tiles = re.findall(
        r"\(Color\(light:\s*0x([0-9A-Fa-f]{6}),\s*dark:\s*0x([0-9A-Fa-f]{6})\),\s*Color\(light:\s*0x([0-9A-Fa-f]{6}),\s*dark:\s*0x([0-9A-Fa-f]{6})\)\)",
        swift,
    )
    assert len(swift_tiles) == 6, f"Expected 6 tiles in Theme.swift, got {len(swift_tiles)}"
    for i, (lbg, dbg, link, dink) in enumerate(swift_tiles):
        t = brand["reciterTiles"][i]
        assert t["lightBg"].upper() == f"#{lbg.upper()}"
        assert t["darkBg"].upper() == f"#{dbg.upper()}"
        assert t["lightInk"].upper() == f"#{link.upper()}"
        assert t["darkInk"].upper() == f"#{dink.upper()}"

    # WCAG checks: large 60px tiles >= 3.5, solid buttons >= 4.0 (all non-gold >= 4.5).
    for i, t in enumerate(brand["reciterTiles"]):
        assert contrast_ratio(t["lightInk"], t["lightBg"]) >= 3.5, f"Tile {i} light contrast too low"
        assert contrast_ratio(t["darkInk"], t["darkBg"]) >= 3.5, f"Tile {i} dark contrast too low"
    for name, acc in brand["accents"].items():
        assert contrast_ratio(acc["onLight"], acc["light"]) >= 4.0, f"Accent {name} light contrast too low"
        assert contrast_ratio(acc["onDark"], acc["dark"]) >= 4.5, f"Accent {name} dark contrast too low"


def generate_shared_css(tokens: dict) -> str:
    b = tokens["brand"]
    s = b["surfaces"]
    lines = [
        "/* Generated from design/tokens.json by Tilawa/scripts/generate_tokens.py — do not hand-edit. */",
        ":root {",
        f"  --tilawa-font-quran: '{b['typography']['quranFontPrimary']}', 'Scheherazade New', 'Noto Naskh Arabic', serif;",
        f"  --tilawa-accent-green-light: {b['accents']['green']['light']};",
        f"  --tilawa-accent-green-dark: {b['accents']['green']['dark']};",
        f"  --tilawa-accent-gold-light: {b['accents']['gold']['light']};",
        f"  --tilawa-accent-gold-dark: {b['accents']['gold']['dark']};",
        f"  --tilawa-mushaf-bg: {s['mushafSurface']['light']};",
        f"  --tilawa-mushaf-ink: {s['mushafInk']['light']};",
        f"  --tilawa-ornament-bg: {s['ornamentSurface']['light']};",
        f"  --tilawa-ornament-border: {s['ornamentBorder']['light']};",
        f"  --tilawa-ornament-title: {s['ornamentTitle']['light']};",
        f"  --tilawa-ornament-subtitle: {s['ornamentSubtitle']['light']};",
    ]
    for i, t in enumerate(b["reciterTiles"]):
        lines.append(f"  --tilawa-tile-{i}-bg: {t['lightBg']};")
        lines.append(f"  --tilawa-tile-{i}-ink: {t['lightInk']};")
    lines.append("}")
    lines.append("")

    lines.append('[data-theme="dark"] {')
    lines.extend([
        f"  --tilawa-mushaf-bg: {s['mushafSurface']['dark']};",
        f"  --tilawa-mushaf-ink: {s['mushafInk']['dark']};",
        f"  --tilawa-ornament-bg: {s['ornamentSurface']['dark']};",
        f"  --tilawa-ornament-border: {s['ornamentBorder']['dark']};",
        f"  --tilawa-ornament-title: {s['ornamentTitle']['dark']};",
        f"  --tilawa-ornament-subtitle: {s['ornamentSubtitle']['dark']};",
    ])
    for i, t in enumerate(b["reciterTiles"]):
        lines.append(f"  --tilawa-tile-{i}-bg: {t['darkBg']};")
        lines.append(f"  --tilawa-tile-{i}-ink: {t['darkInk']};")
    lines.append("}")
    lines.append("")

    for plat_name, plat in tokens["platforms"].items():
        lines.append(f'[data-platform="{plat_name}"] {{')
        lines.append(f"  --tilawa-ui-font: {plat['fontFamily']};")
        lines.append(f"  --tilawa-radius-control: {plat['radii']['control']}px;")
        lines.append(f"  --tilawa-radius-card: {plat['radii']['card']}px;")
        lines.append(f"  --tilawa-radius-window: {plat['radii']['window']}px;")
        lines.append(f"  --tilawa-player-height: {plat['metrics']['playerBarHeight']}px;")
        lines.append("}")
        for mode in ("light", "dark"):
            sys_acc = plat["systemAccent"]
            acc = sys_acc["dark"] if mode == "dark" else sys_acc["light"]
            on_acc = sys_acc["onDark"] if mode == "dark" else sys_acc["onLight"]
            lines.append(f'[data-platform="{plat_name}"][data-theme="{mode}"] {{')
            lines.append(f"  --tilawa-accent: {acc};")
            lines.append(f"  --tilawa-on-accent: {on_acc};")
            for k, v in plat[mode].items():
                css_k = re.sub(r"([A-Z])", lambda m: "-" + m.group(1).lower(), k)
                lines.append(f"  --tilawa-{css_k}: {v};")
            lines.append("}")
        lines.append("")

    for acc_name in ("green", "gold"):
        acc = b["accents"][acc_name]
        for mode in ("light", "dark"):
            val = acc[mode]
            on_val = acc["onDark"] if mode == "dark" else acc["onLight"]
            lines.append(f'[data-theme="{mode}"][data-accent="{acc_name}"] {{')
            lines.append(f"  --tilawa-accent: {val};")
            lines.append(f"  --tilawa-on-accent: {on_val};")
            lines.append("}")
    return "\n".join(lines) + "\n"


def generate_winui_xaml(tokens: dict) -> str:
    b = tokens["brand"]
    s = b["surfaces"]

    def dict_entries(mode: str) -> list[str]:
        rows = [
            ("TilawaAccentGreenColor", b["accents"]["green"][mode]),
            ("TilawaAccentGreenForegroundColor", b["accents"]["green"]["onDark" if mode == "dark" else "onLight"]),
            ("TilawaAccentGoldColor", b["accents"]["gold"][mode]),
            ("TilawaAccentGoldForegroundColor", b["accents"]["gold"]["onDark" if mode == "dark" else "onLight"]),
            ("TilawaMushafSurfaceColor", s["mushafSurface"][mode]),
            ("TilawaMushafInkColor", s["mushafInk"][mode]),
            ("TilawaOrnamentSurfaceColor", s["ornamentSurface"][mode]),
            ("TilawaOrnamentBorderColor", s["ornamentBorder"][mode]),
            ("TilawaOrnamentTitleColor", s["ornamentTitle"][mode]),
            ("TilawaOrnamentSubtitleColor", s["ornamentSubtitle"][mode]),
        ]
        bg_k, ink_k = ("darkBg", "darkInk") if mode == "dark" else ("lightBg", "lightInk")
        for i, t in enumerate(b["reciterTiles"]):
            rows.append((f"TilawaTile{i}BackgroundColor", t[bg_k]))
            rows.append((f"TilawaTile{i}InkColor", t[ink_k]))

        out = []
        for cname, hex_val in rows:
            bname = cname.removesuffix("Color") + "Brush"
            out.append(f'            <Color x:Key="{cname}">{hex_val.upper()}</Color>')
            out.append(f'            <SolidColorBrush x:Key="{bname}" Color="{{StaticResource {cname}}}" />')
        return out

    hc_rows = [
        ("TilawaAccentGreen", "SystemColorHighlightColor"),
        ("TilawaAccentGreenForeground", "SystemColorHighlightTextColor"),
        ("TilawaAccentGold", "SystemColorHighlightColor"),
        ("TilawaAccentGoldForeground", "SystemColorHighlightTextColor"),
        ("TilawaMushafSurface", "SystemColorWindowColor"),
        ("TilawaMushafInk", "SystemColorWindowTextColor"),
        ("TilawaOrnamentSurface", "SystemColorWindowColor"),
        ("TilawaOrnamentBorder", "SystemColorWindowTextColor"),
        ("TilawaOrnamentTitle", "SystemColorWindowTextColor"),
        ("TilawaOrnamentSubtitle", "SystemColorWindowTextColor"),
    ]
    for i in range(6):
        hc_rows.append((f"TilawaTile{i}Background", "SystemColorWindowColor"))
        hc_rows.append((f"TilawaTile{i}Ink", "SystemColorWindowTextColor"))

    hc_out = []
    for base, sys_color in hc_rows:
        hc_out.append(f'            <SolidColorBrush x:Key="{base}Brush" Color="{{ThemeResource {sys_color}}}" />')

    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        '<!-- Generated from design/tokens.json by Tilawa/scripts/generate_tokens.py — do not hand-edit. -->',
        '<ResourceDictionary',
        '    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
        '    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
        '    <ResourceDictionary.ThemeDictionaries>',
        '        <ResourceDictionary x:Key="Light">',
        *dict_entries("light"),
        '        </ResourceDictionary>',
        '        <ResourceDictionary x:Key="Dark">',
        *dict_entries("dark"),
        '        </ResourceDictionary>',
        '        <ResourceDictionary x:Key="HighContrast">',
        *hc_out,
        '        </ResourceDictionary>',
        '    </ResourceDictionary.ThemeDictionaries>',
        '',
        '    <!-- Shared domain geometry & typography tokens -->',
        f'    <x:String x:Key="TilawaQuranFontFamily">{b["typography"]["quranFontPrimary"]}</x:String>',
        '    <CornerRadius x:Key="TilawaControlCornerRadius">4</CornerRadius>',
        '    <CornerRadius x:Key="TilawaCardCornerRadius">8</CornerRadius>',
        f'    <x:Double x:Key="TilawaPlayerBarHeight">{tokens["platforms"]["windows"]["metrics"]["playerBarHeight"]}</x:Double>',
        '</ResourceDictionary>',
    ]
    return "\n".join(lines) + "\n"


def generate_gtk_css(tokens: dict) -> str:
    b = tokens["brand"]
    s = b["surfaces"]
    lines = [
        "/* Generated from design/tokens.json by Tilawa/scripts/generate_tokens.py — do not hand-edit. */",
        "/* Uses standard libadwaita CSS variables (--window-bg-color, --card-bg-color, etc.) for OS chrome. */",
        "",
        ":root {",
        f"  --tilawa-accent-green: {b['accents']['green']['light']};",
        f"  --tilawa-accent-green-fg: {b['accents']['green']['onLight']};",
        f"  --tilawa-accent-gold: {b['accents']['gold']['light']};",
        f"  --tilawa-accent-gold-fg: {b['accents']['gold']['onLight']};",
        f"  --tilawa-mushaf-bg: {s['mushafSurface']['light']};",
        f"  --tilawa-mushaf-ink: {s['mushafInk']['light']};",
        f"  --tilawa-ornament-bg: {s['ornamentSurface']['light']};",
        f"  --tilawa-ornament-border: {s['ornamentBorder']['light']};",
        f"  --tilawa-ornament-title: {s['ornamentTitle']['light']};",
        f"  --tilawa-ornament-subtitle: {s['ornamentSubtitle']['light']};",
    ]
    for i, t in enumerate(b["reciterTiles"]):
        lines.append(f"  --tilawa-tile-{i}-bg: {t['lightBg']};")
        lines.append(f"  --tilawa-tile-{i}-ink: {t['lightInk']};")
    lines.append("}")
    lines.append("")
    lines.append("@media (prefers-color-scheme: dark) {")
    lines.append("  :root {")
    lines.extend([
        f"    --tilawa-accent-green: {b['accents']['green']['dark']};",
        f"    --tilawa-accent-green-fg: {b['accents']['green']['onDark']};",
        f"    --tilawa-accent-gold: {b['accents']['gold']['dark']};",
        f"    --tilawa-accent-gold-fg: {b['accents']['gold']['onDark']};",
        f"    --tilawa-mushaf-bg: {s['mushafSurface']['dark']};",
        f"    --tilawa-mushaf-ink: {s['mushafInk']['dark']};",
        f"    --tilawa-ornament-bg: {s['ornamentSurface']['dark']};",
        f"    --tilawa-ornament-border: {s['ornamentBorder']['dark']};",
        f"    --tilawa-ornament-title: {s['ornamentTitle']['dark']};",
        f"    --tilawa-ornament-subtitle: {s['ornamentSubtitle']['dark']};",
    ])
    for i, t in enumerate(b["reciterTiles"]):
        lines.append(f"    --tilawa-tile-{i}-bg: {t['darkBg']};")
        lines.append(f"    --tilawa-tile-{i}-ink: {t['darkInk']};")
    lines.append("  }")
    lines.append("}")
    lines.append("")
    lines.extend([
        "/* Tilawa accent overrides applied on Adw.ApplicationWindow */",
        "window.tilawa-accent-green {",
        "  --accent-bg-color: var(--tilawa-accent-green);",
        "  --accent-color: var(--tilawa-accent-green);",
        "  --accent-fg-color: var(--tilawa-accent-green-fg);",
        "}",
        "window.tilawa-accent-gold {",
        "  --accent-bg-color: var(--tilawa-accent-gold);",
        "  --accent-color: var(--tilawa-accent-gold);",
        "  --accent-fg-color: var(--tilawa-accent-gold-fg);",
        "}",
        "",
        "/* Tilawa domain widgets */",
        ".tilawa-mushaf-tile {",
        "  background-color: var(--tilawa-mushaf-bg);",
        "  color: var(--tilawa-ornament-border);",
        "  border: 1px solid alpha(currentColor, 0.14);",
        "  border-radius: 8px;",
        "}",
        ".tilawa-ornament-tile {",
        "  background-color: var(--tilawa-ornament-bg);",
        "  color: var(--tilawa-ornament-border);",
        "  border: 1px solid alpha(var(--tilawa-ornament-border), 0.25);",
        "  border-radius: 12px;",
        "}",
        ".tilawa-player-bar {",
        "  background-color: var(--headerbar-bg-color);",
        "  border-top: 1px solid var(--border-color);",
        "  min-height: 84px;",
        "}",
        ".tilawa-ayah-pill {",
        "  background-color: alpha(var(--accent-bg-color), 0.14);",
        "  color: var(--accent-color);",
        "  border-radius: 999px;",
        "  padding: 4px 10px;",
        "  font-weight: 600;",
        "  font-size: 11px;",
        "}",
        ".tilawa-sync-tag {",
        "  background-color: alpha(var(--accent-bg-color), 0.14);",
        "  color: var(--accent-color);",
        "  border-radius: 4px;",
        "  padding: 2px 6px;",
        "  font-weight: 600;",
        "  font-size: 10px;",
        "}",
    ])
    for i in range(6):
        lines.extend([
            f".tilawa-tile-{i} {{",
            f"  background-color: var(--tilawa-tile-{i}-bg);",
            f"  color: var(--tilawa-tile-{i}-ink);",
            "}",
        ])
    return "\n".join(lines) + "\n"


def self_check(css_text: str, xaml_text: str, gtk_css_text: str) -> None:
    root_el = ET.fromstring(xaml_text)
    ns = {"x": "http://schemas.microsoft.com/winfx/2006/xaml"}
    keys = {el.attrib.get("{http://schemas.microsoft.com/winfx/2006/xaml}Key") for el in root_el.iter()}
    assert {"Light", "Dark", "HighContrast"}.issubset(keys), "Missing WinUI ThemeDictionaries"
    for name, txt in [("tokens.css", css_text), ("tilawa-tokens.css", gtk_css_text)]:
        assert txt.count("{") == txt.count("}"), f"Unbalanced braces in {name}"


def main() -> None:
    tokens = json.loads(TOKENS_PATH.read_text())
    verify_against_macos(tokens)

    css_text = generate_shared_css(tokens)
    xaml_text = generate_winui_xaml(tokens)
    gtk_css_text = generate_gtk_css(tokens)
    self_check(css_text, xaml_text, gtk_css_text)

    OUT_CSS.parent.mkdir(parents=True, exist_ok=True)
    OUT_XAML.parent.mkdir(parents=True, exist_ok=True)
    OUT_GTK_CSS.parent.mkdir(parents=True, exist_ok=True)

    OUT_CSS.write_text(css_text)
    OUT_XAML.write_text(xaml_text)
    OUT_GTK_CSS.write_text(gtk_css_text)
    print("Tokens validated against macOS Theme.swift/Home.dc.html and generated: design/tokens.css, design/windows/TilawaTokens.xaml, design/linux/tilawa-tokens.css.")


if __name__ == "__main__":
    main()
