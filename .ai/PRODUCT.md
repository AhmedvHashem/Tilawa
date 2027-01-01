# Tilawa product definition and features

Status: authoritative product source of truth. Updated 2026-12-13.

This document defines what Tilawa is, how it behaves and how it should feel. Platform implementation is defined in [TECH.md](TECH.md).

These requirements describe the intended v1 experience. See the [plan](PRODUCT_PLAN.md) for open work, [parity evidence](verification/parity.md) for tested behavior and [roadmap](ROADMAP.md) for later proposals.

## Product definition

Tilawa is a fast, native Quran audio player for Android, iOS, macOS, Windows and Linux. Listening comes first. An optional read-along reader shows the recited surah's text under Hafs recordings.

Its core experience is:

> Discover a reciter, choose a riwayah and recording style, then listen to a continuous surah through a calm, reliable native player.

Listening is the application. A persistent player bar runs on every screen. It owns the current recording and the observed playback state.

A personal library surrounds the player: recently played with resume, and collections with favorites.

**Scope change, 2026-11-23.** The product owner dropped offline downloads and the read-along reader (the text viewer, with its focus mode) from version 1. Ayah bookmarks went with the reader, since a bookmark opens the reader. All three are listed under Later features. Streaming was the only playback source until downloads returned on 2026-12-28.

