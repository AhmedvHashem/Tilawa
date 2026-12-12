# Desktop parity — macOS to Windows and Linux

The original source audit used `3acb752`. The tables now include the desktop implementation in `3586e6d` and the follow-up fixes reviewed on 2026-12-12. The G section tracks outstanding verification.

macOS is the behavioral baseline. Match its capabilities, content hierarchy and states using native WinUI 3 and GTK 4/libadwaita controls.

## Handoff for implementation models

> Work on the assigned platform, phase and gap IDs below. Read [AGENTS.md](../AGENTS.md), [PRODUCT.md](PRODUCT.md) and [TECH.md](TECH.md). Compare the relevant macOS implementation with the current port. Keep macOS unchanged. Preserve native conventions, virtualization, cancellation, accessibility, localization, opt-in diagnostics, updates and background playback.
>
> The existing shared Kotlin contracts appear sufficient. Explain any necessary shared change and its impact on the other ports. Follow the repository's setup and verification workflow. Report which IDs were addressed, which checks passed, what remains unverified and any remaining gaps. Update the relevant parity documentation with platform-specific evidence.

Start with [the implementation plan](#implementation-plan). Phases 1 and 4 can begin independently. Each gap ID is stable across the two ports.

## Implementation evidence — 2026-12-12

The initial port in `3586e6d` included the shared `splitVariant` correction and the native desktop changes. The follow-up changes below leave macOS and the shared core unchanged.

| Scope | Follow-up result | Evidence |
|---|---|---|
| Linux A17, B10, D4, E3 | Explicit Play starts or continues playback. Direct controls still toggle. Profile and collection activation uses that source’s queue. | In an isolated GTK session, invoked Play through AT-SPI on Continue, the player and Now Playing. MPRIS stayed Playing after each and switched to Paused on the direct button. Double-clicking the same recording as the last Favorite changed CanGoNext from true to false. |
| Linux B2, B3, B6, B7, D9 | Headerless collections, number on resting rows, primary title priority and whole Arabic titles when space permits. | Inspected Favorites and History. Opening the queue hid the longer secondary title without truncating Al-Baqarah. Closing it restored the Arabic title. Dragging the first Favorite below the second reversed the two rows. |
| Windows A7, A16, G4 | UI Automation adjusts by timing occurrence. The lens and scrubber read one pending seek from the playback clock. | Native tests cover repeated verses, gaps, the lead-in, successive paused seeks, stale samples and track changes. Live Narrator adjustment and switching seek controls on a paused stream still need verification. |
| Windows B2, C9 | Full-row hover and keyboard focus reveal the control. Filtering hides grips and disables dragging. | Signed-in Windows captures show numbered rows, no grips after filtering Favorites and restored grips on clearing the search. |
| Both C3, C4, G7 | The native runners now reopen an isolated store in a child process. | Add A, B, C, move A above C, reopen and verify A, C, B. Add D and verify D, A, C, B. |

Both native builds and interop smoke tests passed. The Windows runner reported 41 assertions and Linux reported 20. Each runner counts its child-process result as one assertion. String synchronization and content integrity passed for all 114 chapters and 6,236 verses. Flatpak smoke passed with a D-Bus warning at shutdown. The install also warned that the GNOME 49 runtime is out of support.

The original checks included macOS smoke, 55 shared tests each on macOS and Linux, and accessibility tree checks on Windows and Linux. The remaining live checks are listed in G. The Linux sleep handler still has no logind delay inhibitor.

## Git references

| Commit | Change | Windows | Linux |
|---|---|---|---|
| `b14ba57` | Pause before system sleep | Ported (`PowerManager`) | Ported (`PrepareForSleep`) |
| `1a953b7` | Surah pager, player bar and āyah lens | Ported (Phases 2–3) | Ported (Phases 2–3) |
| `1a953b7` | Shared reciter filters and gold artwork | Present | Present |
| `f42ef1b` | Unified reciter profile and recording selection (+ shared `splitVariant` fix) | Ported | Ported |
| `d2e4a48` | Āyah medallion rendering correction | Ported | Ported |
| `5cde073` | Linux virtualization, idle wakeups and startup improvements | — | Preserved |
| `14e56ea` | Unified surah rows, Favorites ordering and naming cleanup | Ported (Phases 4–5) | Ported (Phases 4–5) |
| `e959bdf` | Windows reciter profile port | Present | — |
| `3acb752` | Linux reciter profile port | — | Present |

Both ports already have unified reciter profiles. Build on them. The earlier separate recording screen is obsolete.

## Gap inventory

**D** means the product documentation tracks the gap. **U** means the implementation comparison exposed a further difference. **P** means partial implementation or a behavior that needs runtime confirmation. A platform marked aligned or present only needs regression coverage for that entry.

### A. Playback and player bar

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| A1 | Time rule above controls, conditional āyah lens below | Ported | Ported | D |
| A2 | Standalone leading Play/Pause | Ported | Ported | D |
| A3 | Centered surah pager with fixed control positions | Ported | Ported | D |
| A4 | Faded calligraphy names the queued neighbors | Ported | Ported | D |
| A5 | Clickable current calligraphy and localized byline | Ported | Ported | D |
| A6 | Plain whole-surah scrubber for every recording | Ported | Ported | D |
| A7 | Interactive āyah lens with centered medallion | Ported | Ported | D |
| A8 | Independent Previous/Next Āyah controls | Ported | Ported | D |
| A9 | Shorter player without timing | Ported | Ported | D |
| A10 | Speaker shows level and opens a volume slider | Dynamic glyph + flyout slider | Native volume popover | D |
| A11 | Main Previous/Next navigates surahs | Ported | Ported | D |
| A12 | Previous restarts after three seconds | Ported | Ported | D |
| A13 | System media controls navigate surahs | Ported (SMTC) | Ported (MPRIS) | D |
| A14 | Separate keyboard commands for surahs and āyāt | Ported (`Ctrl+Shift+Left/Right`) | Ported (`Ctrl+Shift+Left/Right`) | D |
| A15 | Next disabled at queue end | Ported | Ported | D |
| A16 | Drag previews, release seeks, target stays visible until confirmed | Ported | Ported | D |
| A17 | Current recording context menu in player | Present | Ported | D |
| A18 | Pause before sleep and suppress pending autoplay | Ported (`PowerManager`; real S0ix unverified) | Ported (`PrepareForSleep`; physical sleep unverified) | P |

**Sources** · [macOS player](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/PlayerBar.swift) · [lens](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/AyahLens.swift) · [transport](../Tilawa/macosApp/Sources/TilawaMac/Playback/NowPlaying.swift) · [commands](../Tilawa/macosApp/Sources/TilawaMac/App/TilawaMacApp.swift) · [Windows player](../Tilawa/windowsApp/Shell/PlayerBar.cs) · [transport](../Tilawa/windowsApp/Playback/NowPlaying.cs) · [SMTC](../Tilawa/windowsApp/Playback/PlaybackController.cs) · [Linux player](../Tilawa/linuxApp/PlayerViews.cs) · [transport](../Tilawa/linuxApp/Playback.cs) · [MPRIS](../Tilawa/linuxApp/Mpris.cs)

### B. Shared surah rows

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| B1 | Consistent configurable row across profiles, History, collections and queue | Aligned (`VirtualSurahRow`) | Aligned (`SurahRow` + `QueueRowHolder`) | D |
| B2 | Number becomes Play/Pause on hover | Ported | Ported | D |
| B3 | No table column headers | Aligned | Aligned | D |
| B4 | Consistent current-track highlight and playing indicator | Ported | Ported (`PlayingBars`) | D |
| B5 | Direct favorite heart on non-queue rows | Present | Ported (synced with profile heart) | D |
| B6 | Surah name gets width priority over reciter | Aligned | Aligned | D |
| B7 | Show secondary Arabic surah name whole or omit it | Aligned (`WholePairPanel`) | Ported (`SecondarySurahName`) | D |
| B8 | Independently clickable reciter and recording names | Ported | Ported | D |
| B9 | Recording names include distinguishing variant | Ported (`splitVariant` core fix) | Ported (`RecordingDisplayName` + core fix) | D |
| B10 | Single-click selects, double-click plays, direct button toggles current track | Aligned | Aligned | D |
| B11 | Accessible row actions and selected-state announcements | UIA `unnamed=0` | AT-SPI `unnamed=0` | D |

**Sources** · [macOS SurahRow](../Tilawa/macosApp/Sources/TilawaMac/Features/Library/SurahRow.swift) · [Windows rows](../Tilawa/windowsApp/Ui/SurahRow.cs) · [Windows links and menus](../Tilawa/windowsApp/Ui/Views.cs) · [Linux rows](../Tilawa/linuxApp/PlayerViews.cs) · [Linux profile hover styles](../Tilawa/linuxApp/layout.css)

### C. Collections and Favorites

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| C1 | Drag-reorder favorite recitations | Ported | Ported | D |
| C2 | Move Up and Move Down in Favorites | Ported | Ported | D |
| C3 | Manual Favorites order survives restart | Verified in `TilawaWindowsTests` | Verified in `TilawaLinuxTests` | D |
| C4 | New favorites appear first while preserving manual order | Ported | Ported | D |
| C5 | Canonical collection column order | Ported | Ported (`CollectionColumns` + 34px spacers) | D |
| C6 | Āyah count beside duration | Ported | Ported | D |
| C7 | Distinct Riwayah and Recording columns | Ported | Ported | D |
| C8 | Added follows duration | Ported | Ported | D |
| C9 | Disable dragging while filtering | Ported | Ported | D |
| C10 | Disable already-added destinations in Add to Collection | Present | Ported | D |
| C11 | Hero counts distinct reciters represented by recordings | Aligned | Ported | D |
| C12 | Relative Added and Updated dates | Aligned | Ported (`Names.RelativeDate`) | D |
| C13 | Sidebar drag-reordering of user collections | Ported (`MainWindow.xaml.cs`) | Present | D |
| C14 | Favorite reciter tiles show available styles | Present | Ported | D |

**Sources** · [macOS collections](../Tilawa/macosApp/Sources/TilawaMac/Features/Collections/CollectionView.swift) · [sidebar](../Tilawa/macosApp/Sources/TilawaMac/App/Sidebar.swift) · [Windows collections](../Tilawa/windowsApp/Pages/LibraryPages.cs) · [sidebar](../Tilawa/windowsApp/MainWindow.xaml.cs) · [Linux collections](../Tilawa/linuxApp/SavedPages.cs) · [sidebar](../Tilawa/linuxApp/MainWindow.cs) · [shared store](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/LibraryStore.kt)

### D. History and resume

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| D1 | With nothing loaded, continue newest session below 98% heard | Aligned | Ported | D |
| D2 | Ignore sessions of one second or less | Aligned | Ported | D |
| D3 | Sync badge on timed Continue card | Aligned (`Waveform` + `Sync` tag; UIA verified) | Ported (`Verse Sync` badge) | D |
| D4 | Recording actions menu on Continue card | Present | Ported (includes `Play`) | D |
| D5 | Timed position shows Āyah X of Y and time left | Aligned | Ported (`Stopped at {0}` + `duration > position` guard) | D |
| D6 | History rows show progress track and heard percentage | Ported | Ported | D |
| D7 | Relative and contextual timestamps | Aligned | Ported | D |
| D8 | Linked recording name includes variant | Ported | Ported | D |
| D9 | Secondary Arabic surah name in English | Present | Ported | D |
| D10 | History uses shared surah row | Ported | Ported | D |

**Sources** · [macOS History](../Tilawa/macosApp/Sources/TilawaMac/Features/RecentlyPlayed/RecentlyPlayedView.swift) · [Windows History](../Tilawa/windowsApp/Pages/LibraryPages.cs) · [Linux History](../Tilawa/linuxApp/SavedPages.cs) · [Linux session saving](../Tilawa/linuxApp/Playback.cs) · [shared resume rules](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/domain/model/LibraryModels.kt)

### E. Queue

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| E1 | Compact shared surah row | Aligned (`BuildCurrentTrack` + `QueueRow`) | Ported (`QueueRowHolder` + `SurahRow`) | D |
| E2 | Number-to-play hover on upcoming rows | Ported | Ported | D |
| E3 | Recording context actions on current queue item | Ported (`queueInsertion: false`) | Ported | D |
| E4 | Clickable reciter and recording byline | Ported | Ported | D |
| E5 | Surah title opens correct recording and surah | Present | Ported | D |
| E6 | Selectable upcoming rows | Present | Ported (`SingleSelection`) | D |
| E7 | Selected dragged row and visible destination | Native behavior preserved | Preserved | P |
| E8 | Queue metadata includes recording variant | Ported | Ported | D |
| E9 | System media album includes recording variant | Present | Ported (MPRIS) | D |

Both ports already support queue insertion, removal, clearing and reordering. Preserve these operations and use the queue entry ID to distinguish duplicate recordings.

**Sources** · [macOS queue](../Tilawa/macosApp/Sources/TilawaMac/Features/Player/PlaylistQueueView.swift) · [Windows queue](../Tilawa/windowsApp/Shell/QueuePane.cs) · [Linux queue](../Tilawa/linuxApp/PlayerViews.cs) · [MPRIS metadata](../Tilawa/linuxApp/Mpris.cs)

### F. Reciter profiles, catalog and localization

| ID | macOS baseline | Windows | Linux | Type |
|---|---|---|---|---|
| F1 | Reciter names appear in the interface language alone | Ported | Ported | D |
| F2 | Riwayah tabs contain narrator and reader only | Ported | Aligned | D |
| F3 | Cover carries reciter name without repeating it in title bar | Ported | Aligned | D |
| F4 | Overflowing tabs communicate hidden content | Native scrollable control | Native scrollable control | P |
| F5 | Search at trailing side of profile toolbar | Shared title-bar search | GNOME search | P |
| F6 | Clear resets reciter filters and search query | Aligned | Ported | D |
| F7 | Catalog cards show up to three styles in canonical order | Aligned | Ported | D |
| F8 | Fresh profile opens default recording | Aligned | Ported | D |
| F9 | Arabic names remain searchable after secondary text removal | Preserved | Preserved | D |

For F4 and F5, verify discoverability and keyboard access before changing native controls. For F8, distinguish opening a fresh profile from returning to an existing destination stack or following a recording link.

**Sources** · [macOS profile](../Tilawa/macosApp/Sources/TilawaMac/Features/ReciterDetail/ReciterDetailView.swift) · [grid](../Tilawa/macosApp/Sources/TilawaMac/Features/Reciters/ReciterGridView.swift) · [catalog](../Tilawa/macosApp/Sources/TilawaMac/Library/Catalog.swift) · [Windows profile](../Tilawa/windowsApp/Pages/RecordingPages.cs) · [cards](../Tilawa/windowsApp/Pages/RecitersPages.cs) · [Linux profile](../Tilawa/linuxApp/ReciterProfile.cs) · [navigation](../Tilawa/linuxApp/MainWindow.cs) · [filters](../Tilawa/linuxApp/LibraryPages.cs) · [catalog](../Tilawa/linuxApp/Library.cs)

### G. Accessibility and verification

The checks below distinguish automated evidence from outstanding interactive verification.

| ID | Check | Platform | Status (2026-12-12) |
|---|---|---|---|
| G1 | Recheck the dark system accent in dark mode. [TECH.md](TECH.md) reports about 2.2:1 contrast with a dark red accent. | Windows | Unit tested (`ThemeService.EnsureContrast` in `TilawaWindowsTests`); interactive visual check still open |
| G2 | Complete the documented outstanding live Narrator journey. | Windows | Open (UIA sweep passed; live Narrator speech unverified) |
| G3 | Exercise real network loss and recovery in addition to simulated failure. | Windows | Open |
| G4 | Verify screen-reader access to the lens and independent transport commands. | Both | Earlier UIA and AT-SPI sweeps found no unnamed interactive controls. Test the new UIA range with Narrator and confirm spoken navigation with Orca. |
| G5 | Verify keyboard focus, row recycling and reordering. | Both | Linux Favorites drag verified on two rows. Check long lists, focus after recycling and queue dragging on both platforms. |
| G6 | Check RTL layout with the new player, lens and reordered columns. | Both | Inspected Linux Favorites and History in Arabic, plus the earlier timed RTL capture. Windows English captures now work. Windows RTL still needs visual review. |
| G7 | Add native regression coverage for the newly ported behavior. | Both | Passed on [Windows](../Tilawa/windowsTests/Program.cs) and [Linux](../Tilawa/linuxTests/Program.cs), including process restart |
| G8 | Exercise sleep, wake, pending loads and background playback. | Both | Simulated in Phase 1 (`PauseForSleep` / session-bus `PrepareForSleep`); physical hardware sleep/wake open |

Historical phase reports and screenshots are local artifacts under `build/parity/` and `build/screenshots/`. Use the runners below to repeat the checks in a clean checkout.

## Implementation plan

Assign each phase separately per platform. The effort estimates are relative.

| Phase | Work | Gap IDs | Effort | Depends on |
|---|---|---|---|---|
| 1 | Playback semantics and lifecycle | A11–A15, A18, D1–D2, E9 | Medium | — |
| 2 | Player bar and surah pager | A1–A6, A9–A10, A16–A17 | Large | 1 |
| 3 | Interactive āyah lens | A7–A8 | Large | 1, 2 |
| 4 | Shared surah rows and naming | B1–B11, F1–F3 | Large | — |
| 5 | Collections and Favorites | C1–C14 | Medium | 4 |
| 6 | History, queue and catalog | D3–D10, E1–E8, F4–F9 | Medium–large | 4 |
| 7 | Accessibility, verification and documentation | G1–G8 | Medium | 1–6 |

### Phase 1 — Playback semantics and lifecycle

Reference commits `b14ba57` and `1a953b7`.

- Separate Previous Surah, Next Surah, Previous Āyah and Next Āyah. Expose the actual neighboring queue entries. Route system controls and keyboard commands accordingly.
- On Windows, copy verse number, start and end into immutable timing segments before disposing native wrappers. The current transport only keeps start positions. Update SMTC routing.
- On Linux, reuse the existing complete timing segments. Update MPRIS commands, capability flags and album metadata. Align History selection and save thresholds.
- Handle suspend while playing and while loading. Preserve cancellation, retry, buffering and queue state.

**Acceptance**

- At three seconds or earlier, Previous opens the preceding queued surah if one exists. Otherwise it restarts the current surah. After three seconds it always restarts the current surah.
- Next follows the edited queue and stops at its end. Next Āyah stays in the current surah, including at its final timing segment.
- Check main controls, keyboard shortcuts, SMTC and MPRIS with timed and untimed tracks. Sleep during playback and during a pending load. Wake must leave playback paused.
- With no track loaded, a two-hour session with one minute remaining is over 98% heard and should be excluded from Continue. Also test completion followed by replay and an early stop. The shared store keeps the furthest heard fraction. Use it to choose the card and keep the separate shared resume-position rule for completion and revision changes.

### Phase 2 — Player bar and surah pager

Reference commit `1a953b7`.

- Build the plain top scrubber, leading Play/Pause and centered pager. Keep control positions stable as names change. Show queued neighbors in faded calligraphy with hover and press feedback.
- Make the entire current calligraphy row open the recording at its surah. Link the reciter separately. In Arabic, show the reciter alone beneath the calligraphy.
- Preserve native queue access, volume, error and retry controls. Support dynamic height, drag preview and a stable seek target while waiting for the player to confirm the new position.

**Acceptance** — Exercise an empty player, a populated queue with no loaded track, loading, buffering, playback, pause, failure, retry and queue end. Verify neighbor labels after reorder, insertion, removal and Clear.

### Phase 3 — Interactive āyah lens

Reference commits `1a953b7` and `d2e4a48`.

- Draw a sliding rule beneath a fixed center medallion. Mark āyah ends, label them where space permits and highlight the current and hovered regions. Keep the medallion empty during intros, gaps and unlabeled regions.
- Use approximately three logical points per second and zoom short surahs to fit in half the lens. Clicking a number seeks to the start of the āyah it ends. Dragging left advances time. Add separate step buttons, keyboard navigation and accessible adjustable values.
- Reserve space while advertised timing loads, then show the lens only when valid timing arrives. Audio must start independently. Limit redraws to the controls that use the playback clock.

**Acceptance** — Test Al-Fatihah, Al-Baqarah, untimed audio, introductions, gaps, repeated occurrences, missing or invalid timing, rapid track changes and Arabic RTL. Keep transport and time progression left-to-right.

### Phase 4 — Shared surah rows and naming

Reference commit `14e56ea`.

- Build a configurable native row for profiles, Favorites, user collections, History, Now Playing and Up Next. Preserve WinUI recycling and Linux virtualization.
- Implement number-to-play hover, keyboard access, current and selected states, direct favorite actions, contextual menus, responsive sizing and unavailable states.
- Remove secondary Arabic reciter text across the app. Preserve Arabic artwork, searchable names, saved snapshots and secondary Arabic surah names. Use the catalog's variant-aware recording name when available.

**Acceptance** — Switch between recordings of the same surah and recycle rows by scrolling. Verify audio, links, selection and current state against provider, edition and chapter identity. Check narrow layouts and keyboard-only navigation.

### Phase 5 — Collections and Favorites

Reference commit `14e56ea`.

- Use **Surah → Reciter → Riwayah → Recording → Āyāt → Time → Added**. Only Favorites shows Added.
- Keep Favorites pinned and favorite reciters newest-first. Enable manual ordering of favorite recitations by drag and Move Up/Down. Disable dragging during filtering.
- Favorites displays stored items in reverse order. Resolve source and target recording identities against the latest stored list before calling `moveCollectionItem`. The shared store already supports this, so no migration is expected.
- Align duplicate-add menu states, counts, dates and sidebar ordering. Preserve unavailable recordings and skip them during playback.

**Acceptance** — Add A, B and C to Favorites in that order. Expect C, B, A. Move A above C, relaunch, then add D. Expect D, A, C, B. Play All must follow that order. Repeat with keyboard commands, hidden filtered items and an unavailable recording. New items in ordinary collections still append.

### Phase 6 — History, queue and catalog

- Apply compact row variants, add History progress indicators and complete the Linux Continue card. Preserve the live card's exclusion from the History list.
- Restore linked recording bylines and current queue context actions. Keep queue insertion actions out of queue-row menus. Enable Linux queue selection without losing virtualization.
- Align filter clearing, style summaries, fresh profile navigation and recording deep links.

**Acceptance** — Test duplicate queue entries, reordering, filtered collections, changed recording revisions, offline library access and links to specific tabs and surahs. Verify Back returns to the source page and preserves unrelated destination stacks.

### Phase 7 — Verification and documentation

Follow [setup/SETUP.md](../setup/SETUP.md). Edit sources on macOS and run the native checks on their respective hosts.

| Target | Command |
|---|---|
| macOS reference | `./setup/dev-mac.sh` |
| Windows | `.\setup\dev-win.ps1 -Smoke` |
| Linux | `./setup/dev-linux.sh --smoke` |
| Linux Flatpak | `./setup/dev-linux.sh --flatpak-smoke` |
| Windows and Linux screenshots from macOS | `./setup/screenshots.sh` |

If shared code changes, rebuild the native bridges using the runners' `--core` or `-Core` options. Follow [AGENTS.md](../AGENTS.md) for NuGet cache eviction, generated tokens and content integrity checks.

- Run the complete version 1 acceptance journey in [PRODUCT.md](PRODUCT.md). Verify English and Arabic, light and dark themes, system/green/gold accents, narrow and wide windows, high contrast and increased text size.
- Exercise Narrator and Orca, media keys, window close and reopen, sleep and wake, quit, network loss and retry. Check CPU use during playback and idle wakeups.
- Use the signed-in Windows desktop for live visual and audio testing. SSH Session 0 is suitable for headless checks. Capture both remote desktops with the screenshot runner when reviewing visuals.
- Record the tested commit, platform, gap IDs, automated checks, manual results, screenshot locations and outstanding checks. Distinguish implementation completion from runtime verification.

## Suggested distribution across models

| Assignment | Scope |
|---|---|
| Windows A | Phases 1–3, playback and player |
| Linux A | Phases 1–3, playback and player |
| Windows B | Phases 4–6, library and rows |
| Linux B | Phases 4–6, library and rows |
| Independent reviewer | Phase 7 and remaining parity audit |

Coordinate ownership before parallel edits. Linux playback and library work overlap in [PlayerViews.cs](../Tilawa/linuxApp/PlayerViews.cs) and [MainWindow.cs](../Tilawa/linuxApp/MainWindow.cs). Run those tasks sequentially if ownership cannot be separated. Coordinate shared window files and localization resources on each platform.

## Intentional differences to preserve

- Windows notification-area integration and its player-bar queue toggle.
- GNOME background playback without a tray icon. Closing while idle can quit.
- Native navigation, materials, typography, spacing, window chrome and update mechanisms.
- Windows system-owned caption button placement in Arabic.
- Linux runtime translation limitations and availability of language restart controls.
- Existing placeholder country and date metadata shared by the three profiles pending curated data.

Offline downloads, the reader and ayah bookmarks remain outside version 1.
