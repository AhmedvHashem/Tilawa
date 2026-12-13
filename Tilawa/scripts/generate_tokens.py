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
# AdwApplication loads these names from its resource base path and follows Adw.StyleManager,
# so the in-app Appearance choice and the system high-contrast setting both apply.
OUT_GTK_DIR = ROOT / "design/linux"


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
    swift = THEME_SWIFT.read_text(encoding="utf-8")
    home = MACOS_HOME.read_text(encoding="utf-8")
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

    for mode, foreground in zip(("light", "dark"), swift_pair("labelSecondary")):
        palette = tokens["platforms"]["macos"][mode]
        assert foreground == palette["labelSecondary"], f"Secondary label mismatch in {mode}"
        for background in ("content", "cardFallback", "playerFallback"):
            assert contrast_ratio(foreground, palette[background]) >= 4.5, f"Low contrast on {mode} {background}"

    for name, swift_name in [("green", "greenColor"), ("gold", "goldColor")]:
        sl, sd = swift_pair(swift_name)
        assert brand["accents"][name]["light"].upper() == sl, f"{name}.light mismatch vs Theme.swift"
        assert brand["accents"][name]["dark"].upper() == sd, f"{name}.dark mismatch vs Theme.swift"
        assert sl in home.upper() and sd in home.upper(), f"{name} missing from Home.dc.html"

    assert 'reciterArtworkFont' in swift, "Missing reciterArtworkFont in Theme.swift"
    assert 'surahNameFont' in swift, "Missing surahNameFont in Theme.swift"

    # WCAG checks: solid buttons >= 4.0 (all non-gold >= 4.5).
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
        f"  --tilawa-font-reciter: '{b['typography']['reciterArtworkFont']}', '{b['typography']['quranFontPrimary']}', 'Noto Naskh Arabic', serif;",
        f"  --tilawa-font-surah: '{b['typography']['surahNameFont']}', '{b['typography']['quranFontPrimary']}', 'Noto Naskh Arabic', serif;",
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
    win = tokens["platforms"]["windows"]
    tints = win["accentTints"]

    def tint_entries(mode: str) -> list[str]:
        # Fluent fills accents with Dark1 (light theme) and Light2 (dark theme). Writing Green or Gold into
        # those SystemAccentColor* keys at startup re-tints every Fluent control and these brushes together.
        shade = "SystemAccentColorLight2" if mode == "dark" else "SystemAccentColorDark1"
        return [
            f'            <SolidColorBrush x:Key="TilawaAccent{name.title()}Brush" Color="{{ThemeResource {shade}}}" Opacity="{alphas[mode]}" />'
            for name, alphas in tints.items()
        ]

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
        out = []
        for cname, hex_val in rows:
            bname = cname.removesuffix("Color") + "Brush"
            out.append(f'            <Color x:Key="{cname}">{hex_val.upper()}</Color>')
            out.append(f'            <SolidColorBrush x:Key="{bname}" Color="{{StaticResource {cname}}}" />')
        return out + tint_entries(mode)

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

    # Contrast themes keep the same *Color and *Brush keys as Light and Dark, mapped to system colors.
    hc_out = []
    for base, sys_color in hc_rows:
        hc_out.append(f'            <StaticResource x:Key="{base}Color" ResourceKey="{sys_color}" />')
        hc_out.append(f'            <SolidColorBrush x:Key="{base}Brush" Color="{{ThemeResource {sys_color}}}" />')
    hc_tint = {"soft": "SystemColorWindowColor", "wash": "SystemColorWindowColor", "border": "SystemColorHighlightColor"}
    for name in tints:
        hc_out.append(f'            <SolidColorBrush x:Key="TilawaAccent{name.title()}Brush" Color="{{ThemeResource {hc_tint[name]}}}" />')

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
        f'    <CornerRadius x:Key="TilawaControlCornerRadius">{win["radii"]["control"]}</CornerRadius>',
        f'    <CornerRadius x:Key="TilawaCardCornerRadius">{win["radii"]["card"]}</CornerRadius>',
        f'    <x:Double x:Key="TilawaPlayerBarHeight">{win["metrics"]["playerBarHeight"]}</x:Double>',
        '</ResourceDictionary>',
    ]
    return "\n".join(lines) + "\n"


def gtk_vars(b: dict, mode: str, indent: str = "  ") -> list[str]:
    s = b["surfaces"]
    on = "onDark" if mode == "dark" else "onLight"
    rows = [
        ("accent-green", b["accents"]["green"][mode]),
        ("accent-green-fg", b["accents"]["green"][on]),
        ("accent-gold", b["accents"]["gold"][mode]),
        ("accent-gold-fg", b["accents"]["gold"][on]),
        ("mushaf-bg", s["mushafSurface"][mode]),
        ("mushaf-ink", s["mushafInk"][mode]),
        ("ornament-bg", s["ornamentSurface"][mode]),
        ("ornament-border", s["ornamentBorder"][mode]),
        ("ornament-title", s["ornamentTitle"][mode]),
        ("ornament-subtitle", s["ornamentSubtitle"][mode]),
    ]
    return [f"{indent}--tilawa-{k}: {v};" for k, v in rows]


