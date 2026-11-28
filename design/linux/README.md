# Tilawa Linux — GNOME GTK 4 + libadwaita Design Bundle

Native GNOME HIG design system and canonical screen directions for `Tilawa/linuxApp` (`Gir.Core` + `GTK 4` + `libadwaita`), mirroring `design/macOS` capabilities natively.

## Contents

- `UI-Kit.dc.html` — GNOME GTK 4 / libadwaita UI kit: opaque luminance surface hierarchy, split `Adw.HeaderBar` anatomy, `.navigation-sidebar` states, `.pill` & `.boxed-list` controls, `Adw.StatusPage` required states, `Adw.AlertDialog` button order, and Tilawa domain primitives.
- `Reciters.dc.html` — Reciters catalog in `Adw.NavigationSplitView` with split `Adw.HeaderBar`s, revealed `Adw.SearchBar` + filter `.pill` toggles, `12px` `.card` reciter grid, and opaque `Adw.ToolbarView` persistent player bar.
- `Recording-edition.dc.html` — Recording edition pushed `Adw.NavigationPage` with `OrnamentTile` hero, `.pill.suggested-action` `"Play All"`, `.boxed-list` `Adw.ActionRow` surah list, and opaque bottom player bar.
- `tilawa-tokens.css` — Generated GTK 4 / libadwaita CSS variables and domain classes produced by `python3 Tilawa/scripts/generate_tokens.py`.
- `canvas.json` — Canvas layout and annotations.

## Viewing

Start a local web server in this folder (`python3 -m http.server`) and open any `.dc.html` file in a browser, or import the folder into Claude Design.
