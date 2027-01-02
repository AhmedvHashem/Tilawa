# Tilawa Cross-Platform Design System

Status: Active v1 desktop extension (macOS reference → Windows WinUI 3 + GNOME Linux libadwaita).
Product source of truth: [.ai/PRODUCT.md](../.ai/PRODUCT.md) · Technical source of truth: [.ai/TECH.md](../.ai/TECH.md).

## 1. The 80/20 Principle & Token Pipeline

Tilawa enforces **functional parity, not pixel parity** ([PRODUCT.md](../.ai/PRODUCT.md)):

- **80% Native OS UI Kit:** Each shell delegates window frames, split navigation, search bars, list chrome, menus, focus rings, and system surfaces to its own platform toolkit — **WinUI 3 / Fluent 2** on Windows (`windowsApp`) and **GTK 4 / libadwaita** on GNOME Linux (`linuxApp`).
- **20% Shared Tilawa Domain Identity:** One canonical spec ([design/tokens.json](tokens.json)) owns Tilawa's calm, respectful character:
  - Custom **Green** (`#1B7A5A` / `#3FBF8F`) and **Gold** (`#97762B` / `#D8B463`) accents (alongside each OS's **System** accent).
  - Warm **Mushaf** (`#FDFBF7` / `#17140F`) and **Ornament** (`#FBF6EC` / `#211B12`, `#B08A3E` / `#C9A45C`) surfaces.
  - **Calligraphic artwork**: a reciter's family name in bundled `Tilawa Ruqaa Ink` (derived from Aref Ruqaa Ink), and a surah's name in the bundled QUL `surah-name-v4` face, both in gold leaf (`#F0DEAE` → `#C9A45C`) over obsidian `#121214` with an accent-tinted radial glow.
  - **Quran typography** (`Amiri Quran` primary, `Scheherazade New` alternate) with `1.5` Arabic-name line height and Arabic-Indic numerals (`١..١١٤`) for surah tiles.

### Token Generation

Run from the repository root:

```sh
python3 Tilawa/scripts/generate_tokens.py
```

The stdlib generator cross-checks `design/tokens.json` against [Theme.swift](../Tilawa/macosApp/Sources/TilawaMac/DesignSystem/Theme.swift) and [Home.dc.html](macOS/Home.dc.html), verifies WCAG contrast thresholds, and emits:

- [design/tokens.css](tokens.css) — shared multi-platform CSS custom properties for Claude Design / web spec boards.
- [Tilawa/windowsApp/Themes/TilawaTokens.xaml](../Tilawa/windowsApp/Themes/TilawaTokens.xaml) — WinUI 3 `ResourceDictionary` with `Light`, `Dark`, and `HighContrast` `ThemeDictionaries`. All three define the same keys; HighContrast maps every `*Color` and brush to `SystemColor*`. `TilawaAccentSoft/Wash/BorderBrush` tint the live `SystemAccentColor` family, so selected rows and pills follow the user's accent. Green or Gold overrides that family at startup.
- [Tilawa/linuxApp/style.css](../Tilawa/linuxApp/style.css) — GTK 4 / libadwaita variables, accent classes (`window.tilawa-accent-green`, `window.tilawa-accent-gold`) and domain widget classes. `Adw.Application` loads the stylesheet from its resource base path. GTK 4.20+ media queries apply dark mode and high contrast independently.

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
| **ReciterCard** | Accent-tinted `4:3` calligraphic tile + hover lift + star | `8px` `CardBackgroundFillColorDefaultBrush` + border + star toggle | `.card` (`12px`) with `4:3` `Avatar` + circular overlay star |
| **SurahRow** | `SurahRow` (`44pt`) in card list | `ListView` item (`44px`), double-tap / Enter plays, `⋯` `MenuFlyout` | `.boxed-list` `Adw.ActionRow` (`50px`), `⋮` `Gtk.MenuButton` |
| **ReciterTile** | `ReciterTile` (`ArtworkBackdrop` + gold-leaf `Tilawa Ruqaa Ink`) | `V.BindReciterArtwork` (`ReciterTileInk` style) | `Widgets.AvatarTile`, fitted to its box |
| **SurahTile** | `SurahTile` / `SurahGlyph` (`surah-name-v4` outlines) | `SurahArtwork` | `SurahArtwork` |
| **Surah number** | 34pt accent-tinted rounded square | 34px button with an inset `NumberTile` and three bars for the current surah | 34px `Gtk.Label` with accent-tinted `.tilawa-mushaf-tile` |
| **OrnamentTile** | Favorites and collections use the selected accent for the icon, rule and dot on a 10% tint (148pt) | Both use the accent icon, soft background and accent border (8px radius) | Both use a symbolic icon in the active accent on a 12% tint with a 12px radius |
| **CapabilityBadge** | `Tag` (`4pt`) & `CapsuleTag` (`999pt`) | `4px` `Verse Sync` / `Full Audio` tag; pill `Āyah X of Y` badge | `.tilawa-sync-tag` (`4px`); `.tilawa-ayah-pill` (`999px`) |
| **StateMessage** | `StateMessage` (symbol + title + pill CTA) | Centered Fluent status block (`FontIcon` + `TextBlock` + `AccentButton`) | Centered `Gtk.Box` with a symbolic icon, wrapping text and an optional action |

---

## 4. Implementation Notes for T6 (Windows) & T7 (Linux)

1. **`ArabicGlyph` Ink-Bounds Centering:** `Amiri Quran` allocates a tall ascender for tashkeel (~2.45 em line height), which shifts bare Arabic initials and Arabic-Indic digits (`١`) downward when centered by logical box (solved on macOS via `Theme.inkOffset` in [Theme.swift](../Tilawa/macosApp/Sources/TilawaMac/DesignSystem/Theme.swift#L45-L73)).
   - **Windows (WinUI 3):** Measure drawn glyph ink via DirectWrite `IDWriteTextLayout::GetOverhangMetrics` (or apply the precomputed `Amiri Quran` ink-offset lookup for letters/surah numbers `١..١١٤`).
   - **Linux (GTK 4 / Gir.Core):** Call `Pango.Layout.GetPixelExtents(out var inkRect, out var logicalRect)` and shift by `(logicalRect.Height / 2.0) - (inkRect.Y + inkRect.Height / 2.0)` on the `Gtk.Label`.
2. **Plain Scrubber and Separate Āyah Lens:** The 2026-12-09 player decision supersedes the old fewer-than-120-markers rule. Every recording uses the same plain whole-surah scrubber. Valid timing adds a separate lens, drawing only the visible interval of long surahs such as Al-Baqarah. Timing failure hides the lens without blocking audio. See [PlayerBar.swift](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/PlayerBar.swift) and [AyahLens.swift](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/AyahLens.swift).
3. **5 Hz Playback Clock Isolation:** Per [TECH.md](../.ai/TECH.md), bind the position timer only to controls displaying the playback clock, including the seek row, lens and live Continue position. Never re-render the root window, navigation shell or surah list on playback ticks.
4. **Viewing the design boards:** `python3 Tilawa/scripts/build_boards.py` generates the as-built boards for all three desktops. Run `python3 -m http.server -d design` and open `/macOS/Home.dc.html`, `/windows/…` or `/linux/…` to preview Light/Dark, System/Green/Gold accents and the Liquid Glass or Mica toggle. Serve `design/` rather than one platform folder, because the boards load the calligraphy from `design/fonts`.

---

## 5. Phones and tablets for T4 (Android) & T5 (iOS)

The phone journey was chosen on 2026-12-14. `python3 Tilawa/scripts/build_mobile_boards.py` generates the boards in `design/ios` and `design/android` from the desktop boards' icons, sample data and calligraphy.

- **Tabs:** Home, Reciters, Library. The compact player sits above the tab or navigation bar on every screen and expands into Now Playing.
- **Home:** Continue listening, Recently played, Favorites (surahs, then reciters), then Featured reciters. With nothing played or starred, Featured reciters fill Home. The desktop apps use the same order.
- **Now Playing:** the surah's calligraphy on the obsidian artwork palette in light and dark, with no box around it, then the scrubber, transport and, for a timed recording, the āyah lens. The queue is a sheet over it.
- **Reciter page:** Now Playing's background, dark in light and dark, with the reciter's calligraphy on it and no cover box. The favorite star, Start and a round Download icon (dimmed until downloads exist) sit under the name.

### Tablets

An iPad with a regular width and height, or an Android window at least 600 dp wide and 540 dp high, gets its own layout (built 2027-01-02). A phone in landscape keeps the phone's.

- **Now Playing:** the reader or the queue stays open beside the controls in landscape and above them in portrait, where the calligraphy becomes a tile by the surah's name. With both closed the player stands alone. The reader is open the first time; after that the player opens as it was left. A round button closes it, and dragging down still works.
- **The last row** (more, audio output, reader, queue) is the phone's in both orientations: at the bottom, spread across the controls' full width. Only the open panel's icon takes the accent color.
- **Mini player:** the full width of the page, with Previous, a seek bar, and buttons that open the player with the reader or the queue. It drops the times, then the seek bar, when space runs out. On Android the times need 960 dp and the seek bar 800 dp.
- **Navigation:** iPad keeps its sidebar. Android's rail opens Home, Reciters, History, Favorites, Downloads, Collections and Settings directly. From 840 dp, a chosen reciter opens beside the list and Collections shows the list beside the selected one.
- **Reader text** starts one size larger than on a phone.

### Components

| Tilawa Component | iOS 26 (SwiftUI) | Android (Jetpack Compose, Material 3) |
|---|---|---|
| **NavigationShell** | `TabView` with a Liquid Glass tab bar and the search tab | `NavigationBar` with pill indicators |
| **PersistentPlayerBar** | `tabViewBottomAccessory` glass capsule | Tonal card above the `NavigationBar`, progress along its edge |
| **Now Playing** | Full-screen sheet with a grabber | Full-screen destination with collapse, output switcher and Up next |
| **Recording tabs** | Segmented `Picker` + capsule chips | `PrimaryScrollableTabRow` + `FilterChip` |
| **SurahRow** | Inset grouped `List` row, context menu on long press | `ListItem` in a `LazyColumn`, `ModalBottomSheet` of actions on long press |
| **Search and filter** | `.searchable` + toolbar filter `Menu` | `SearchBar` + top app bar filter `DropdownMenu`, as on iOS |
| **Surah number** | 34pt accent-tinted square, serif numerals | 40dp tonal square (`secondaryContainer`), serif numerals |
| **System playback** | `MPNowPlayingInfoCenter`, lock screen and Control Center | `MediaSession` media notification |