GTK_HEADER = "/* Generated from design/tokens.json by Tilawa/scripts/generate_tokens.py — do not hand-edit. */"


def generate_gtk_css(tokens: dict) -> str:
    """Generate the application stylesheet for GTK 4.20 and later."""
    b = tokens["brand"]
    player_h = tokens["platforms"]["linux"]["metrics"]["playerBarHeight"]
    base = [
        GTK_HEADER,
        "/* Always loaded. Uses libadwaita variables (--window-bg-color, --accent-bg-color, …) for OS chrome. */",
        "",
        ":root {",
        *gtk_vars(b, "light"),
        "}",
        "",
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
        f"  min-height: {player_h}px;",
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
        "/* The row of the surah in the player: edition, queue, history and collection lists. */",
        "row.tilawa-now-playing {",
        "  background-color: alpha(var(--accent-bg-color), 0.08);",
        "}",
        "/* Reciter artwork tiles: obsidian base, accent-tinted radial glow, gold-leaf calligraphy. */",
        ".tilawa-reciter-tile {",
        "  background-color: #121214;",
        "  background-image: radial-gradient(circle at center, alpha(var(--accent-bg-color), 0.16) 0%, alpha(var(--accent-bg-color), 0.03) 72%, transparent 100%);",
        "  color: #E2C88E;",
        "  border: 1px solid alpha(var(--accent-bg-color), 0.28);",
        "}",
        "",
        "@media (prefers-color-scheme: dark) {",
        "  :root {",
        *gtk_vars(b, "dark", indent="    "),
        "  }",
        "}",
        "",
        "@media (prefers-contrast: more) {",
        "  .tilawa-reciter-tile {",
        "    background-color: var(--window-bg-color);",
        "    background-image: none;",
        "    color: var(--window-fg-color);",
        "    border: 1px solid currentColor;",
        "  }",
        "  .tilawa-mushaf-tile, .tilawa-ornament-tile {",
        "    border: 1px solid currentColor;",
        "  }",
        "  .tilawa-ayah-pill, .tilawa-sync-tag {",
        "    background-color: transparent;",
        "    border: 1px solid currentColor;",
        "  }",
        "  row.tilawa-now-playing {",
        "    box-shadow: inset 3px 0 var(--accent-color);",
        "  }",
        "}",
    ]
    return "\n".join(base) + "\n"


def self_check(css_text: str, xaml_text: str, gtk: str) -> None:
    root_el = ET.fromstring(xaml_text)
    key_attr = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
    themes = {
        d.attrib[key_attr]: {child.attrib.get(key_attr) for child in d}
        for d in root_el.iter("{http://schemas.microsoft.com/winfx/2006/xaml/presentation}ResourceDictionary")
        if d.attrib.get(key_attr) in ("Light", "Dark", "HighContrast")
    }
    assert set(themes) == {"Light", "Dark", "HighContrast"}, "Missing WinUI ThemeDictionaries"
    assert themes["Light"] == themes["Dark"] == themes["HighContrast"], (
        f"ThemeDictionaries define different keys: {themes['Light'] ^ themes['HighContrast'] or themes['Light'] ^ themes['Dark']}"
    )
    for name, txt in [("tokens.css", css_text), ("style.css", gtk)]:
        assert txt.count("{") == txt.count("}"), f"Unbalanced braces in {name}"
    assert "@media (prefers-color-scheme: dark)" in gtk
    assert "@media (prefers-contrast: more)" in gtk


def write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")


def main() -> None:
    tokens = json.loads(TOKENS_PATH.read_text(encoding="utf-8"))
    verify_against_macos(tokens)

    css_text = generate_shared_css(tokens)
    xaml_text = generate_winui_xaml(tokens)
    gtk = generate_gtk_css(tokens)
    self_check(css_text, xaml_text, gtk)

    write(OUT_CSS, css_text)
    write(OUT_XAML, xaml_text)
    write(OUT_GTK_DIR / "style.css", gtk)
    outputs = [OUT_CSS, OUT_XAML, OUT_GTK_DIR / "style.css"]
    print("Tokens validated against macOS Theme.swift/Home.dc.html and generated: " + ", ".join(str(p.relative_to(ROOT).as_posix()) for p in outputs) + ".")


if __name__ == "__main__":
    main()
