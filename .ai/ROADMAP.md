# Tilawa roadmap

Updated 2026-12-28. Tilawa helps people find a particular recitation, listen without interruption and return to the right place. [Product](PRODUCT.md) defines v1. The [product](PRODUCT_PLAN.md) and [technical](TECH_PLAN.md) plans track delivery.

## Committed for v1

**Next milestone — five-platform release validation (P11 and T8).** Android and iOS now implement the [mobile listening journey](verification/parity.md#mobile-first-journey). T4 and T5 remain open until the installed apps pass acceptance.

1. **Catch regressions on all five platforms.** Hosted CI now builds and tests Android (`ci-android.yml`) and iOS (`ci-apple.yml`) alongside the desktop and Quran content checks. Run the Android instrumentation tests on a hosted emulator, since the lane only builds them today. Compare the mobile players with the updated desktop favorite button and surah display. Verify that recording selection, bilingual search, queue edits and safe resume behave consistently.
2. **Finish device testing and signing.** On both mobile platforms, test calls, headset disconnection and physical tablet layouts. Check Arabic keyboard input on Android and Lock Screen controls, background auto-advance and offline recovery on iOS. Verify what each app sends to Sentry after consent and that sending stops after withdrawal. Sign the release candidates.
3. **Validate installed packages.** Run the [release checklist](verification/release-checklist.md) in English and Arabic on all five targets. Include macOS and Linux network recovery, Linux sleep and wake, and clean installs and upgrades. Record results by build in the [platform matrix](verification/parity.md#platform-matrix) before closing P11 and T8.

## Candidates after P11 and T8

The order below guides research and planning. No release date or implementation is promised. Keep speculative controls and infrastructure out of v1.

### Listening controls

Repeat Surah shipped early on 2026-12-19 as a session-only player toggle. Try **Stop after this surah** in the queue or player menu next. Limit it to the current session. Then consider a sleep timer. Define manual skip, queue edits, interruptions and reset behavior before adding controls. Only persist preferences listeners deliberately choose to keep.

### P9 offline listening

The owner scheduled this ahead of P11 and T8, and it is built on all five platforms on the `feat/offline-downloads` branch (2026-12-28). Surahs, recordings and collections download from the reciter page, collections and the reciter card menu. Downloads sits in the library, and the storage limit in Settings. The [plan](PRODUCT_PLAN.md#p9--offline-downloads-and-storage) lists the open checks, chiefly a physical Android phone and the installed packages.

### YouTube to M4A import

**Desktop only, decided by the owner on 2026-12-28.** Android and iOS will not get it. The importer runs a pinned desktop helper, which iOS cannot start and Android cannot run as a downloaded binary. An on-device extractor would bundle an interpreter or a GPL library, and neither store accepts a YouTube downloader. Mobile keeps catalog downloads.

Built on macOS, Windows and Linux as **Library → Imports** on the same branch. Paste one YouTube link and save the original AAC-LC audio in an M4A file for offline listening without re-encoding. If the video has no compatible audio stream, explain why it cannot be imported. It reuses P9’s file validation, storage accounting and offline playback. Keep personal imports until the listener explicitly deletes them.

Imports work in Favorites, collections, the queue and History with resume. The tools install on the first import, which keeps the app small. Before distribution, verify authorization per channel: YouTube’s terms restrict downloading. See the [design and as-built notes](../design/youtube-import.md) and the [open checks](PRODUCT_PLAN.md#youtube-to-m4a-import-desktop-only).

### P5 focused listening and reading

Require [recording and timing compatibility](decisions/timing-compatibility.md) before synchronized features. Consider repeat for an āyah or range, with count and pause controls. Offer an optional reader from the expanded player. Opening or dismissing it must preserve playback. Library bookmarks reopen the reader at the saved āyah and playback position. Keep focus mode, independent text size and dark appearance in the reader.

Use accessible reflowing Unicode text first, with one row per āyah. Highlight the whole row so no style boundary falls inside a word. Choose the text and its font as one matched pair. Each published text is encoded for a specific font, and a mismatch draws wrong marks without a missing glyph.

The [reader research](research/quran-text-reader.md) of 2026-12-24 recommends the King Fahd Complex Hafs verse text with its own Uthmanic Hafs font, both unmodified from the same package. Two checks come before any reader screen. Confirm the terms that ship inside the package, since the research read them only from archived pages and the Complex's site is unreachable outside Saudi Arabia. Then render a fixed set of difficult āyāt on all five platforms and compare them with a printed Madinah Mushaf. If either check fails, use Tanzil Uthmani 1.1 with the design system's [Amiri Quran](https://github.com/aliftype/amiri) under [SIL OFL 1.1](https://github.com/aliftype/amiri/blob/main/OFL.txt), keeping Scheherazade New as the alternate, and accept that sukun and the silent-letter ring look alike.

Record a named publisher, package and checksum for the bundled text before displaying it, since its exact upstream is not recorded today. Verify once that the text holds no code point the font lacks, then pin both files by hash in the content check. Never normalize the text. Give screen readers a plain-spelling text when the display encoding reuses code points. Verify Arabic shaping, scaling and license notices. Only display compatible text, which means Hafs recordings at first. Reserve the Audio only label for that distinction.

The reader research also holds the behaviour every design keeps and the [delivery steps](research/quran-text-reader.md#delivery-steps). The owner chose the [design](research/quran-text-reader.md#chosen-design) on 2026-12-25, and the reader was built on all five platforms the same day on the `feat/quran-reader` branch. Both package checks passed in practice: the terms were read from the font itself, and the pair renders on all five platforms. The [open checks](research/quran-text-reader.md#7-check-parity-and-close) remain, chiefly a fluent reader's comparison with a printed Madinah Mushaf. Āyah repeat, bookmarks and focus mode stay proposals.

### Questions for listener research

- Can listeners who know the surah first find a recording easily? Try surah-first discovery in search before adding a destination.
- Does Home's Continue listening and Recently played bring people back faster than History did? Watch whether anyone needs to hide them on a shared display.
- Would a local library export and restore solve backup needs without an account?

Use voluntary feedback and observed usability sessions. Keep listening activity out of telemetry.

### Unscheduled

- Verify seamless transitions between separate surah files before promising them.
- Consider Quran text search, copy and share with citations, translations and tafsir only after the reader proves useful.
- Additional riwayah text packs need timing numbered in each riwayah's own verse division, because āyah counts and boundaries differ from Hafs. The King Fahd Complex publishes verified text for eight riwayat.
- Tajweed colours wait for an annotation set verified against the shipped text and a colouring method that keeps shaping intact on all five platforms. IndoPak script waits for a font Tilawa may distribute.
- Exact fixed-page Mushaf rendering would need one verified page set, matching āyah bounds and an accessible Unicode representation. Page images or per-page fonts add 18–198 MB per edition.
- Add providers or a Quran Foundation token broker only for demonstrated coverage gaps. Its developer terms of 2026-11-20 forbid a bundled copy of its text, so it cannot supply the reader. Consider accounts and synchronization only for demonstrated cross-device needs.

Word-level synchronization remains permanently excluded. See [Listening first](decisions/listening-first.md).
