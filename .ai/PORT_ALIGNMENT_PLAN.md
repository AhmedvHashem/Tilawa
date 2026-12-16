# Aligning Tilawa’s five native apps

2026-12-15 · All three desktop ports follow the common layout and share Kotlin playback rules · Mobile foundations next

**Use macOS as the starting point for feature structure and app ownership.** Borrow Windows’ explicit page cleanup and native tests. Use the shared Kotlin core as the authority for product rules. The goal is that a developer following a feature can find the same entry point, state owner, core operation and tests on every platform.

This plan fits the existing [technical phases](TECH_PLAN.md) and [mobile-first roadmap](ROADMAP.md). [TECH.md](TECH.md) remains authoritative for architecture and [PRODUCT.md](PRODUCT.md) for behavior. Promote conventions to TECH.md as the pilot proves them. Keep current project roots, native toolkits, bridges and storage formats.

## Before starting mobile

Follow [the feature conventions](TECH.md#native-feature-conventions). The [desktop journey checks](verification/parity.md#desktop-recording-journey) cover Reciters → Reciter Detail → Playback in English and Arabic. They verify the queued edition and Back. Keep missing-recording and empty-edition cases in the shared fixtures. The [desktop alignment checks](verification/parity.md#desktop-architecture-alignment) cover every remaining desktop feature, so T4 and T5 can follow the same layout. Track the macOS visual pass and catalog timing comparison separately.

## Initial assessment

This pre-migration assessment (2026-12-14) weighs feature cohesion, dependency direction, lifecycle ownership and ability to test behavior in isolation. It assesses the source, not release readiness. The two mobile prototypes do not yet exercise enough of the application to rank against desktop.

| Port | What works | First improvement |
|---|---|---|
| **macOS — strongest overall** | [TilawaMacApp](../Tilawa/macosApp/Sources/TilawaMac/App/TilawaMacApp.swift) creates one library and long-lived player. Features, routing, library and playback have recognizable homes. | [Catalog](../Tilawa/macosApp/Sources/TilawaMac/Library/Catalog.swift) calls `RecordingOrder` defined in [ReciterDetailView](../Tilawa/macosApp/Sources/TilawaMac/Features/ReciterDetail/ReciterDetailView.swift). Move that rule to Kotlin. Extract the AVFoundation duration loader from `SurahRow` (now [SurahLengths](../Tilawa/macosApp/Sources/TilawaMac/Playback/SurahLengths.swift)). Add native feature tests alongside the existing interop smoke executable. |
| **Windows — strongest example for page lifecycle** | `PageView` tracks visibility and detaches subscriptions. [Tests](../Tilawa/windowsTests/Program.cs) exercise the playback clock, queue, collection order and localization. | Pages reach through static `Services` into unrelated objects. Inject only what each feature needs. Separate History, Collection and Settings from `LibraryPages`. |
| **Linux — largest separation task** | [Native tests](../Tilawa/linuxTests/Program.cs) can exercise the queue with audio disabled. MPRIS and duration probing already have dedicated files. | Five files extend the same `MainWindow`. Extract page objects with explicit inputs and cleanup. Split queue and session coordination from GStreamer in `Playback`. |
| **Android — catalog prototype** | [MainActivity](../Tilawa/androidApp/src/main/java/com/hashem/tilawa/MainActivity.kt) proves catalog access and Compose rendering. | Move library construction out of composition. Move loading, cancellation and retry into `RecitersViewModel`. Render typed state instead of testing a status string. |
| **iOS — catalog prototype (pre-migration)** | Initial `ContentView.swift` (now retired in favor of [TilawaApp](../Tilawa/iosApp/iosApp/App/TilawaApp.swift) and [RecitersView](../Tilawa/iosApp/iosApp/Features/Reciters/RecitersView.swift)) demonstrated Swift Export and cancellable loading. | Have the app supply the library, bind a `RecitersViewModel` and extract the screen and card. Map error codes to localized UI on both mobile ports. |

## Dependency rules

Apply Clean Architecture to the shared core and use native presentation models with one-way state flow in each app. A feature sends an action, its state owner calls a product operation, and the UI renders the resulting state. Playback state comes from actual engine events.

| Area | Owns | Dependency rule |
|---|---|---|
| Shared domain | Recording identity and selection, queue order, safe resume, timing and collection invariants | Pure functions and values. No UI, networking, disk, bridge or concrete repository dependencies. |
| Shared application | Operations that coordinate rules with reads or writes | Depend on the domain and small interfaces such as [QuranRepository](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/domain/QuranRepository.kt). Introduce a store interface when an operation needs one. |
| Shared data | Provider mapping, caching, document IO and migrations | Implement inward-facing interfaces. Keep transport objects and storage mechanics internal. |
| Shared API and construction | [QuranLibrary](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/QuranLibrary.kt), stable values and failure mapping | Construct concrete dependencies here. Delegate policy inward. Keep existing public packages and generated signatures stable where possible. |
| Native presentation | Screen state, actions, navigation, localized errors and accessibility | Depend on narrow feature inputs and actions. Views may render stable values. Keep core construction, generated handle ownership and engine calls out of views. |
| Native adapters and app | Bindings, media engine, OS controls, lifecycle, diagnostics and wiring | The app wires dependencies once. Inject a function or small interface where a test needs a substitute. Avoid a global service lookup or a new DI framework. |

**Use existing seams first.** Removed the unused forwarding use cases. [Repository tests](../Tilawa/shared/src/commonTest/kotlin/com/hashem/tilawa/data/QuranRepositoryImplTest.kt) exercise timed and untimed playback, and [selection integration tests](../Tilawa/shared/src/commonTest/kotlin/com/hashem/tilawa/data/RecordingSelectionIntegrationTest.kt) exercise the production catalog mapping. Use an internal `domain/policy` folder for pure decisions and `application` for multi-step operations. Keep simple queries direct. Preserve `api` and `domain.model` exports and the single document store.

## Common source layout

Apply this tree relative to `macosApp/Sources/TilawaMac`, `iosApp/iosApp`, `windowsApp`, `linuxApp` and `androidApp/src/main/java/com/hashem/tilawa` under `Tilawa/`. Use lowercase Kotlin package segments such as `features.reciterdetail`. Create a folder only when it has an owner.

```text
App/                 Entry point, AppDependencies, startup and shutdown
Shell/               AppRouter, root window or navigation host
Features/
  Home/              HomeViewModel, HomeView
  Reciters/          RecitersViewModel, RecitersView, ReciterCard
  ReciterDetail/     ReciterDetailViewModel, ReciterDetailView
  History/           HistoryViewModel, HistoryView
  Collections/       CollectionViewModel, CollectionView (includes Favorites)
  Player/            PlayerBar, QueueView, AyahLens
  Settings/          SettingsView
Library/             Catalog, ListeningHistory, UserLibrary
Playback/            NowPlaying, PlaybackController, PlaybackClock, SurahLengths
Components/          SurahRow, ContinueCard and other reused product UI
DesignSystem/        Theme, typography and generic controls
Platform/            System media controls, localization, updates, diagnostics
```

- **Match filenames to their principal type or function.** Use `NowPlaying.swift`, `NowPlaying.cs` and `NowPlaying.kt` for the same job. Keep small private helpers beside their owner. Preserve XAML pairs, manifests, resources, generated files and required entry points.
- **Match the feature stem everywhere.** Use the same name for a shared responsibility. Adapt the screen suffix to toolkit conventions. Simple views can bind existing state directly. Add `<Feature>ViewModel` for asynchronous work or coordinated state and `<Feature>UiState` when a distinct snapshot helps. Never create a forwarding model just to fill the tree.
- **Keep ownership explicit.** `Catalog` projects core results, `ListeningHistory` exposes sessions and `UserLibrary` exposes collections. They share one library instance and serialize writes. `NowPlaying` coordinates the active session with shared queue rules. `PlaybackController` handles native transport and observations. The platform service owns the engine where background playback requires it.
- **Reuse by purpose.** Keep a feature’s controls local until another feature needs them. Shared components take values and callbacks without importing screens. Keep platform-specific names such as `Mpris` and `MediaSessionService` where responsibilities differ. Mirror feature folders in native tests using each test runner’s naming conventions.

### Example mapping

| Responsibility | macOS and iOS | Windows and Linux | Android |
|---|---|---|---|
| Reciters screen | `RecitersView.swift` | `RecitersPage.cs` | `RecitersScreen.kt` |
| Reciters state | `RecitersViewModel.swift` | `RecitersViewModel.cs` | `RecitersViewModel.kt` |
| Single reciter | `ReciterDetailView.swift` | `ReciterDetailPage.cs` | `ReciterDetailScreen.kt` |
| Full listening log | `HistoryView.swift` | `HistoryPage.cs` | `HistoryScreen.kt` |
| Queue presentation | `QueueView.swift` | `QueuePane.cs` | `QueueScreen.kt` |

Use **History** for the full destination and **Recently played** for the Home preview. Retain the public domain term `RecitationEdition` for a specific performance. Use `QueueEntry` for one occurrence, since the same track can appear twice. Do not rename persisted keys, exported models or localized labels as part of file moves.

### Desktop layout after migration

Paths are relative to each app root. Every desktop has `App/` or a root composition owner, `Shell/`, `Features/`, `Library/`, `Playback/`, `Components/`, `DesignSystem/` and `Platform/`.

| Owner | macOS | Windows | Linux |
|---|---|---|---|
| Composition | `App/TilawaMacApp.swift` | `AppDependencies.cs` (root, since `App` names the XAML class) | `App/AppDependencies.cs` |
| Window and routes | `Shell/RootView.swift`, `Shell/AppRouter.swift` | `Shell/MainWindow.xaml`, `Shell/AppRouter.cs` | `Shell/MainWindow.cs`, `Shell/AppRouter.cs` |
| History and Home | `Features/History/HistoryView.swift` | `Features/History/HistoryPage.cs` | `Features/History/HistoryPage.cs` |
| Collections and Favorites | `Features/Collections/CollectionView.swift` | `Features/Collections/CollectionPage.cs` | `Features/Collections/CollectionPage.cs` |
| Player | `Features/Player/{PlayerBar,QueueView,AyahLens}` | `Features/Player/{PlayerBar,QueuePane,AyahLens}` | `Features/Player/{PlayerBar,QueuePane,AyahLens}` |
| Settings | `Features/Settings/SettingsView.swift` | `Features/Settings/SettingsPage.cs` | `Features/Settings/SettingsDialog.cs` (an `Adw.PreferencesDialog`) |
| Shared rows and cards | `Components/` (`SurahRow`, `HistoryRow`, `ContinueCard`, `RecordingActions`…) | `Components/` (`VirtualSurahRow`, `VirtualHistoryRow`, `ContinueCard`, `RecordingActions`…) | `Components/` (`HistoryRow`, `CollectionRow`, `ContinueCard`, `RecordingActions`…) |
| Library adapters | `Library/{Catalog,ListeningHistory,UserLibrary,LibraryWriteQueue}` | The same, plus `CatalogModels` and `LibraryModels` | The same, without the write queue |
| Playback | `Playback/{NowPlaying,PlaybackController,QueueItem,SurahLengths}` | The same, plus `SurahArtwork` | The same, plus `SurahArtwork` and `Mp3DurationProber` |
| Platform services | `Platform/{Diagnostics,Language,Updates}` | `Platform/{Diagnostics,Preferences,Text,TrayIcon,Updates}` | `Platform/{Diagnostics,Mpris,Preferences,Text,Updates}` |

Windows passes dependencies through constructors or a row's `Bind`, since XAML templates create rows without arguments. Linux keeps one `Tilawa.Linux` namespace, while Windows namespaces follow folders. `L.cs` stays at the root of both C# apps.

For new features, first agree on the product term, shared decision and expected outcomes. Add the core cases, then implement the native state owner and screen together. Include a row in the parity log for any port still missing the journey.

## Migration sequence

### 1. Pin recording selection before moving files · T1 and T3

- [x] Add deterministic fixtures for [the product’s precedence rules](PRODUCT.md#3-reciter). Start with Abdul Basit. Unfiltered selects edition 53, Mujawwad selects 51, and a saved link selects its own edition regardless of filters. A missing explicit edition stays unavailable.
- [x] Cover combined filters that match only across different editions, empty catalogs, partial recordings, ties, duplicate numeric IDs across providers and Arabic/English labels.
- [x] Define the [playable default](PRODUCT.md#3-reciter) in the product spec. An empty recording remains visible to filters and explicit links. If all editions are empty there is no default or enabled Play action.
- [ ] Compare catalog load and filter timings with a pre-migration build.

**Exit** — Tests distinguish explicit selection, filtered selection, default and unavailable. Record baseline disagreements separately from mechanical changes.

### 2. Implement one decision and adopt it across desktop · T1, T3, T6 and T7

- [x] Add internal `RecordingSelection.kt` and `RecordingSelectionTest.kt` in matching shared source and test packages. Rank per provider and reciter once. Apply the same policy to `editions()` and `allEditions()`. Reuse the existing [filter predicate](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/ListeningRules.kt).
- [x] Return ordered results and stable selected identities through the smallest bridge-compatible operation. Keep default identity distinct from the filtered selection. Use riwayah IDs and canonical style keys across languages. Batch work for the grid to avoid a native bridge call per card or repeated catalog requests.
- [x] Adopt first on macOS, then Windows and Linux. Remove the three ranking implementations and Linux’s name-based filter. Pass the resolved identity through Open, Play, Back and recording links. Keep routing and filter restoration native.

**Exit** — All desktop ports pass the same cases through their actual bindings. Open and Play agree, Back restores filters, the Default badge stays put and catalog interactions show no material slowdown. Delete each old implementation as its callers switch.

For example, a Mujawwad filter action goes to `RecitersViewModel`. It asks `Catalog` for matches. Kotlin resolves edition 51 for Abdul Basit and keeps 53 as the default. The view model exposes the selected provider and edition ID on the card. Open passes that identity to `AppRouter`. Play passes the same identity to `NowPlaying`. Test both actions with fake route and playback callbacks, then verify the live bindings separately.

### 3. Establish the feature layout on all five ports · T3–T7

The three desktop ports now have a `RecitersViewModel` ([macOS](../Tilawa/macosApp/Sources/TilawaMac/Features/Reciters/RecitersViewModel.swift), [Windows](../Tilawa/windowsApp/Features/Reciters/RecitersViewModel.cs), [Linux](../Tilawa/linuxApp/Features/Reciters/RecitersViewModel.cs)). Linux now owns the GTK grid and detail list in separate feature pages. Complete the reference journey checks above before expanding mobile.

- [x] **macOS** — Rename `ReciterGridView` to `RecitersView`. Keep the reusable grid separate. Extract state and test it without SwiftUI. Rename `VersePlayer.swift` to match its existing `PlaybackController` type. Move commands, window hosting and routing out of the app entry file as touched.
- [x] **Windows** — Separate `RecitersPages.cs` into the screen and reusable controls. Move `RecordingPages.cs` to `ReciterDetailPage.cs`. Replace page access to `Services` with constructor inputs, preserving startup off the UI thread, subscription cleanup and deterministic wrapper disposal.
- [x] **Linux** — [RecitersPage](../Tilawa/linuxApp/Features/Reciters/RecitersPage.cs) and [ReciterDetailPage](../Tilawa/linuxApp/Features/ReciterDetail/ReciterDetailPage.cs) own their GTK lists and subscriptions. The window passes route callbacks. [Catalog](../Tilawa/linuxApp/Library/Catalog.cs), [ListeningHistory](../Tilawa/linuxApp/Library/ListeningHistory.cs) and [UserLibrary](../Tilawa/linuxApp/Library/UserLibrary.cs) share one core. The two stores share a lock and pending history writes drain before disposal.
- [x] **Android and iOS** — Keep entry points small. Build Reciters and ReciterDetail around app-provided dependencies. Test loading, content, empty, no results, offline, error, retry and cancellation. Ignore stale responses. Use native observable state and lifecycle mechanisms from the [platform stacks](TECH.md#platform-stacks).

**Exit** — The same fixture drives each implemented screen without live networking. Switching screens preserves the selected edition. Disposed screens receive no updates. Record mobile gaps until the journey runs on both targets.

### 4. Prove playback, then migrate the remaining features · T2–T8

- [ ] Complete the [mobile first journey](verification/parity.md#mobile-first-journey) before broadening mobile scope. Keep the Android player in its media service and the iOS player at app scope. Verify system controls, interruptions, rapid track changes, relaunch and retry. (Simulator/emulator journeys and automated suites verified; physical lock-screen controls, live hardware interruptions, and screen-reader passes remain open in [parity.md](verification/parity.md#platform-matrix).)
- [x] Extract Linux `NowPlaying` and `PlaybackController` behind the existing queue tests. Keep GStreamer, sleep and MPRIS handling native. [PlaybackPolicy](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/domain/policy/PlaybackPolicy.kt) now decides the Previous-surah window, session saving and āyah navigation for all three desktops. Queue list edits stay native.
- [x] Migrate Home and History together, then Collections including Favorites, Player UI and Settings, on all three desktops. Move shared rows and cards into Components. Preserve safe resume, unavailable saved items, manual ordering and offline access. Check that timing failure never delays audio.
- [x] Finish replacing global lookups and window-owned feature logic on desktop. Windows retired `Services` and Linux retired its partial `MainWindow`. Keep debugging, packaging and generated resources platform-local. Update TECH.md and the [parity log](verification/parity.md) with accepted conventions, exceptions and actual results.

**Exit** — Each shipped feature has a named owner, a predictable location, one implementation of each shared decision, and coverage on every supported port. Existing T8 release checks still apply.

## Verification for each change

1. Keep mechanical moves separate from behavior changes. Update project membership, namespaces, resources and tests together. Keep each change buildable and independently revertible.
2. Run [setup runners](../setup/SETUP.md#2-daily-iteration-workflow) for affected targets. For shared changes use `./setup/dev-mac.sh --core --build-only` and `./setup/remote.sh --core`, then both desktop smoke paths with `--smoke`. Run mobile builds and native tests through T4/T5. The macOS build-only runner and CI include the Swift test target.
3. For UI changes review all three desktop captures and affected mobile layouts. Exercise English and Arabic, keyboard or assistive navigation, error recovery and restart with an isolated library. Verify package and media lifecycle changes on their real targets. Run `python3 Tilawa/scripts/check_content.py` before a PR.
4. Run `python3 Tilawa/scripts/check_architecture.py` for the dependency checks used by CI. Scope checks to migrated code, exclude generated sources and document exceptions. Review behavioral parity with fixtures. File counts alone cannot establish it.
