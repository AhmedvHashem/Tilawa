# Tilawa Windows — WinUI 3 / Fluent 2 Design Bundle

Native Windows 11 design system and canonical screen directions for `Tilawa/windowsApp`, mirroring `design/macOS` capabilities in Fluent 2.

## Contents

- `UI-Kit.dc.html` — WinUI 3 / Fluent 2 UI kit: Mica & Acrylic surfaces, `NavigationView` states, Fluent controls, Tilawa domain tiles & badges, and required states (`loading`, `no-results`, `offline`, `error`, `ContentDialog` button order).
- `Reciters.dc.html` — Reciters catalog in Windows 11 `NavigationView` shell with integrated TitleBar `AutoSuggestBox`, `4px` Fluent filter toggles, `8px` cards, and `DesktopAcrylic` persistent player bar.
- `Recording-edition.dc.html` — Recording edition surah list with `OrnamentTile` hero, `AccentButton` / `Button` actions, WinUI `ListView` surah rows, and persistent player bar.
- `TilawaTokens.xaml` — Generated WinUI 3 `ResourceDictionary` (`Light`, `Dark`, and `HighContrast` `ThemeDictionaries`) produced by `python3 Tilawa/scripts/generate_tokens.py`.
- `canvas.json` — Canvas layout and annotations.

## Viewing

Start a local web server in this folder (`python3 -m http.server`) and open any `.dc.html` file in a browser, or import the folder into Claude Design.
