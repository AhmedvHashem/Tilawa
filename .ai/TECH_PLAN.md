# Version 1 technical implementation plan

Use the [architecture](TECH.md) and [product specification](PRODUCT.md) for current requirements. See the [product plan](PRODUCT_PLAN.md) for P0–P11 and the [platform baseline](README.md#platform-status) for delivery status. See [verification history](verification/parity.md) for dated runs.

The [port alignment plan](PORT_ALIGNMENT_PLAN.md) coordinates work across T1–T8. The [desktop recording journey](verification/parity.md#desktop-recording-journey) established the reference for Android and iOS. Both mobile apps now implement that journey. Finish the outstanding device checks in T4 and T5 and verify all five installed apps in T8, including [offline downloads and desktop imports](PRODUCT_PLAN.md#p9--offline-downloads-and-storage).

## Planning rules

- Deliver one complete user journey before widening catalog or feature scope.
- Reuse the existing shared models, repository, tests and macOS screens where they satisfy this document.
- Replace target-incompatible code directly; do not preserve two bridge or shell implementations.
- Keep each native player inside its application. Share inputs, timing rules and durable metadata, not a universal player abstraction.
- Keep bundled text intact for counts, validation and the reader.
- Add no backend, dependency-injection framework or shared navigation framework in v1.
- Keep exactly one durable store mechanism. Every new entity is another document, never a second mechanism.
- Do not implement anything from `PRODUCT.md`'s later-feature list. The owner has scheduled P5 and P9 out of it.
- Do not leave inactive future controls in a v1 interface.

## Phase dependency

```text
T0 Interop and toolchain proof
└── T1 Shared v1 contract and correctness
    └── T2 Durable library store on all five targets
        └── T3 Canonical macOS v1
            ├── T4 Android v1
            ├── T5 iOS v1
            ├── T6 Windows v1
            └── T7 Linux v1
T8 Parity and release validation across T3–T7
```

T8 requires T3 through T7. Track the [platform matrix](verification/parity.md#platform-matrix) independently of the historical phase order.

T4 to T7 may proceed independently after T3 locks the behavior. They are complete only when T8 verifies the same acceptance journey on every target.

## T0 — Prove the selected toolchain and interop

Goal: make the smallest real shared API call from each selected native stack before building more UI.

Tasks:

- [x] Record a green baseline for shared tests and the current macOS build.
- [x] Align Kotlin Toolchain, Kotlin, KSP, and `kotlin-native-nuget` on one pinned compatibility set.
- [x] Remove the `macosX64` target and all Intel macOS packaging configuration.
- [x] Configure Swift Export for `iosArm64`, `iosSimulatorArm64` and `macosArm64`.
- [x] Confirm a Swift caller can await one shared suspend operation and consume its returned models.
- [x] Configure `kotlin-native-nuget` to publish only the intended shared API for `win-x64` and `linux-x64`.
- [x] Restrict the Windows project and package output to x64.
- [x] Consume the generated core package from the existing WinUI application and call one suspend operation with cancellation and disposal.
- [x] Recreate `linuxApp` as a C#/.NET Gir.Core application using GTK 4 and libadwaita.
- [x] Consume the Linux core package and call the same suspend operation from the GLib main context.
- [x] Add minimal macOS, Windows and Linux CI lanes for framework/NuGet generation and consumer compilation.

Acceptance:

- Android calls the shared core directly.
- iOS and macOS compile against the Swift Export module.
- Windows and Linux load the RID-specific native asset from the generated NuGet package.
- One reciter-loading call succeeds on all five targets.
- Cancellation and generated-object disposal are exercised on Windows and Linux.
- No unsupported Windows or macOS architecture appears in build or package metadata.

Stop condition: do not begin full Windows or Linux UI work until their generated bindings run on the real target OS.

Status: complete. See [T0 evidence](verification/parity.md#t0).

## T1 — Stabilize the shared v1 contract

Goal: give every application one reliable, narrow product API.

Tasks:

- [x] Keep `QuranLibrary` as the single exported composition root.
- [x] Export only reciters, editions, chapters, verses, playback-track data, timing resolution and retained download metadata.
- [x] Add recording identity: provider, edition, reciter, riwayah, style and provider-folder identity.
- [x] Add the bundled-content manifest and verify its checksum against both the JSON and all compiled verses.
- [x] Record the owner's 2026-09-21 confirmation that the bundled text is free to use as-is; preserve its revision, checksum and bytes. Keep exact upstream URL/license identifier explicitly unrecorded rather than inventing them.
- [x] Enforce verified-text/riwayah compatibility and match timing by edition ID plus audio folder; reject malformed, overlapping or partial timing.
- [x] Return a clearly identified audio-only result when the recording has no compatible bundled text.
- [x] Validate requested surahs against the selected edition before constructing an audio URL.
- [x] Add one pure timing resolver with `[start, end)` boundaries, unlabeled regions and repeated occurrences.
- [x] Preserve coroutine cancellation instead of catching it as a normal failure.
- [x] Distinguish successful empty results from retryable transport failures.
- [x] Cache only successful catalog responses and add explicit request timeouts/status validation.
- [x] Keep both timing-discovery and segment-request failures degradable to untimed playback; preserve cancellation and retry discovery after an outage.
- [x] Return expected failures as `QuranFailure(code, retryable, message)` inside typed catalog/edition/surah result values; preserve cancellation as an exception. Native consumers use result fields rather than parsing bridge exception text.

Smallest required tests:

- [x] Compatible and incompatible text/recording combinations.
- [x] Available and unavailable surah selection.
- [x] Failed first catalog request followed by successful retry.
- [x] Cancellation is not cached as empty data.
- [x] Timing intro, exact boundary, gap, final boundary, missing timing and repeated occurrence.
- [x] Generated Apple, WinUI and Linux consumers compile against the exported API; Windows/Linux runtime smoke checks pass in run 35030465383.

Acceptance: a platform can implement the complete v1 flow without reaching into shared internals or reproducing a domain rule.

The original audio contract is in place. Before expanding timing behavior beyond the lens and the reader highlight, prove immutable audio and timing revision compatibility as described in [Timing compatibility](decisions/timing-compatibility.md).

### T1 additions for the redesign

First establish safe resume for the mobile journey. Add search and selection during discovery and shared queue rules during library work.

- [x] Use one shared resume decision for Continue eligibility and playback. Check latest position, end state and revision. Replace desktop 98% checks and test replay after completion.
- [x] Order recordings in the shared core and resolve the grid in one batch per filter change. Open and Play use the same result.

- [x] Add listening-session identity, last media position, derived ayah, historical furthest position and newest-first ordering (`LibraryStore`, `sessions.json`).
- [x] Add collection identity, the pinned Favorites rule and manual ordering (`collections.json`). Items carry a name snapshot so an item whose recording left the catalog stays readable; native shells resolve validity against the catalog.
- [x] Add `allEditions()` so reciter filters need one catalog call, and map MP3Quran's muṣḥaf-named styles to Mujawwad and Muʿallim.
- [x] Share search keys for Arabic, English, transliteration marks and Arabic-Indic, Persian and Latin digits. Keep display text intact.
- Historical — The shared seeded shuffle helper predates the removal of Shuffle on 2026-12-14. No v1 interface exposes it.
- [x] Keep the exported API narrow: expose product operations, not the store.
- [x] Keep reciters in Favorites: `reciters` on the Favorites collection (`provider`, id, name snapshot, added time) in `collections.json`, through `addFavoriteReciter` and `removeFavoriteReciter`. A document written before the field existed still loads (2026-11-24).
- [x] Namespace persisted `SurahRecording`, `FavoriteReciter` and `DownloadRecord` entries with `provider` and audio `revision` (`LibraryModels`, `DownloadStore`), migrating legacy pre-namespace JSON seamlessly to `mp3quran.net` and guarding `ListeningSession.resumePositionMs` against stale seeks when an edition's audio master revision changes (2026-12-04).
- [x] Decouple immediate stream URL resolution (`surahStream`) from asynchronous timing retrieval (`surahTiming`) so native playback engines start buffering audio immediately without waiting on remote timing calls (2026-12-04).
- Deferred with their product features: ayah-bookmark identity, download byte size and bitrate, and the storage-budget rule.

Smallest required tests for the additions:

- [x] A replayed surah updates one session instead of creating two.
- [x] Favorites cannot be renamed, reordered or deleted.
- [x] A collection keeps its manual order across a new store instance.
- [x] An item whose recording left the catalog stays present (verified in the macOS app, shown as unavailable).
- [x] A favorite reciter is kept once, survives a new store instance and can be removed.
- [ ] Confirm equivalent reciter results for English and Arabic queries in each installed application. See [desktop evidence](verification/parity.md#desktop-listening-checks).

See [T1 tests and historical contracts](verification/parity.md#t1).

## T2 — Prove the durable library store on all five targets

Goal: prove the shared document store for history and collections on every target.

Decision: **serialized documents on `kotlinx-io`**, not SQL.

Tasks:

- [x] Write the data shape from the `PRODUCT.md` content model: sessions, collections, collection items, bookmarks and download records.
- [x] Apply the dependency policy order and record the candidates with their target support.
- [x] Verify Kotlin/Native support for `mingwX64` before anything else.
- [x] Verify `linuxX64`, `macosArm64`, `iosArm64` and Android support.
- [x] Pin the store version with the existing Kotlin and `kotlin-native-nuget` compatibility set.
- [x] Implement the common document store and one platform state directory per target.
- [x] Port `DownloadStore` onto it and delete the two mechanisms it replaced.
- [x] Prove a write in one store instance is readable by the next instance.
- [x] Prove every target compiles and links, including `mingwX64` and `linuxX64` from a macOS host.
- [x] Exercise cross-process replay and collection writes through the generated bindings on Windows and Linux and through Swift on macOS. Each existing desktop CI smoke step invokes the probe.
- [ ] Record results from hosted Windows and Linux CI runs.
- [ ] Add the document round-trip check to every platform CI lane.

See [T2 alternatives and proof](verification/parity.md#t2).

Acceptance:

- One mechanism and one code path serve all five applications.
- A record written by one store instance is readable by the next.
- Windows and Linux exercise the store on their real CI hosts through the generated bindings.
- Cancellation and disposal behave the same as the rest of the shared API.

The [desktop probes](verification/parity.md#isolated-desktop-checks) use unique temporary libraries. A child must read its fixture marker before writing. A fresh child verifies the stored replay position and collection. Mobile restart and hosted CI evidence remain open.

## T3 — Finish the canonical macOS v1 slice

Goal: build the redesign on macOS and make it the behavior reference for every other application.

Tasks:

- [x] Move `AVPlayer` ownership to an application-level playback controller so playback survives navigation.
- [x] Observe `AVPlayerItem.status`, `AVPlayer.timeControlStatus`, duration, buffering, end and failure instead of inferring state from commands.
- [x] Cancel or generation-guard overlapping reciter, edition and surah loads.
- [x] Continue only through surahs available in the selected edition.
- [x] Use the shared timing resolver and leave intro/gap regions without an ayah position.
- [x] Add Now Playing metadata, remote commands and media-key behavior; macOS has no `AVAudioSession`, so observed `AVPlayer` pause/wait/failure state is its native interruption path.
- [x] Rebuild the information architecture as the redesign defines it: sidebar, Home (featured reciters), Reciters (the whole catalog), the Reciter page with its riwayah tabs and recording chips, History and Collections. Each sidebar destination keeps its own navigation stack.
- [x] Move the player into a persistent bottom bar present on every screen, including the no-recording state.
- [x] Add search and the reciter filter chips (riwayah, style, Verse Sync, clear).
- [x] Build the library destinations on the T2 store: history and resume, Favorites and user collections.
- [x] Start an edition or play a collection in its displayed order.
- [ ] Implement loading, buffering, offline, unavailable, error and retry states from `PRODUCT.md` on every screen. Catalog failures now offer Retry in History and Collections. Verify offline launch and recovery with saved data.
- [ ] Apply the redesign's translucent materials, and verify contrast with reduced transparency and increased contrast.
- [ ] Add keyboard navigation, focus labels, VoiceOver labels and scalable text across the whole journey. Rows, controls and the seek bar carry labels. The user confirmed spoken VoiceOver feedback on macOS.
- Deferred with the product scope change on 2026-11-23: downloads and offline restart, the reader overlay, focus mode and text-size controls.

Acceptance: the `PRODUCT.md` v1 acceptance journey passes on macOS ARM64 and becomes the reference recording and screenshots for T4 to T7.

Status: active. See [macOS implementation and evidence](verification/parity.md#t3).

- [ ] Verify the [regression scenarios](verification/parity.md#regression-scenarios) before adopting the corrected behaviors on other platforms.

## T4 — Implement Android v1

Goal: reproduce the canonical behavior with Android-native Compose and Media3 patterns.

Tasks:

- [ ] Prove the [mobile first journey](verification/parity.md#mobile-first-journey) before completing the library (emulator + physical Pixel 6 compact/landscape journeys, cold-launch privacy, OS keyguard locked-screen pause/play and locked-screen `Al-Fatihah` → `Al-Baqarah` auto-advance with `isForeground=true`, force-stop resume, Arabic RTL, and Wi-Fi outage Retry verified; live external call/audio-focus interruption and physical headset unplug remain open).
- [x] Integrate Sentry Android 8.68.0 for opt-in crash reports, release health and first-audio timing under the [privacy constraints](decisions/privacy.md). Verify real app payloads and withdrawal before distribution.
- [x] Verify spoken TalkBack feedback on Android. [Manual confirmation](verification/parity.md#platform-matrix) recorded 2026-12-16.
- [x] Replace the template UI with the canonical destinations and the persistent player bar.
- [x] Use phone navigation on compact widths, a navigation rail from 600dp and list/detail panes for Reciters and Library at 840 × 480dp and above. Verified both panes on the Android emulator.
- [x] Use Android ViewModel and lifecycle-aware Flow collection (`collectAsStateWithLifecycle`) around the shared `Catalog`, `ListeningHistory`, `UserLibrary`, and `NowPlaying` adapters.
- [x] Implement application-level playback in Media3 `TilawaPlaybackService` (`MediaSessionService`) with ExoPlayer.
- [x] Connect the UI through `PlaybackController` (`MediaController`) rather than owning ExoPlayer in a composable.
- [x] Provide media notification (with calligraphy artwork), audio focus, noisy-route/headset handling and system transport controls (`TilawaPlaybackService` + `TilawaForwardingPlayer` via `ForwardingSimpleBasePlayer` + trusted-controller `onConnect`).
- [x] Bind the library destinations (History, Favorites, custom collections) to the shared durable store (with `android:allowBackup="false"`, `android:fullBackupContent="false"`, and Android 12+ `dataExtractionRules` keeping local listening data off backup/transfer).
- [x] Implement every required state from `PRODUCT.md`, including no results and offline recovery.
- [x] Add Compose navigation/UI journey and gesture tests (`MobileJourneyUiTest`, `AyahLensGestureTest`), playback-service disconnect/lifecycle tests (`TilawaPlaybackServiceTest`), an isolated durable-store round-trip test (`DurableStoreRoundTripTest` via `tilawa.state.dir`), and 41 JVM tests and 9 emulator tests (7 earlier instrumented tests on Pixel 6).
- [x] Run the JVM tests, lint and the debug, release and instrumentation builds in hosted CI (`ci-android.yml`). Running the instrumentation tests on a hosted emulator remains open.

Acceptance: compact phone, OS keyguard locked-screen controls, locked-screen surah auto-advance (`isForeground=true`), and landscape `NavigationRail` verified on `Pixel_10` and physical Pixel 6 (Android 17); full T4 acceptance still requires consented app payload verification, tablet two-pane hardware verification, live external audio-focus/call interruption and headset-unplug pass, and release signing.

Status: active. See [Android verification evidence](verification/parity.md#t4).

## T5 — Implement iOS v1

Goal: reproduce the canonical behavior with SwiftUI and Apple media/background APIs.

Tasks:

- [ ] Prove the [mobile first journey](verification/parity.md#mobile-first-journey) before completing the library (simulator compact + regular `NavigationSplitView` journeys, background playback, terminate/relaunch resume, and Retry verified; physical Lock Screen widget controls and live system audio-interruption pass on device remain open).
- [x] Integrate Sentry Cocoa 9.35.0 for opt-in crash reports, release health and first-audio timing under the [privacy constraints](decisions/privacy.md). Verify real app payloads and withdrawal before distribution.
- [x] Verify spoken VoiceOver feedback on iOS. [Manual confirmation](verification/parity.md#platform-matrix) recorded 2026-12-16.
- [x] Build Swift-facing adapters only where the exported API still needs presentation-friendly shaping (`Catalog`, `ListeningHistory`, `UserLibrary`, and `NowPlaying` around `QuranLibrary` and `ListeningRules`).
- [x] Replace the template with the canonical screens and the persistent player bar (`App/`, `Shell/`, `Features/`, `Components/`, `DesignSystem/`).
- [x] Use `NavigationStack` on compact devices (`TabView` + `.tabViewBottomAccessory`) and `NavigationSplitView` + detail `.safeAreaInset` where the device/window supports it.
- [x] Add an application-owned AVPlayer controller with observed playback/buffering/failure state (`PlaybackController`).
- [x] Add `AVAudioSession`, Now Playing and remote-command integration (`PlaybackController` with intent-guarded serial `audioSessionQueue`, `MPNowPlayingInfoCenter`, and `MPRemoteCommandCenter`).
- [x] Bind the library destinations to the shared durable store (`History`, `Favorites`, and custom collections via `LibraryWriteQueue` + `UserLibrary`/`ListeningHistory`, with `Application Support/Tilawa` excluded from iCloud Backup).
- [x] Implement every required state from `PRODUCT.md`, including no results and offline recovery.
- [x] Add one isolated deterministic XCUITest for the primary journey (`MobileJourneyUITests` using `TILAWA_TEST_ISOLATION_ID` + local WAV fixture, including live seekbar drag verification) and focused tests for player lifecycle (`PlaybackControllerLifecycleTests`, 5 tests), plus 34 additional `iosAppTests` unit tests (39/39 simulator total, isolated via `TILAWA_STATE_DIR`).
- [x] Run `iosAppTests` and `MobileJourneyUITests` on a hosted iOS simulator (`ci-apple.yml`).

Acceptance: compact iPhone and regular iPad layouts verified on `iPhone 18 Pro` and `iPad Pro 13-inch (M5)` simulators (iOS 27.0), with all 36 `iosAppTests` (including real `AVAudioSession`/`AVPlayer` lifecycle tests) passing on physical `iPhone 13 Pro Max` (iOS 27.2.1); full T5 acceptance still requires consented app payload verification, physical iPad hardware, manual Lock Screen media widget + live system interruption + background surah auto-advance + AirPods unplug + airplane-mode Retry pass on device, and release signing.

Status: active. See [iOS verification evidence](verification/parity.md#t5).

## T6 — Implement Windows v1

Goal: reproduce the canonical behavior with WinUI 3 and the generated shared-core NuGet API.

Tasks:

- [x] Remove direct shared-library calls from application UI code; use the generated NuGet API through a small C# application service.
- [x] Implement the canonical pages and the persistent player bar with `NavigationView`, `Frame` and adaptive WinUI layouts. Pages live in one page stack per destination rather than a `Frame`, so each destination keeps its own chain as on macOS.
- [x] Use `MediaPlayer` as an application-owned service and `MediaPlaybackList` only if the v1 chapter-continuation behavior requires it. It does not: `NowPlaying` continues to the next surah.
- [x] Integrate System Media Transport Controls and observed buffering/failure state.
- [x] Handle generated wrapper disposal and cancellation deterministically.
- [x] Bind the library destinations to the shared durable store through the generated bindings.
- [x] Implement every required state from `PRODUCT.md` with keyboard and Narrator support. The states and keyboard paths exist, every interactive control has a UI Automation name and the user confirmed spoken Narrator feedback.
- [x] Produce and clean-install a development-signed x64 MSIX. [Windows Sandbox install and launch](verification/parity.md#desktop-listening-checks) passed on 2026-12-13. The full installed journey remains open.

Acceptance: the full v1 journey passes on a clean Windows x64 environment from the installed MSIX package.

Status: active. See [Windows evidence and open contrast checks](verification/parity.md#t6).

## T7 — Implement Linux v1

Goal: reproduce the canonical behavior with C#, Gir.Core, GTK 4 and libadwaita.

Tasks:

- [x] Use one C#/.NET application project referencing the Tilawa core package and required Gir.Core packages.
- [x] Implement an `Adw.Application` with the canonical navigation and the persistent player bar.
- [x] Coordinate asynchronous state updates with the GLib main context.
- [x] Implement application-owned GStreamer playback through Gir.Core.
- [x] Export playback state and controls through MPRIS.
- [x] Bundle or runtime-provide the required GTK/libadwaita/GStreamer native libraries.
- [x] Bind the library destinations to the shared durable store through the generated bindings.
- [x] Implement every required state from `PRODUCT.md` with keyboard and Orca support.
- [x] Verify spoken Orca feedback on Linux. [Manual confirmation](verification/parity.md#platform-matrix) recorded 2026-12-16.
- [x] Produce and clean-install an x64 Flatpak.

See [Linux evidence and remaining hardware checks](verification/parity.md#t7).

Acceptance: the full v1 journey passes from the Flatpak on a clean supported GNOME environment, including MPRIS and a resumed session after restart.

## T8 — Cross-platform parity and release validation

Goal: prove that five separately native applications ship one product.

Complete the [release checklist](verification/release-checklist.md) with P11. Attach evidence for each installed target and tag the tested toolchain.

Acceptance: all five release packages pass the same product journey on clean target environments.
