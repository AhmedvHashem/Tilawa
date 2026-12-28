# Version 1 product implementation plan

Use the [product specification](PRODUCT.md) for current scope and the [technical plan](TECH_PLAN.md) for T0–T8 dependencies. See the [platform baseline](README.md#platform-status) before starting work. P5 and P9 keep their IDs, and both were built ahead of P11.

## Delivery policy

- Establish each shared behavior on macOS first. Continue desktop correctness, accessibility and release work while prioritizing the [mobile first journey](verification/parity.md#mobile-first-journey).
- Treat macOS as the reference for feature meaning, content and states.
- Translate that behavior to native platform patterns rather than copying macOS layout.
- Ship no visible control without working behavior.
- Keep later features out of v1 implementation and design work.
- Prefer one complete reciter-to-playback journey over partial catalog-wide coverage.
- Build the listening chain before the library destinations that decorate it.
- Do not start fixed-page Mushaf or translation work during v1; word-level timing is permanently out of scope.

## Product increment map

```text
P0 Lock v1 content and interaction contract
└── P1 Reciter discovery
    └── P2 Recording selection
        └── P3 Edition surah browsing
            └── P4 Continuous playback and the persistent player bar
                ├── P6 Library search and filtering
                ├── P7 Recently played and resume
                ├── P8 Collections and favorites
                └── P9 Offline downloads, then YouTube import on desktop
P10 Accessibility and failure recovery across every increment
P11 Five-platform release parity after all in-scope increments
```

P5 (reader) and P9 (downloads) were deferred on 2026-11-23. The owner scheduled P5 on 2026-12-25 and P9 on 2026-12-28, both ahead of P11. P6 to P8 use the T2 store. Desktop interop smoke tests now exercise cross-process persistence. Hosted CI evidence and mobile verification remain open.

## P0 — Lock the v1 product contract

The redesign reopened P0 on 2026-09-22. Bookmark decisions here are historical and remain deferred. The interaction contract covers the library screens, persistent player bar and General settings.

Outcome: implementation teams share one product contract.

Tasks:

- [x] Record the bundled Quran text edition, historical source attribution, revision, checksum and display name; retain the owner-confirmed free license for use as-is (2026-09-21).
- [x] Define the initial rule: bundled text is Hafs only (`rewaya_id = 1`); unknown and other provider riwayat stay audio-only.
- [x] Verify the featured-reciter names and preferred editions against live provider data without guessing IDs (2026-09-15; see confirmed content inputs).
- [x] Define canonical English and Arabic terminology in the product specification.
- [x] Define the v1 labels and offline states.
- [x] Confirm that untimed audio remains fully playable with no highlighted ayah.
- [x] Define compact, expanded and desktop arrangements in the canonical screens and platform expression checklist.
- [x] Adopt the redesign as the canonical macOS direction and record it under Design source (2026-09-22).
- [x] Define Verse Sync (مزامنة الآيات) and Full Audio (تلاوة كاملة) as edition capabilities. A specific surah still needs valid timing.
- [x] Keep local History until removed or cleared, with one entry per track and no age or count cap.
- [x] Verify the latest-position rule for partial replay, completion and revision changes in shared tests and the [desktop smoke tests](verification/parity.md#isolated-desktop-checks). Keep device journeys in P7.
- [x] Define [Play All](PRODUCT.md#playback-queue) for an edition and a collection. Shuffle was removed on 2026-12-14.
- [x] Adopt the v1 Arabic terms in the product table. Desktop resource checks cover both capability labels, History and Resume. Check the remaining strings in context during P10.

Acceptance:

- The content manifest inputs are known.
- Every v1 control maps to a real v1 behavior.
- Each screen has approved content, loading, empty, offline, unavailable and error states.
- No later feature is needed to complete the primary journey.

See the [terminology and state contract](PRODUCT.md#terminology-and-state-contract) and [confirmed content inputs](PRODUCT.md#confirmed-content-inputs).

Technical dependency: T0 and the content portion of T1.

## P1 — Reciter discovery

Outcome: a user can reliably find and select a human reciter.

Tasks:

- [ ] Present featured reciters first without hiding the rest of the catalog.
- [ ] Show the reciter's name in the interface language with calligraphic artwork.
- [ ] Show a Verse Sync badge on a reciter with an edition advertising compatible timing.
- [ ] Show the shown-of-total count beside the section header.
- [ ] Use a native grid where space supports it and a native list or adaptive grid where it does not.
- [ ] Build the sidebar with its destinations, its Library group of Favorites and collections, and live counts.
- [ ] Give each interactive item clear hover, focus, pressed and selected behavior appropriate to the platform.
- [ ] Provide initial loading, successful content, empty catalog, offline failure and retry states.
- [ ] Preserve the latest selection when a stale request completes.
- [ ] Make the complete list reachable by keyboard, touch, pointer and screen reader.

Acceptance:

- Selecting a reciter always opens that reciter's details.
- A failed first request can be retried without relaunching.
- Reciter names remain readable at supported text sizes.
- Featured ordering is editorial data, not hard-coded UI duplication.
- Sidebar counts match the real contents of each destination.

Technical dependency: T1, followed by the relevant platform phase.

## P2 — Recording selection

Outcome: a user understands and selects the precise recitation they will hear.

Tasks:

- [ ] Show the cover with the reciter's gold calligraphy and name in the interface language, and the country and dates when curated.
- [ ] Show one tab per riwayah and a chip per recording, Ḥafṣ ʿan ʿĀṣim · Murattal first and open for unfiltered visits when available, then by riwayah and style.
- [ ] Show available-surah count and one exclusive capability badge for the open recording.
- [x] Remove placeholder biographies from all desktop apps. Keep metadata hidden until curated.
- [ ] Label the default recording "Default".
- [ ] Offer Play: the open recording from its first available surah.
- [ ] Show a one-recording reciter with a riwayah heading above the recording summary and surahs.
- [ ] Explain unavailable or incompatible content without exposing provider implementation details.
- [ ] Return naturally to the reciter library using the platform's navigation convention.

Acceptance:

- Selecting a tab shows its surah list in place.
- Show only Verse Sync or Full Audio. An invalid surah map suppresses the lens.
- No selection can generate playback for a surah absent from that edition.

Technical dependency: T1, followed by the relevant platform phase.

## P3 — Edition surah browsing

Outcome: a user can see and start any surah of the open recording on the reciter page.

Tasks:

- [ ] Show the tabs above the surah list, scrolling with the page, with arrow keys between tabs.
- [ ] Use headerless rows in muṣḥaf order with localized names, number, ayah count and available duration.
- [ ] Load the remaining surahs of a long edition progressively without blocking the first screen.
- [ ] Provide play all.
- [ ] Distinguish advertised edition timing from a validated surah map.
- [ ] Provide mushaf-order sorting and surah search inside the edition.
- [ ] Provide loading, empty, unavailable and retry states.

Acceptance:

- Every listed surah either starts playback or explains why it cannot.
- Phones show the same information as a native list without a horizontal table.

Technical dependency: T1 and T3, then T4 to T7.

## P4 — Continuous playback and the persistent player bar

Outcome: continuous listening works as one stable, native activity that survives all navigation.

Tasks:

- [ ] Make the player bar present on every screen.
- [ ] Show the current surah, reciter and observed playback state in the bar.
- [ ] Load one continuous file for the selected surah.
- [ ] Implement play/pause, previous, next, seek, elapsed time, duration and volume.
- [ ] Show a plain whole-surah scrubber for every recording, and a separate interactive āyah lens when valid timing is available.
- [ ] Show the ayah position for a timed recording, and none for an untimed one.
- [ ] Keep playback running while navigating anywhere in the application.
- [ ] Implement play all for an edition and a collection.
- [ ] Show preparing, buffering, playing, paused, interrupted, ended and failed states from the actual player.
- [ ] Continue to the next available surah after completion.
- [ ] Expose now-playing information and transport controls through the native operating-system surface.

Acceptance:

- Playback does not create gaps between ayat by switching files.
- Changing screens never destroys playback.
- The interface never says "playing" merely because the play button was pressed.
- Previous and next never select an unavailable surah.

Technical dependency: T1 and T3, then T4 to T7.

## P5 — Read-along reader

Built on all five platforms on 2026-12-25, on the `feat/quran-reader` branch. The [reader research](research/quran-text-reader.md) holds the findings, the behaviour every design keeps and the [delivery steps](research/quran-text-reader.md#delivery-steps) with their results. The [parity log](verification/parity.md#read-along-reader-2026-12-25) holds the evidence. The [roadmap](ROADMAP.md#p5-focused-listening-and-reading) keeps the wider scope.

- [x] Land the King Fahd Complex text and font, pinned by hash.
- [x] Guard the text in the shared core so only a verified recording gets it.
- [x] Build the reader on macOS, iOS, Android, Windows and Linux.
- [ ] A reader fluent in Quranic Arabic compares the captures with a printed Madinah Mushaf.
- [ ] Listen to each platform's screen reader read a row.
- [ ] Run the reader on a physical iPhone and a physical Android phone.

## P6 — Library search and filtering

Outcome: a user finds any entity in the library by name.

Tasks:

- [ ] Search reciters, edition surahs, history and collection items.
- [ ] Match English names, Arabic names and transliterations using normalized text.
- [ ] Keep display text verbatim and never normalize what is shown.
- [ ] Filter reciters by riwayah, recitation style and Verse Sync, with combining filters.
- [ ] Preserve a matching edition for Open and Play. Preserve filters on Back and honor direct links.
- [ ] Clear all filters in one action.
- [ ] Show a no-results state that is visually distinct from a failure state.
- [ ] Keep search responsive while a catalog request is still running.

Acceptance:

- An Arabic query and an English query find the same reciter.
- No result is a no-results state, never an error or an empty screen.
- Clearing the filters restores the full catalog without a new request failure.

Technical dependency: T1 and T2, then the relevant platform phase.

## P7 — Recently played and resume

Outcome: a user returns to what they were listening to.

Desktop behavior is implemented. See [restart and recovery evidence](verification/parity.md#isolated-desktop-checks). The boxes below cover all five targets.

Tasks:

- [ ] Record a session per recording edition and surah.
- [ ] Store the latest position, duration, derived ayah and last-played time. Show position, duration and a progress bar based on the most recent saved position.
- [ ] Update an existing session on replay instead of adding a duplicate.
- [ ] Show the continue-listening card with the stopped position, remaining time and a resume action.
- [ ] Group history by day, newest first, with a session count.
- [ ] Remove one session, and clear the whole history.
- [ ] Survive application restart.

Acceptance:

- Resume restores the latest safe position. A completed listen followed by a partial replay offers the replay. Changed audio never inherits a stale seek.
- Stopping mid-surah, quitting and relaunching still offers the correct resume point.
- Clearing history removes every durable record, not only the visible list.

Technical dependency: T2, then the relevant platform phase.

## P8 — Collections and favorites

Outcome: a user keeps chosen recitations together.

Tasks:

- [ ] Provide a pinned Favorites collection that cannot be renamed, reordered or deleted.
- [ ] Keep reciters in Favorites, by id with a name snapshot, from the reciter page or a reciter card.
- [ ] Create, rename, reorder, edit and delete user collections.
- [ ] Add and remove recordings, and keep a user collection's manual order.
- [ ] Store a collection item as edition plus surah, never as a bare surah number.
- [ ] Show per-collection item and reciter counts.
- [ ] Keep an item visible and clearly unavailable when its recording leaves the catalog.
- [ ] Survive application restart.

Acceptance:

- Playing a collection plays its items in its manual order.
- A collection and its order survive restart.

Technical dependency: T2, then the relevant platform phase.

## P9 — Offline downloads and storage

Built on all five platforms on 2026-12-28, on the `feat/offline-downloads` branch, ahead of P11 and T8 by the owner's decision. The [design](../design/offline-downloads.md) holds the behaviour and the as-built notes. The [parity log](verification/parity.md) holds the evidence.

- [x] Save a surah, a recording or a collection from the exact edition chosen, with pause, resume, cancel and retry.
- [x] Check each file's size and checksum before it counts as saved, and resume an interrupted transfer after a relaunch.
- [x] Play saved surahs from their files, and stop a queue at the first unsaved surah offline with Play Downloaded.
- [x] List saved and running surahs under Downloads, with totals, a storage limit and removal.
- [ ] Run downloads on a physical Android phone, including Doze and a transfer waiting for Wi-Fi.
- [ ] Confirm downloads in the installed release of every platform.
- [x] Measure a 114-surah batch and a large library on the desktops against the [design's targets](../design/offline-downloads.md#delivery-and-acceptance).
- [ ] Measure launch and a 114-surah batch on an Android phone and an iPhone.

### YouTube to M4A import, desktop only

The owner limited this to macOS, Windows and Linux on 2026-12-28. See the [roadmap](ROADMAP.md#youtube-to-m4a-import) for the reason and the [design](../design/youtube-import.md) for the behaviour.

- [x] Save one video’s original AAC-LC audio as a local M4A file without transcoding, with an editable title, optional reciter and optional collection, and with progress, cancellation and retry.
- [x] Validate the container, codec, duration, decoding and seeking before saving, and leave no partial file or broken library entry on failure.
- [x] Verify duplicate detection, Favorites, History and the queue. Removing the import tools leaves the M4A file playable.
- [x] Measure tool and recording storage separately.
- [ ] Test on clean installs: Linux package dependencies, a full import inside the Flatpak app and Windows N.
- [ ] Test a long recording, a full disk during an import, and media keys and MPRIS with an import.
- [ ] Verify authorization and packaging for each distribution channel.

## P10 — Accessibility and failure recovery

Outcome: the whole product remains understandable and operable beyond the happy path.

Tasks:

- [ ] Provide accessible names, roles, state and value for every interactive control, including the player bar's seek control.
- [ ] Preserve logical focus order in RTL and LTR interface contexts.
- [ ] Support native text scaling without clipping player metadata, row content or controls.
- [ ] Support keyboard operation on desktop and external-keyboard operation where expected on mobile.
- [ ] Announce loading completion and playback failure.
- [ ] Verify text contrast over every translucent material in both the light appearance and the platform's increased-contrast setting.
- [ ] Make retry available for recoverable catalog, edition, timing and playback failures.
- [ ] Preserve cancellation so navigating away does not produce a delayed error or stale screen.
- [ ] Use respectful, plain-language error copy without exposing URLs, exception names or provider internals.

Acceptance:

- Every acceptance-journey step completes with the platform screen reader.
- The desktop journey completes without a pointer.
- Large text does not hide the selected reciter, edition or primary playback control.
- Reduced-transparency and increased-contrast settings keep every label readable.
- A recoverable failure never requires an application restart.

Technical dependency: included in T3 to T8, not deferred to a post-v1 cleanup phase.

## P11 — Five-platform release parity

Outcome: users receive the same Tilawa v1 product through five native experiences.

Use the [release checklist](verification/release-checklist.md) and [evidence log](verification/parity.md). Earlier passes cover only the builds tested.

- [ ] Record the macOS reference journey and state screenshots after the in-scope P1–P10 increments pass.
- [ ] Verify equivalent Android behavior on compact and expanded widths.
- [ ] Verify equivalent iOS behavior on iPhone and iPad layouts.
- [ ] Verify equivalent Windows behavior from the installed x64 package.
- [x] Verify equivalent Linux behavior from the installed x64 Flatpak.
- [ ] Compare labels, catalog ordering, content identity, selected edition, capability badges and error meanings across platforms.
- [ ] Verify that history and collections survive restart on every platform.
- [ ] Verify each platform uses native navigation and controls rather than macOS-shaped replacements.
- [ ] Close every v1 parity gap or remove the unsupported feature from all v1 applications.

Acceptance:

- Every step in the version 1 acceptance journey passes on all five platforms.
- All version 1 feature-list checkboxes are supported by evidence.
- Quran text and content validation and licenses are complete.
- No later-feature control is visible.

Technical dependency: T8.
