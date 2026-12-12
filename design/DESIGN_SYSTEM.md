# Tilawa Cross-Platform Design System

Status: Active v1 desktop extension (macOS reference → Windows WinUI 3 + GNOME Linux libadwaita).
Product source of truth: [.ai/PRODUCT.md](../.ai/PRODUCT.md) · Technical source of truth: [.ai/TECH.md](../.ai/TECH.md).

## 1. The 80/20 Principle & Token Pipeline

Tilawa enforces **functional parity, not pixel parity** ([PRODUCT.md](../.ai/PRODUCT.md)):

- **80% Native OS UI Kit:** Each shell delegates window frames, split navigation, search bars, list chrome, menus, focus rings, and system surfaces to its own platform toolkit — **WinUI 3 / Fluent 2** on Windows (`windowsApp`) and **GTK 4 / libadwaita** on GNOME Linux (`linuxApp`).
- **20% Shared Tilawa Domain Identity:** One canonical spec ([design/tokens.json](tokens.json)) owns Tilawa's calm, respectful character:
  - Custom **Green** (`#1B7A5A` / `#3FBF8F`) and **Gold** (`#97762B` / `#D8B463`) accents (alongside each OS's **System** accent).
  - Warm **Mushaf** (`#FDFBF7` / `#17140F`) and **Ornament** (`#FBF6EC` / `#211B12`, `#B08A3E` / `#C9A45C`) surfaces.
  - Accent-tinted **Reciter `LetterTile`** artwork set in bundled `Tilawa Ruqaa Ink` (derived from Aref Ruqaa Ink so ink strokes tint with the active app accent).
  - **Quran typography** (`Amiri Quran` primary, `Scheherazade New` alternate) with `1.5` Arabic-name line height and Arabic-Indic numerals (`١..١١٤`) for surah tiles.

### Token Generation

Run from the repository root:

```sh
python3 Tilawa/scripts/generate_tokens.py
```

The stdlib generator cross-checks `design/tokens.json` against [Theme.swift](../Tilawa/macosApp/Sources/TilawaMac/DesignSystem/Theme.swift) and [Home.dc.html](macOS/Home.dc.html), verifies WCAG contrast thresholds, and emits:

- [design/tokens.css](tokens.css) — shared multi-platform CSS custom properties for Claude Design / web spec boards.
- [design/windows/TilawaTokens.xaml](windows/TilawaTokens.xaml) — WinUI 3 `ResourceDictionary` with `Light`, `Dark`, and `HighContrast` `ThemeDictionaries`. All three define the same keys; HighContrast maps every `*Color` and brush to `SystemColor*`. `TilawaAccentSoft/Wash/BorderBrush` tint the live `SystemAccentColor` family, so selected rows and pills follow the user's accent. Green or Gold overrides that family at startup.
- [design/linux/style.css](linux/style.css), [style-dark.css](linux/style-dark.css), [style-hc.css](linux/style-hc.css) — GTK 4 / libadwaita variables, accent classes (`window.tilawa-accent-green`, `window.tilawa-accent-gold`) and domain widget classes. `Adw.Application` loads all three from its resource base path and follows `Adw.StyleManager`, so no `@media` query (GTK 4.20+) is needed.

---

## 2. Platform Chrome, Ergonomics & Accessibility Matrix

| Concern | macOS 26 (Canonical Reference) | Windows 11 (WinUI 3 / Fluent 2) | GNOME Linux (GTK 4 + libadwaita) |
|---|---|---|---|
| **Window Controls** | Top-left traffic lights | Top-right caption buttons (`—`, `□`, `✕`) integrated with `ExtendsContentIntoTitleBar` | Top-right circular `✕` close button in split `Adw.HeaderBar` (or user WM layout) |
| **Navigation Shell** | `NavigationSplitView` + Liquid Glass | `NavigationView` (`PaneDisplayMode="Left"`) on `MicaBackdrop` | `Adw.NavigationSplitView` + `.navigation-sidebar` |
| **Selected Nav Item** | Full rounded capsule fill in accent | Neutral subtle pill (`4px` radius) + **leading `3px × 16px` accent bar** | Neutral subtle rounded row (`6px` radius), bold label; never accent-flooded |
| **Settings Entry** | App menu (`⌘,`) › separate Settings window | Pinned bottom `NavigationView` footer item (`Ctrl+,`) | Headerbar `☰` primary menu › `Adw.PreferencesDialog` (`Ctrl+,`) |
| **Control / Card Radii** | Pill controls (`999px`), `12px` cards | `4px` controls & chips, `8px` cards & window | `6px` rows/entries, `12px` `.card` / `.boxed-list`, `.pill` primary CTAs |
| **Material & Depth** | Liquid Glass over warm window wall | `MicaBackdrop` shell + `DesktopAcrylicBackdrop` bottom player bar | **Opaque** luminance steps (`#EBEBEB`/`#2E2E32` sidebar, `#FAFAFA`/`#1D1D20` view, `#FFFFFF`/`#303035` card/player) — zero blur |
| **Dialog Button Order** | `[Cancel] [Delete]` (primary right) | `[Delete] [Cancel]` (primary left — Fluent `ContentDialog`) | `[Cancel] [Delete]` (suggested/destructive right — `Adw.AlertDialog`) |
| **Primary Modifier** | `⌘` (`⌘F`, `⌘[`, `⌘,`) | `Ctrl` (`Ctrl+F`, `Alt+Left`, `Ctrl+,`) | `Ctrl` (`Ctrl+F`, `Alt+Left`, `Ctrl+,`) |
| **Unfocused Window** | Selection pill dims to neutral gray | Mica/caption bar dim softly; accent bar remains crisp | `.backdrop` state dims headerbar/chrome subtly |
| **Accessibility** | Reduced transparency + VoiceOver | Windows Contrast Themes (`HighContrast` dictionary) + Narrator UIA | High-contrast Adwaita mode + Orca ATK/AT-SPI roles |

---

## 3. Component Mapping Contract

| Tilawa Component | macOS (SwiftUI) | Windows (WinUI 3) | GNOME Linux (GTK 4 + libadwaita) |
|---|---|---|---|
| **NavigationShell** | `NavigationSplitView` + `Sidebar` | `NavigationView` + `Frame` (`MicaBackdrop`) | `Adw.NavigationSplitView` + `Adw.NavigationPage` stack |
| **PersistentPlayerBar** | Floating `NSHostingView`, shorter without timing | Root `Grid` bottom row, shorter without timing | `Adw.ToolbarView.AddBottomBar`, shorter without timing, opaque `.tilawa-player-bar` |
| **SeekBar** | Plain whole-surah scrubber | Plain native `Slider` | Plain native `Gtk.Scale` |
| **ĀyahLens** | Sliding rule under a fixed center medallion, independent āyah controls | Native drawing surface and accessible adjustment, independent āyah controls | Native drawing surface and accessible adjustment, independent āyah controls |
| **ReciterCard** | Accent-tinted `4:3` calligraphic tile + hover lift + heart | `8px` `CardBackgroundFillColorDefaultBrush` + border + heart toggle | `.card` (`12px`) with `4:3` `Avatar` + circular overlay heart |
| **SurahRow** | `SurahRow` (`44pt`) in card list | `ListView` item (`44px`), double-tap / Enter plays, `⋯` `MenuFlyout` | `.boxed-list` `Adw.ActionRow` (`50px`), `⋮` `Gtk.MenuButton` |
| **ReciterTile** | `LetterTile` (accent wash + `Tilawa Ruqaa Ink`) | `Border` (`TilawaAccentSoftBrush` + `Tilawa Ruqaa Ink`) | `Gtk.Label` with `.tilawa-reciter-tile` CSS class |
| **NumberTile** | `NumberTile` (`28pt` / `52pt` / `72pt`) | `Border` with `TilawaMushafSurfaceBrush` + `TilawaOrnamentBorderBrush` | `Gtk.Box` with `.tilawa-mushaf-tile` CSS class |
| **OrnamentTile** | `OrnamentTile` (`148pt`, gold rule + dot) | `Border` (`TilawaOrnamentSurfaceBrush`, `8px` radius) + hairline/dot rule | `Gtk.Box` (`.tilawa-ornament-tile`, `12px` radius) + ornament divider |
| **CapabilityBadge** | `Tag` (`4pt`) & `CapsuleTag` (`999pt`) | `4px` `Verse Sync` / `Full Audio` tag; pill `Āyah X of Y` badge | `.tilawa-sync-tag` (`4px`); `.tilawa-ayah-pill` (`999px`) |
| **StateMessage** | `StateMessage` (symbol + title + pill CTA) | Centered Fluent status block (`FontIcon` + `TextBlock` + `AccentButton`) | Native `Adw.StatusPage` with `.pill.suggested-action` retry |

---

## 4. Implementation Notes for T6 (Windows) & T7 (Linux)

1. **`ArabicGlyph` Ink-Bounds Centering:** `Amiri Quran` allocates a tall ascender for tashkeel (~2.45 em line height), which shifts bare Arabic initials and Arabic-Indic digits (`١`) downward when centered by logical box (solved on macOS via `Theme.inkOffset` in [Theme.swift](../Tilawa/macosApp/Sources/TilawaMac/DesignSystem/Theme.swift#L45-L73)).
   - **Windows (WinUI 3):** Measure drawn glyph ink via DirectWrite `IDWriteTextLayout::GetOverhangMetrics` (or apply the precomputed `Amiri Quran` ink-offset lookup for letters/surah numbers `١..١١٤`).
   - **Linux (GTK 4 / Gir.Core):** Call `Pango.Layout.GetPixelExtents(out var inkRect, out var logicalRect)` and shift by `(logicalRect.Height / 2.0) - (inkRect.Y + inkRect.Height / 2.0)` on the `Gtk.Label`.
2. **Plain Scrubber and Separate Āyah Lens:** The 2026-12-09 player decision supersedes the old fewer-than-120-markers rule. Every recording uses the same plain whole-surah scrubber. Valid timing adds a separate lens, drawing only the visible interval of long surahs such as Al-Baqarah. Timing failure hides the lens without blocking audio. See [PlayerBar.swift](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/PlayerBar.swift) and [AyahLens.swift](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/AyahLens.swift).
3. **5 Hz Playback Clock Isolation:** Per [TECH.md](../.ai/TECH.md), bind the position timer only to controls displaying the playback clock, including the seek row, lens and live Continue position. Never re-render the root window, navigation shell or surah list on playback ticks.
4. **Viewing the Claude Design Bundles:** Run `python3 -m http.server` inside `design/windows/` or `design/linux/` (or open the interactive explorer artifact) to preview Light/Dark, System/Green/Gold accents, and Mica toggles live.