**Scope change, 2026-12-25.** The product owner scheduled the read-along reader ahead of P11 and T8, and it is built on all five platforms on the `feat/quran-reader` branch. It follows whole āyāt under Hafs recordings and opens the way the queue does. The [reader research](research/quran-text-reader.md#what-every-design-keeps) holds its behaviour. Downloads, āyah bookmarks and the old focus-mode screen stay later features.

**Scope change, 2026-12-28.** The product owner took offline downloads (P9) and YouTube import ahead of P11 and T8. Downloads are built on all five platforms and import on macOS, Windows and Linux, on the `feat/offline-downloads` branch. **YouTube import stays desktop only.** Android and iOS will not get it: the helper is a desktop process, and neither store accepts a YouTube downloader. The [downloads](../design/offline-downloads.md) and [import](../design/youtube-import.md) designs hold the behaviour. Āyah bookmarks and the old focus-mode screen stay later features.

**Scope change, 2026-12-14.** The product owner removed Shuffle from every platform. A Download button takes its place, and works since [offline listening](ROADMAP.md#p9-offline-listening) was built.

The [listening-first decision](decisions/listening-first.md) keeps social features, engagement counters, tafsir suites and unrelated utilities outside v1. Listening requires no account.

### Current focus

- Build the five canonical library screens and the persistent player bar as one connected library, with General settings for appearance.
- Prioritize audio playback and the functionality around it: fast startup, playback lifecycle, native system controls, queue and continuous surah navigation.
- The bundled Quran text supplies ayah counts, timing validation and the reader.
- The reader follows whole āyāt only. Defer fixed-page Mushaf rendering, translations and tafsir. Discard word-level sync permanently.

## Audience and user needs

Tilawa serves people who want to:

- Listen to trusted Quran reciters without visual clutter.
- Browse a reciter's available riwayat and styles clearly.
- Know which ayah is playing when the selected surah has valid timing.
- Continue a surah at the ayah where they stopped.
- Keep chosen recitations and reciters in favorites, and recitations in personal collections.
- Find a reciter, edition or surah by name in either language.
- Use an application that feels correct on their operating system.

## Product principles

### Respect for the Quran

- Use formal, accurate Quran terminology. Riwayat display in formal transliteration (`Ḥafṣ ʿan ʿĀṣim`), and featured reciters under their editorial seed names, whatever the provider spells.
- Preserve Quran text verbatim; never modify canonical text for search or display convenience.
- Keep normalized search text separate from display text.
- Do not show text, timing or layout data with an incompatible recording.
- Record the source, revision, checksum, license and notices for bundled content.

### Native on every platform

- macOS is the canonical feature and behavior reference.
- Android, iOS, Windows and Linux must mirror its capabilities, content hierarchy and states.
- They must not copy its pixels or force macOS controls onto another platform.
- Navigation, menus, windows, gestures, keyboard behavior, media controls and accessibility follow the host platform.

### Calm and focused

- Listening and contemplation take priority over decorative or promotional content.
- Use generous whitespace, excellent Arabic typography and restrained ornament.
- Keep secondary metadata quiet.
- Avoid feeds, engagement counters, visual noise and unrelated recommendations.

### Fewer clicks to listening

Decided 2026-12-09.

- Show content in place. Where a screen holds sibling lists, such as a reciter's recordings, tabs switch between them instead of a page for each.
- Every surah of every recording is one click from the reciter's page.

### Private by default

Decided 2026-12-05.

- History, Favorites and collections stay on the device. Home shows recent sessions and Favorites on every platform. Removing a session or clearing History removes it from Home too.
- Only send diagnostics with consent. Catalog, duration, timing, streaming and enabled update requests use the network independently. See [Privacy](decisions/privacy.md).
- Diagnostics answer whether Tilawa works: crashes, launches per version and time to first audio. They never record how people use it, or what they play or search for.
- No usage analytics and no engagement metrics. Reach comes from store and Flathub install counts.

### Reliable degradation

- Missing timing never prevents audio playback.
- Network failure never prevents access to history and collections.
- An unavailable surah is shown clearly rather than producing a broken player.
- An incompatible text edition never blocks listening. Such a recording is audio only and has no reader.

## Canonical information architecture

Tilawa has one persistent player and its library destinations. The listening chain is the primary path.

```text
Persistent player bar  (present on every screen)

Library
├── Home                         ← landing screen: continue, recent, favorites, featured reciters
├── Reciters                     ← the whole catalog, searchable and filterable
│   └── Reciter                  ← a tab per riwayah, its recordings in chips, every surah listed
├── History
├── Downloads                    ← saved surahs and running transfers, playable offline
├── Imports                      ← private recordings from YouTube links (desktop only)
└── Collections
    ├── Favorites                ← pinned, always present
    └── User collections         ← reorderable and renamable
```

The normal first-use flow is:

1. Open Tilawa on Home to continue a surah, replay a recent one or a favorite, or start from the featured reciters. Browse the whole catalog under Reciters.
2. Choose a reciter.
3. See the selected recording’s surahs immediately. Choose another riwayah or recording in place.
4. Start a surah. The player bar takes over and keeps playing everywhere.
5. Move freely to History or a collection while audio continues.

Back navigation follows the listening chain in reverse; Home and Reciters each keep their own chain. The sidebar reaches any library destination directly. Playback continues until the user stops it or the queue ends.

Reciter names open the reciter page. Recording names open it at that recording's tab, and surah links in the player bar, history and collections open that recording at the named surah. Track menus offer Go to Reciter and Go to Recording. Back returns to the source page.

## Canonical screens

Version 1 has five library screens and one persistent component. Every library screen carries the sidebar and the player bar. macOS opens Settings in a separate window.

### Persistent player bar

The player bar is a component, not a screen. It is present on every screen.

Content, in three rows (decided 2026-12-09):

- **Time rule**, along the top: elapsed time, a plain scrubber over the whole surah and the duration. It is the same for every recording, timed or not.
- **Controls**, in the middle, from leading to trailing edge (decided 2026-12-11):
  - Play/pause, alone.
  - At the bar's centre, a capsule holding previous surah, the current surah and next surah. The current surah stays at the centre, and the buttons stay in place as the names change.
  - The current surah is its name in calligraphy, above the surah name and the reciter's name, with a quiet favorite star tucked on the trailing side of the title slot and Repeat Surah on the leading side, the same width so the calligraphy stays centred. Both hide when no surah is loaded. The Arabic interface shows the reciter alone, since the calligraphy names the surah. The calligraphy and the surah name open the recording, and the reciter opens their page. The style is not shown (decided 2026-12-07).
  - Repeat Surah (decided 2026-12-19) plays the current surah again from the start when it ends, instead of moving on. Previous, Next and the queue still move freely, and each pass continues the same History entry. It is off at each launch and never saved. On, its glyph takes the accent colour with no background.
  - Previous and next surah each name the queued surah they lead to, in faded calligraphy that comes up under the pointer. A surah with no neighbour shows the button alone. Previous restarts the surah after its first three seconds.
  - Volume where the platform normally exposes it: a speaker button showing the level, which opens a slider.
  - Every control shows the pointer over it and the press.
- **Āyah lens**, along the bottom, for a timed recording only:
  - The surah's āyāt on a rule that slides under a medallion fixed at its centre. The medallion holds the number of the āyah playing, which is the bar's āyah position, and none during an intro or a gap.
  - A dot marks the end of each āyah, with its number above, as in a muṣḥaf.
  - Dragging slides the rule. Clicking goes to the start of the āyah clicked, or of the āyah whose number was clicked.
  - Previous and next āyah buttons sit at either end. The buttons and upcoming āyāt use neutral colors. A thin accent line separates the lens from the controls above.
  - The rule shows about three points per second. A short surah is zoomed until all of it fits in half the lens.

An untimed recording has no lens, so its bar is shorter.

Rules:

- The bar reflects observed player state, never the last button pressed.
- With no recording loaded, Play is available when the queue contains surahs.
- Native system media controls mirror the bar outside the application.

All three desktop apps use the surah pager, a plain time scrubber and a separate āyah lens for timed recordings.

Phones use a compact bar that expands into the primary playback surface. Its transport row is Repeat Surah, Previous, Play, Next and the favorite star (2026-12-19).

### Playback queue

- The queue button sits at the far right of the macOS toolbar, at the trailing edge of the Windows title bar (beside Minimize in English and on the left in Arabic), and in the Linux header. Windows and Linux share the same queue icon. The panel omits a top title and shows three uniform sections in playback order: **Listened** (hidden when empty), **Listening Now**, and **Up Next**. Each row shows the surah number and length.
- **Listened** lists earlier surahs in the current queue, oldest first, above Listening Now. Opening the panel and starting each new surah put Listening Now at the top, as when nothing has played, so Listened is a scroll up. Other queue edits keep the list where it is.
- Playing a surah from Listened goes back to it and returns subsequent surahs (including the previous current one) to Up Next, the same as pressing Previous that many times.
- Listened rows cannot be dragged; their menu offers Play, Play Next, Add to Queue, Go to Reciter, Go to Recording, Add/Remove Favorites, and Add to Collection.
- The surah menu offers Play Next and Add to Queue. Play Next inserts immediately after the current surah, and Add to Queue appends to the end. Starting playback from an edition or collection loads that source's queue.
- Upcoming surahs can be reordered by dragging or with Move Up and Move Down. A dragged row is selected and lifts above the list, and its slot is outlined where it will land. Their menu offers Remove from Queue. Clear empties only Up Next while Listened and Listening Now stay intact.
- Play All follows muṣḥaf order for a recording or manual order for a collection, including deliberately repeated tracks. It never changes the saved order.
- Queue edits apply to the current listening session. Playback follows the edited order and stops when the queue ends. Editions play as separate surah tracks.

### Closing the window

Decided 2026-12-09.

- Closing the window never stops listening. Playback, the queue and the native system media controls carry on, and Quit ends Tilawa.
- macOS keeps Tilawa in the Dock, which opens the window again.
- Windows keeps Tilawa in the notification area, always, as on macOS. Selecting the icon, or launching Tilawa again, opens the window; the icon's menu offers Open Tilawa and Quit Tilawa. Tilawa runs as one instance.
- Linux follows GNOME's background playback: closing the window while audio plays hides it, and launching Tilawa again or the system media controls bring it back. With nothing playing, closing quits. GNOME has no tray icon.

### 1. Home

Purpose: the landing screen. It returns the listener to what they were hearing, then offers the curated featured reciters (added 2026-11-23). The listening sections came with the phone designs on 2026-12-14, and every platform uses the same order.

Content:

- Sidebar with an unlabeled group (Home, Reciters, History) and a Library group (Favorites with a count of its recitations and reciters, an add-collection control, then a thin line and the user collections with counts).
- Screen title, then these sections in order, each only when it has content:
  - "Recently played": the three newest sessions, as History rows. See All opens History.
  - "Favorites", whose See All opens Favorites: "Surahs" lists the three newest favorite recitations and plays through Favorites from the chosen one, then "Reciters" shows up to four favorite reciters. Each subsection shows its full count.
  - "Featured reciters" with its count: the featured-reciter seed, in seed order, as the same cards the Reciters screen uses.
- With nothing played or starred, Home is the featured reciters alone.
- Loading, network-error and retry states.

### 2. Reciters

Purpose: choose a human reciter, not an opaque recording ID, from the whole catalog.

Content:

- Screen title and a reciter search field.
- An "All reciters" section header with a shown-of-total count.
- Filter chips: riwayah, recitation style and Verse Sync. A clear control resets them. The chips wrap onto a second row when the window is narrow.
- The riwayah chips are the four riwayat the most reciters record, and the style chips the three most recorded styles, most first. A More menu after each group lists the rest by full name, and takes the name of the one chosen. The shared core picks them, so every platform offers the same choices (decided 2026-12-11).
- One card or native list item per reciter with artwork, localized name, available styles and a Verse Sync badge if any edition advertises compatible timing.
- A star that appears on a card's artwork on hover, and Add to Favorites in the card's context menu, keep the reciter in Favorites. The star stays filled while the reciter is a favorite.
- Every reciter, always. Featured reciters keep their editorial order at the top of the catalog but have no separate section here; that section is Home.
- Loading, empty, no-results, network-error and retry states.

Desktop may use a spacious multi-column grid. Phones may use an adaptive grid or list. Selection, hover, focus and keyboard behavior must feel native to each platform.

### 3. Reciter

Decided 2026-12-09. One page replaces the separate Reciter detail and Recording edition screens.

Purpose: start any surah of any of the reciter's recordings.

Content:

- Title bar with Back and a trailing surah search field (the cover carries the reciter's name). The search filters the open tab and accepts a surah number.
- A cover with the reciter's Arabic name in gold calligraphy, then the reciter's name in the interface language and a line with the country and the birth and death years.
- The favorite star, which keeps the reciter in Favorites and removes them again, then Start, which starts the open tab's recording at its first available surah and queues the rest, then a round Download icon button that saves the open recording for offline listening.
- One tab per riwayah, named by its narrator with the reader beneath it: Ḥafṣ, ʿan ʿĀṣim. The tab shows nothing else (updated 2026-12-11).
- Under the tabs, a chip for each of the open riwayah's recordings, by style. A riwayah with one recording shows no chips.
- The tabs scroll with the page. Switching riwayah or recording keeps the page at its current scroll position when space permits. Arrow keys move between them. On Windows and Linux, tabs wrap to keep every riwayah visible. On macOS, they scroll sideways with a fade at the edge where more tabs lie beyond it.
- Under the chips, a line for the open recording with its name and available-surah count. It also shows a capability badge and a "Default" label on the default recording.
- The open recording's surahs in muṣḥaf order, without a table header: each row shows the surah number in an accent-tinted tile (which becomes the play/pause control on hover), the English and Arabic surah names, and the ayah count beside the length at the trailing edge. A row is marked current only in the tab of the recording that plays it. Across desktop lists and the queue, the current surah shows three sound bars in place of its number until hover reveals the transport control. Only the current surah name uses the accent among row labels. Reciter names and recording details stay neutral.
- Loading, empty, unavailable and retry states.

Use Tilawa’s order. For unfiltered browsing, prefer a playable Ḥafṣ ʿan ʿĀṣim · Murattal, otherwise the most complete playable recording. If every recording has zero surahs, keep the recordings visible with no default or enabled play action. Keep filtered and saved selections exact, even when empty. Never silently substitute another recording. Other riwayat follow the classical order of the ten readers. Within a riwayah order styles as Murattal, Mujawwad, Muʿallim.

Choose the initial recording in this order.

1. Honor a direct link or saved recording. Show an unavailable item rather than silently substituting a different performance.
2. For filtered results, open the first recording in canonical order satisfying every active filter. Use it for the card’s Play action. Back restores the query and filters.
3. For Home and unfiltered browsing, open the preferred default.

Keep the Default label on the preferred recording. Use “Start” for complete and partial recordings. Queue only available tracks.

A reciter with one riwayah shows it as a heading in the tab row, followed by the recording chips when there are multiple recordings. With one recording, its summary and surahs follow the heading directly.

A recording is named by its style. Where the provider sets two recordings of one style apart, its note follows in formal transliteration: `Mujawwad · Tawassuṭ`. Two that nothing sets apart are numbered: `Murattal`, `Murattal 2`.

Country and dates come from curated profile metadata, not the catalog. The line is hidden for a reciter without them, and a missing profile never blocks listening.

The two capability badges are exclusive:

| Badge | Meaning |
|---|---|
| Verse Sync | The edition advertises compatible timing. Individual surahs can still lack usable timing. |
| Full Audio | Continuous audio is available without an advertised compatible timing map. |

`Audio only` stays out. The reader button is disabled for a recording without text, which tells the listener the same thing where it matters.

The provider publishes no durations, so each length is read from the surah's own audio file when its row appears, and stays blank until then or offline. Tilawa never estimates one. Bitrate is not shown.

Phones use a native list instead of a table. The same columns become a row with secondary text.

On macOS, single-click a surah row to select it, double-click to play it, or use its play/pause control directly. History and collection rows use the same interaction. Names that link to other pages remain independently clickable.

### 4. History

Purpose: return to what the user was listening to.

Content:

- Title, a history search field and a clear-history action.
- A history list with a session count, grouped by day: today, yesterday, then earlier periods.
- Each row shows surah number and name, reciter, recording style, riwayah, last position and duration, and timestamp. A thin progress bar beneath the time pair shows the latest saved position divided by duration, left to right in both languages. Seeking back or replaying moves it back. The number becomes play/pause on hover. Use the same position information for assistive technology.
- A per-row remove action.

History keeps one local entry per provider, edition and surah. Replaying updates the same entry. Entries have no age or count limit and remain until the listener removes them or clears History. The list is newest first and has no completion filters.

### 5. Collections

Purpose: keep chosen recitations, and favorite reciters, together.

Favorites is a pinned collection. It is always present and cannot be removed or renamed. User collections behave the same way, but they can be reordered, renamed and edited.

Content:

- Title and a filter field.
- Hero with a collection icon (a star for Favorites), a collection kicker, the name and a metadata line: item count, reciter count and, for user collections, the last update.
- Items join a collection from any surah row's actions menu: Add to Favorites, or Add to Collection with a New Collection choice.
- Actions: play all, a round Download icon button for its catalog surahs, and, for a user collection, edit (rename or delete).
- In Favorites, a Reciters section above the recitations lists favorite reciters, newest first. Each opens the reciter's page, and its star removes the reciter.
- A recitations list, without a table header, whose rows show the surah number (which becomes the play/pause control on hover) and follow the canonical column order shared with the reciter surah list: Surah, Reciter, Riwayah, Recording, Āyāt, Time, and (in Favorites) Added last. On narrow Windows collection pages, riwayah, recording and āyah count move below the names. When the list is narrow, the surah name keeps its room first and the reciter truncates; an Arabic name that cannot fit whole is left out.
- Favorites and user collections keep a manual order and reorder by dragging or with Move Up and Move Down (Favorites added 2026-12-11). A new favorite lands at the top of Favorites, and a new item at the end of a user collection. Edits and reordering keep the list at the current scroll position when space permits.

All three desktop apps use this column order, headerless rows and manual Favorites ordering. Filtering hides drag handles and disables drag reordering.

### General settings

- Language offers System, English and العربية, each named in its own language. System follows the operating system's language. A change applies when Tilawa next opens; until then a note says so, with Restart Now where the platform can reopen the app (macOS and Windows).
- Appearance offers System, Light and Dark.
- Accent offers System, Green and Gold, using the design's Tweaks palette for the custom colors.
- Both preferences default to System, apply immediately and persist across launches. On macOS, open Settings from the Tilawa menu or press ⌘,.
- Storage shows what Tilawa uses, a limit for downloads, whether they may use a metered or mobile connection, and, on desktop, the imports and their removable tools.
- Share crash reports under Privacy covers crashes, release sessions and time to first audio. Explain that app and OS versions accompany reports. Consent and withdrawal take effect immediately.
- A build that can send reports asks once, on first launch: "Share Crash Reports?" with Share and Don't Share, neither preselected. Dismissing the question counts as Don't Share. A build without a report destination never asks and shows no setting.
- Reports never include what the listener plays or searches for, the device or host name, the time zone or the locale.
- Application updates follow each desktop platform's native update model (updated 2026-12-08). Direct macOS `.app` releases (both notarized and Ed25519-signed preview builds) offer *Check for Updates…* in the Tilawa menu and an *Updates* section in Settings (automatic check toggle + manual check). Windows `Setup.exe` (Velopack) and Microsoft Store builds check on launch when enabled, show a dismissible top `InfoBar` banner when a new version is ready (downloading binary deltas in-app and restarting for Velopack, or installing natively through Microsoft Store), and expose an *Updates* section in Settings. Linux `.deb` and `.rpm` releases register GPG-signed APT and DNF repositories for automatic OS Software Updater upgrades and also show a non-blocking `Adw.Banner` (*Update* opening the system Software Updater, or *Download* as fallback); future Flathub builds rely on the system Software app and Flatpak Update Portal. Development builds without an update channel stay quiet and hide update controls.

## Languages

Decided 2026-12-07; updated 2026-12-11.

- Version 1 ships English and Arabic. The interface follows the system language unless General settings chooses one.
- Arabic is Arabic only. The Arabic interface shows Arabic names, labels and numbers, written in Arabic-Indic digits, and runs right to left.
- Every other language is primary, with Arabic as quiet secondary text beside surah and style names, not reciter names (updated 2026-12-11). Reciter names appear in the interface language alone; reciter artwork tiles already carry the Arabic name in calligraphy.
- Urdu and Persian, when added, show their own language only, with no Arabic secondary text.
- Interface text, such as buttons, menus and messages, appears in the interface language only. It never carries an Arabic subtitle.
- A surah tile shows its number in the interface language's digits. Reciter artwork stays in Arabic calligraphy in every language (see [Reciter identity](#reciter-identity)).
- Riwayah, style, reciter and surah names in Arabic come from MP3Quran's Arabic catalog. English keeps Tilawa's formal transliterations. MP3Quran's other languages are incomplete, so they are not used.
- Plurals follow each language's rules. Arabic has zero, one, two, few, many and other forms: `روايتان`, `٧ آيات`, `٢٨٦ آية`.
- Playback controls and the timeline keep their left-to-right direction in Arabic: previous stays on the left, and elapsed time grows to the right. Everything else mirrors, including the volume control, back and disclosure chevrons and the sidebar.
- History and collection items saved before Arabic existed show the catalog's current Arabic names, falling back to their English snapshot when the recording has left the catalog.

All three desktop apps show reciter names in the interface language. English views can show the complete Arabic surah name when space allows. Windows keeps its caption buttons on the right in Arabic, as the system draws them. Linux shows libadwaita's own text, such as menus in a text field, in the language the runtime has translations for, and its Flatpak cannot reopen itself, so it offers no Restart Now.

## Visual identity


The visual style combines platform-native foundations with restrained traditional character.

### Character

- Modern minimalism.
- Respectful rather than ornamental for ornament's sake.
- Quiet hierarchy and generous spacing.
- High-quality Quran typography.
- Subtle Islamic geometry or calligraphic framing only around meaningful Quran content.
- Familiar platform-native controls for all actions.

### Material and depth

The macOS direction is translucent. Chrome floats over a warm-to-cool window wall.

- The sidebar, the title bar and the player bar are translucent blurred materials.
- Cards are translucent and lift on hover.
- Content surfaces and the Quran surface stay opaque, so text contrast never depends on what is behind it.
- Hairlines and inner highlights define edges instead of heavy borders.

Each platform maps this to its own material system. Translucency is never allowed to reduce text contrast below the platform requirement. A platform without a material system uses its opaque equivalent.

### Canonical macOS palette

| Role | Value |
|---|---|
| Window wall | `linear-gradient(152deg, #E6DED2 0%, #D9DCE2 46%, #C8CFD7 100%)` |
| Chrome surface | `rgba(247,246,249,0.66)` |
| Sidebar surface | `rgba(250,249,252,0.58)` |
| Player bar surface | `rgba(252,251,253,0.62)` |
| Card surface | `rgba(255,255,255,0.58)` |
| Card surface, raised | `rgba(255,255,255,0.86)` |
| Content surface | `#FFFFFF` |
| Quran surface | `#FDFBF7` |
| Quran text | `#1A1613` |
| Primary label | `#000000` |
| Secondary label | `#606065` |
| Tertiary label | `rgba(0,0,0,0.58)` |
| Hairline | `rgba(0,0,0,0.12)` |
| Interaction accent | `#007AFF` |
| Accent fill | `rgba(0,122,255,0.12)` |
| Accent wash | `rgba(0,122,255,0.10)` |
| Accent glow | `rgba(0,122,255,0.35)` |
| Reciter artwork accent | `#34C759` |
| Ornament surface | `#FBF6EC` |
| Ornament border | `#B08A3E` |
| Ornament title | `#6B5220` |
| Ornament subtitle | `#8A6E33` |
| Field surface | `rgba(255,255,255,0.5)` |
| Segmented track | `rgba(120,120,128,0.14)` |
| Material blur | `saturate(180%) blur(26px)` |

These are semantic brand references, not a requirement to ignore platform colors, contrast rules or appearance modes. Each application maps the roles to native visual conventions while retaining Tilawa's calm identity.

### Typography

- Use the platform system font for interface labels and controls.
- Preserve Arabic shaping, marks, bidi controls and line readability.
- Support native text scaling without clipping or hiding controls.

### Reciter identity

Reciter artwork is the reciter's Arabic name in gold Ruqaa calligraphy over a dark, accent-tinted backdrop, in every language and on every platform. It shows the family name the way listeners know the reciter, such as الحصري or عبد الباسط. Featured reciters use a curated form. For anyone else, it is the last word of the Arabic name when that word starts with ال, with آل kept in front of a clan name such as آل الشيخ. Otherwise, including a name that ends in عبد الله, it is the full Arabic name. A reciter without an Arabic name shows their name in the interface language. Cards, favorites and the reciter page's cover all use this artwork. Version 1 ships no reciter photographs and no provider imagery (updated 2026-12-14; it replaced the initial-letter avatar).

### Design source

The canonical macOS direction is the Claude Design project [Tilawa macOS design direction](https://claude.ai/design/p/00ceec80-f100-4f4c-bc92-22605c66b612), file `Tilawa macOS - Redesign copy 2.dc.html`. It defines nine frames in four flow sections:

| Flow section | Frames |
|---|---|
| Browse and listen | Reciters, Reciter detail, Recording edition, Reader, Reader focus mode |
| Recently played | Flat history with resume |
| Downloads | Storage budget and transfers |
| Collections | Favorites, one user collection |

The Reciter screen (2026-12-09) supersedes the Reciter detail and Recording edition frames.

The built reader follows the [chosen design](research/quran-text-reader.md#chosen-design), not the Reader frames. The Reader, Reader focus mode, Settings — Audio, Settings — Reading and the āyah-bookmark section of Favorites are later-feature references. Downloads and its offline states follow the [built design](../design/offline-downloads.md). General settings uses the Appearance and Accent options from Tweaks.

The macOS implementation is the living behavioral reference. This product document wins when a mockup conflicts with an accepted product decision.

## Content and playback model

### Catalog and audio

- MP3Quran is the v1 reciter catalog, recording, continuous-surah audio and available ayah-timing source.
- A recording edition is identified by provider, reciter, riwayah, style and recording revision.
- Featured reciters are editorial ordering, not a popularity score from the provider.
- Provider IDs are resolved from verified catalog data and are never guessed.

### Quran text

- Bundled Quran text and chapter metadata supply ayah counts, timing validation and the [reader](research/quran-text-reader.md). The text is the King Fahd Complex Hafs text, version 2.0, drawn only with the Complex's own font. Both ship unmodified and are pinned by hash in the content check.
- The checksum-pinned bundled Hafs text is approved for use unchanged. On 2026-09-21 the product owner confirmed that its license is free and permits use as-is; this resolves the license decision. No specific license identifier or exact upstream URL has been supplied.
- The initial text edition must be explicitly identified and verified.

### Gapless-only playback

- One continuous audio file represents one surah in one recording edition.
- Tilawa does not chain one audio file per ayah.
- Ayah boundaries come from a separate timing map when available.
- “Gapless” in v1 means no application-created gap between ayat inside one surah.
- Seamless transitions between separate surah files are not promised until verified as a later feature.

### Timing and highlighting

- The native player's actual media position drives highlighting.
- Buffering, pause and interruption do not advance an independent timer.
- Check the edition and audio folder, then validate the selected surah’s map. These checks cannot prove immutable revision identity. Require that proof before extending timing behavior beyond the lens and the reader highlight. See [Timing compatibility](decisions/timing-compatibility.md).
- Intervals use deterministic boundary behavior and may include unlabeled intro regions.
- Intro or basmala time must not incorrectly highlight ayah 1.
- Missing, partial or invalid timing produces no highlight and a plain scrubber.
- Repeated ayah segments remain distinct timing occurrences when the source provides them.

### Library history and resume

- A listening session is keyed by recording edition and surah.
- Save the latest position, duration, derived ayah when available and last-played time. A seek cannot establish how much was heard.
- History is one flat list, newest first, grouped by day.
- Replaying a surah updates the existing session instead of adding a duplicate.
- On desktop launch, restore the newest unfinished session the catalog still has, paused at its safe resume position. Restore it in the queue it was played from, such as a collection or an edited Up Next, and fall back to its edition queue when that queue no longer holds it. Leave the player empty when no session is unfinished. Restoration alone must not count as a new listen, and clearing history also forgets the saved queue.
- Restore the newest resumable session when the player is empty. Use the same safe position for eligibility and seeking. A past completion cannot hide a later partial replay.
- Exclude completed sessions and unsafe offsets from automatic restoration. If the audio revision has changed, keep the history item and start explicit playback from the beginning. Never silently switch editions.
- The user can remove one session or clear the whole history. Removal is immediate and local.
- History is device-local in version 1. There is no account and no synchronization.

### Collections and favorites

- Favorites is a pinned collection. It always exists. It cannot be renamed, moved from the top of the collections or deleted. Its items keep a manual order, as a user collection's do.
- Favorites also keeps reciters, by reciter id with a name snapshot, so a reciter that leaves the catalog stays listed by its saved name.
- A user collection has a name, a manual order and its own items.
- A collection item is a recording: edition plus surah. It is never a bare surah number.
- A collection reports its item count and reciter count.
- If the underlying recording leaves the catalog, the item stays visible and is clearly marked unavailable.

### Search and filtering

- Search is entity search over reciters, editions, surahs, history and collection items. It is not Quran text search.
- Search matches English names, Arabic names and transliterations.
- The reciter page's surah search also accepts a surah number.
- Matching uses normalized text. Display text stays verbatim.
- Reciter filters are riwayah, recitation style and Verse Sync. Filters combine, and one action clears them.
- A successful search with no match is a no-results state, not a failure.

### Backend policy

Version 1 has no backend and embeds no client secret. Opt-in crash reports go to Sentry, a third-party service; its DSN is a public key, not a secret. A small Quran Foundation token broker may be introduced later only if MP3Quran timing or catalog coverage becomes a demonstrated limitation.

## Featured-reciter seed

The editable starting collection is:

- Mishary Rashid Alafasy — Hafs ‘an Asim, Murattal.
- Abdur-Rahman As-Sudais — Hafs ‘an Asim, Murattal.
- Saud Ash-Shuraym — Hafs ‘an Asim, Murattal.
- Mahmoud Khalil Al-Husary — Hafs ‘an Asim, Murattal; Mu'allim secondary.
- Mohamed Siddiq Al-Minshawi — Hafs ‘an Asim, Murattal; Mu'allim secondary.
- Abdul Basit Abdul Samad — Hafs ‘an Asim, Murattal; Mujawwad as signature style.
- Saad Al-Ghamdi — Hafs ‘an Asim, Murattal.
- Ali Al-Huthaify — Hafs ‘an Asim, Murattal.
- Maher Al Muaiqly — Hafs ‘an Asim, Murattal.
- Yasser Al-Dosari — Hafs ‘an Asim, Murattal.

This list is content configuration. It can be revised without changing the product architecture.

### Confirmed content inputs

The featured IDs below were checked against the [English catalog](https://www.mp3quran.net/api/v3/reciters?language=eng) and its Arabic counterpart on 2026-09-15. Keep the editorial names in the seed; live provider transliterations may differ.

Each default edition is the reciter's Ḥafṣ ʿan ʿĀṣim · Murattal recording (2026-12-09).

| Reciter | Reciter ID | Default edition |
|---|---:|---:|
| Mishary Rashid Alafasy | 123 | 123 |
| Abdur-Rahman As-Sudais | 54 | 54 |
| Saud Ash-Shuraym | 31 | 31 |
| Mahmoud Khalil Al-Husary | 118 | 118 |
| Mohamed Siddiq Al-Minshawi | 112 | 112 |
| Abdul Basit Abdul Samad | 51 | 53 (Murattal; 51 is his Mujawwad) |
| Saad Al-Ghamdi | 30 | 30 |
| Ali Al-Huthaify | 74 | 74 (Full Audio; upstream timing omits final ayah on 112/114 surahs) |
| Maher Al Muaiqly | 102 | 102 (Full Audio; no Murattal timing map upstream) |
| Yasser Al-Dosari | 92 | 92 |

The existing text's JSON and compiled verses match exactly. The product owner confirmed on 2026-09-21 that the license is free and the file may be used as-is. Retain the existing bytes and checksum. Exact upstream URL and license identifier remain unrecorded metadata, not a further approval prerequisite for using this file.

## Terminology and state contract

| English | Arabic |
|---|---|
| Reciter | القارئ |
| Riwayah | الرواية |
| Recitation style | أسلوب التلاوة |
| Surah / Ayah | السورة / الآية |
| Makki / Madani | مكية / مدنية |
| Featured | مميز |
| Verse Sync | مزامنة الآيات |
| Full Audio | تلاوة كاملة |
| Audio Only | صوت فقط |
| Unavailable | غير متاح |
| Not Downloaded | غير منزّل |
| Downloading | جارٍ التنزيل |
| Downloaded | تم التنزيل |
| Download Failed / Retry | تعذّر التنزيل / إعادة المحاولة |
| History | السجل |
| Downloads | التنزيلات |
| Collections | المجموعات |
| Favorites | المفضلة |
| Ayah bookmark | علامة آية |
| Resume | متابعة |
| Play All | تشغيل الكل |
| Start | ابدأ |
| Download | تنزيل |
| On Device | على الجهاز |
| Storage budget | حد التخزين |
| No results | لا نتائج |

Use the v1 terms above on all platforms. Review deferred terms when their features return.

A successful empty list is an empty state, not a connection failure. A failed request presents the shared safe message and retry eligibility. Untimed recordings play in full with no ayah position. Compact layouts use native stacked destinations and a compact player bar that expands into the primary playback surface; expanded and desktop layouts use the native sidebar and the persistent player bar as defined above. The download and bookmark terms in the table wait for their later features.

## Version 1 feature list

These boxes track evidence across all five platforms for P11. See the [product plan](PRODUCT_PLAN.md) for individual increments.

### Discovery and selection

- [ ] Load and display the reciter catalog.
- [ ] Show one entry per reciter with their name in the interface language and calligraphic artwork.
- [ ] Order the curated featured collection first while retaining the full catalog.
- [ ] Open a reciter page.
- [ ] Show riwayah tabs and recording chips. Honor direct links and filtered choices before applying the preferred default.
- [ ] Show each recording's availability, capability badge and default status.
- [ ] List every surah of the open recording on the reciter page.
- [ ] Show per-surah ayah count in that list.

### Search and filtering

- [ ] Search reciters, surahs, history and collection items by English name, Arabic name or transliteration.
- [ ] Accept a surah number in the reciter page's surah search.
- [ ] Filter reciters by riwayah, recitation style and Verse Sync, and clear all filters in one action.
- [ ] Sort an edition's surahs in mushaf order.
- [ ] Show a no-results state that is distinct from a failure state.
- [ ] Keep normalized matching text separate from verbatim display text.

### Playback

- [ ] Stream one continuous file per surah.
- [ ] Show a persistent player bar on every screen, with the current surah and reciter.
- [ ] Provide play/pause, previous, next, seek, elapsed time, duration and volume.
- [ ] Show a plain whole-surah scrubber for every recording, with a separate interactive āyah lens when valid timing is available.
- [ ] Keep playback alive while navigating anywhere in the application.
- [ ] Play all of an edition or a collection.
- [ ] Continue through available surahs without selecting unavailable recordings.
- [ ] Report real loading, buffering, playing, paused, ended and failed states.
- [ ] Handle rapid selection without allowing stale requests to replace the newest choice.
- [ ] Integrate native background playback, interruptions, media keys and system controls.

### Existing audio timing

- Preserve timing-aware seeking and the ayah position in the separate āyah lens (2026-12-09).
- Keep the whole-surah scrubber plain for every recording. Hide the lens when timing is unavailable or invalid.
- Defer timing and text-synchronization changes until the recording-revision binding is proved.

### Recently played and resume

- [ ] Store one session per recording edition and surah. Show latest position and duration. Verify safe resume after a partial replay and a revision change.
- [ ] Show a continue-listening card with the stopped position, the remaining time and a resume action.
- [ ] List history newest first, grouped by day, with a session count.
- [ ] Update an existing session on replay instead of creating a duplicate.
- [ ] Remove one session, and clear the whole history.
- [ ] Survive application restart.

### Collections and favorites

- [ ] Provide a pinned Favorites collection that cannot be renamed, reordered or deleted.
- [ ] Keep reciters in Favorites from the reciter page or a reciter card, and list them in Favorites.
- [ ] Create, rename, reorder, edit and delete user collections.
- [ ] Add and remove recordings, and keep the manual order of a user collection.
- [ ] Show per-collection item and reciter counts.
- [ ] Mark an item unavailable when its recording leaves the catalog, without losing the item.
- [ ] Survive application restart.

### Reliability and accessibility

- [ ] Use explicit loading, empty, no-results, unavailable, error and retry states.
- [ ] Apply timeouts and preserve cancellation.
- [ ] Allow a failed first request to succeed on retry.
- [ ] Support keyboard navigation, focus, screen readers and platform text scaling throughout, without regressing RTL or Arabic rendering.
- [ ] Meet platform contrast, touch-target and pointer-target requirements, including over translucent materials.
- [ ] Offer opt-in crash reports and release health, asked once on first launch, with no listening content in any report.
- [ ] Provide equivalent behavior across all five applications using native components.

## Later features

See the [prioritized roadmap](ROADMAP.md) for playback controls, reading and research questions. Defer their controls, models and infrastructure until P11 and T8 pass. Fix v1 correctness and data-loss risks as needed.

## Explicitly outside version 1

- Per-ayah audio-file chaining.
- A required user account.
- A backend without a demonstrated provider or synchronization need.
- Word-by-word / word-level timing and highlighting (discarded across all versions on 2026-12-04; Tilawa supports verse-level sync only, including when Quran text returns in a later version).
- Multiple competing Mushaf rendering engines.
- Pixel-identical interfaces across operating systems.
- Reciter photographs or provider imagery.
- Features shown only as inert controls.

## Product state requirements

Every primary screen must define:

- Initial loading.
- Successful content.
- Empty content.
- A no-results state for a search or filter.
- Offline: the catalog and the surah cannot be reached; history and collections stay readable.
- Unavailable recording or surah.
- Recoverable failure with retry.
- Non-recoverable content incompatibility with a clear explanation.

Playback additionally defines preparing, buffering, playing, paused, interrupted, ended and failed states. The UI must reflect observed player state rather than the last button pressed.

The player bar additionally defines a no-recording state and an untimed state with no ayah position.

## Cross-platform parity rule

For every product change made first on macOS, record:

1. The user-visible behavior.
2. Shared-core impact.
3. Android native equivalent.
4. iOS native equivalent.
5. Windows native equivalent.
6. Linux/GNOME native equivalent.
7. Accessibility and offline implications.
8. Acceptance evidence on each supported platform.

A temporary parity gap may be tracked, but it must be explicit. A feature is not considered fully shipped while another supported application silently lacks it.

## Version 1 acceptance journey

On every supported platform, a user must be able to:

1. Launch Tilawa and browse reciters.
2. Search and filter the catalog, then clear the filters.
3. Choose a reciter, then a riwayah tab and a recording.
4. See every surah of that recording with its ayah count.
5. Start Al-Fatihah and see the player bar take over.
6. Pause, resume and seek from the player bar.
7. Navigate to another library destination without stopping playback.
8. Switch to another available surah and seek safely.
9. Control playback through the platform's native media surface.
10. Stop mid-surah, quit, reopen History and resume at the stored position.
11. Add a recording to Favorites, create a collection, add the recording to it and play the collection.
12. Recover from a failed request without restarting the application.
13. Complete the whole flow with keyboard or assistive technology where the platform supports it.

## Platform expression checklist

| Product element | macOS reference | Android expression | iOS expression | Windows expression | Linux expression |
|---|---|---|---|---|---|
| Library navigation | Translucent sidebar with grouped destinations and counts | Adaptive navigation: bar on compact, rail or drawer when wide | `NavigationSplitView` sidebar, tab bar on compact iPhone | `NavigationView` pane with grouped menu items | Adwaita navigation split view |
| Reciter browsing | Spacious native grid of reciter cards | Adaptive Material grid/list | SwiftUI adaptive grid/list | WinUI adaptive grid | GTK/libadwaita adaptive grid/list |
| Recording tabs | Riwayah tabs above the surah list, the riwayah's recordings in chips | Scrollable Material 3 tab row | Segmented picker, or a scrolling tab row when it does not fit | WinUI toggle buttons in a `WrapPanel` | Grouped GTK toggle buttons in an Adwaita `WrapBox` |
| Recording surah list | Headerless SwiftUI rows | `LazyColumn` rows with secondary text | Adaptive `List` rows | WinUI `ListView` rows | Adwaita list rows |
| Persistent player | Bottom bar in the window, always visible | Compact bar above the navigation bar, expandable to a full sheet | Compact bar above the tab bar, expandable to a full sheet | Bottom bar in the window frame | Bottom bar in the Adwaita toolbar view |
| History | Grouped list with a continue-listening card | Grouped `LazyColumn` with a hero card | Sectioned `List` with a hero card | Grouped `ListView` with a hero card | Adwaita preference-style groups |
| Collections | Sidebar entries plus a collection screen | Sidebar/drawer entries plus a destination | Sidebar or tab entries plus a screen | Menu entries plus a page | Sidebar rows plus a page |
| Search and filter | `.searchable` field plus filter chips | `SearchBar` plus `FilterChip` | `.searchable` plus a filter menu | `AutoSuggestBox` plus filter controls | `Adw.EntryRow` search plus toggle filters |
| Material and depth | Translucent blurred chrome over a window wall | Material 3 surfaces and tonal elevation | System materials | Mica and acrylic | Adwaita styles; opaque where no equivalent exists |
| System playback | Apple Now Playing and media keys | Media notification and system session | Control Center and lock screen | Windows media controls | MPRIS desktop controls |
| Closing the window | Stays in the Dock | Not applicable | Not applicable | Hides to a notification-area icon | Hides while audio plays |
| Crash-report consent | First-launch alert and Settings toggle | Native dialog and Settings switch | Native alert and Settings toggle | First-launch `ContentDialog` and Settings switch | `Adw.AlertDialog` and Preferences switch |

This table defines equivalent product roles, not component dimensions or pixel specifications.

## Version 1 release gates

Release is blocked by any of the following:

- Incorrect, unidentified or unlicensed Quran text.
- Displaying Quran text under a recording it does not match, which today means any riwayah other than Hafs.
- False ayah highlighting caused by invalid timing or an independent clock.
- Playback tied to a disposable screen lifecycle.
- A player bar missing from any screen, or showing state the engine did not report.
- Lost history or collections, an unsafe resume offset or playback of the wrong recording.
- Missing native media controls or interruption handling.
- A primary flow that cannot recover from a transient network failure.
- A supported platform missing a v1 feature without an explicit product-scope change.
- An inaccessible primary action, an unreadable scaled layout, or text that fails contrast over a translucent material.
- An inert control advertising a later feature.
