# Tilawa roadmap

Updated 2026-12-19. Tilawa helps people find a particular recitation, listen without interruption and return to the right place. [Product](PRODUCT.md) defines v1. The [product](PRODUCT_PLAN.md) and [technical](TECH_PLAN.md) plans track delivery.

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

Move this ahead of extra playback controls if listener feedback shows unreliable connectivity routinely interrupts listening. Start with individual surahs, then recordings and collections. Put Downloads in the library and storage limits in Settings. The disabled Download buttons on the reciter page and collections, and in the reciter card menu, become its entry points. Prove local playback after restart, interrupted transfer recovery, file identity and checksums, and reconciliation of reported usage against bytes on disk.

### YouTube to M4A import

Follow P9 file downloads with **Library → Imports**. Paste one YouTube link and save the original AAC-LC audio in an M4A file for offline listening without re-encoding. If the video has no compatible audio stream, explain why it cannot be imported. Reuse P9’s file validation, storage accounting and offline playback. Keep personal imports until the listener explicitly deletes them.

Support Favorites, collections, the queue and History with resume. Verify decoding, seeking and offline resume on all five platforms. Assess optional installation of the import tools to keep the initial app small. See the [design proposal](../design/youtube-import.md).

### P5 focused listening and reading

Require [recording and timing compatibility](decisions/timing-compatibility.md) before synchronized features. Consider repeat for an āyah or range, with count and pause controls. Offer an optional reader from the expanded player. Opening or dismissing it must preserve playback. Library bookmarks reopen the reader at the saved āyah and playback position. Keep focus mode, independent text size and dark appearance in the reader.

Use accessible reflowing Unicode text first. Confirm the bundled font and verify Arabic shaping, scaling and license notices. The redesign favored Scheherazade New while the original choice was [Amiri Quran](https://github.com/aliftype/amiri) under [SIL OFL 1.1](https://github.com/aliftype/amiri/blob/main/OFL.txt). Resolve this during P5. Only display compatible text. Reserve the Audio only label for that distinction.

### Questions for listener research

- Can listeners who know the surah first find a recording easily? Try surah-first discovery in search before adding a destination.
- Does Home's Continue listening and Recently played bring people back faster than History did? Watch whether anyone needs to hide them on a shared display.
- Would a local library export and restore solve backup needs without an account?

Use voluntary feedback and observed usability sessions. Keep listening activity out of telemetry.

### Unscheduled

- Verify seamless transitions between separate surah files before promising them.
- Consider Quran text search, copy and share with citations, additional riwayah text packs, translations and tafsir only after the reader proves useful.
- Exact fixed-page Mushaf rendering would need one verified page set, matching āyah bounds and an accessible Unicode representation.
- Add providers or a Quran Foundation token broker only for demonstrated coverage gaps. Consider accounts and synchronization only for demonstrated cross-device needs.

Word-level synchronization remains permanently excluded. See [Listening first](decisions/listening-first.md).
