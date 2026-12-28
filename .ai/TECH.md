# Tilawa application stack

Status: authoritative target architecture. Updated 2026-12-14.

This document is the only technical architecture source of truth for Tilawa. Product behavior and features are defined in [PRODUCT.md](PRODUCT.md).

See the [implementation plan](TECH_PLAN.md) for open work, [platform evidence](verification/parity.md) for tested builds and [native platforms decision](decisions/native-platforms.md) for rationale.

## Architecture decision

Tilawa uses a Kotlin Multiplatform shared core and five platform-native application shells.

```text
Kotlin Multiplatform shared core
├── Android: Kotlin/JVM API → Kotlin + Jetpack Compose
├── iOS: Kotlin/Native Swift Export → Swift + SwiftUI
├── macOS: Kotlin/Native Swift Export → Swift + SwiftUI
├── Windows: Kotlin/Native DLL → kotlin-native-nuget → C# + WinUI 3
└── Linux: Kotlin/Native .so → kotlin-native-nuget → C# host
                                      └── Gir.Core → GTK 4 + libadwaita
```

The governing boundary is:

> Share product logic and portable infrastructure. Implement UI, navigation, media playback, lifecycle, background execution and operating-system integration natively in each platform shell.

### Current implementation focus

- Build the audio player and its surrounding listening functionality first: fast playback startup decoupled from timing fetches, native playback engines, the persistent player bar, lifecycle, system media controls, queue and continuous surah navigation.
- Build history and collections on the durable library store with provider- and revision-namespaced identities. Verify cross-process persistence on all five targets.
- [Offline downloads](../design/offline-downloads.md) are built on all five platforms and [YouTube import](../design/youtube-import.md) on the three desktops (2026-12-28). The [read-along reader](research/quran-text-reader.md) is built, with verse-level sync only. Defer ayah bookmarks. The bundled text also validates timing and supplies ayah counts.
- Defer fixed-page Mushaf rendering, translations and tafsir. Word-level timing is permanently discarded (2026-12-04).

### Supported targets

| Platform | Required target | Explicitly unsupported |
|---|---|---|
| Android | Kotlin/JVM Android target | — |
| iOS 18+ | `iosArm64`, `iosSimulatorArm64` | Intel simulator support unless later required |
| macOS 15+ | `macosArm64` | `macosX64` |
| Windows | `mingwX64` / `win-x64` | Windows ARM and x86 |
| Linux | `linuxX64` / `linux-x64` | Other architectures until a product requirement and CI exist |

No Windows ARM artifact will be advertised or packaged. No Intel macOS artifact will be built or advertised.

## macOS as the canonical application

The macOS application is the product baseline. It defines:

- Features and their intended behavior.
- Information hierarchy and user flow.
- Content, labels and terminology.
- Domain state and state transitions.
- Design tokens and brand character.
- Loading, empty, offline, unavailable and error behavior.
- Accessibility intent.

Every accepted macOS product change must be assessed for Android, iOS, Windows and Linux and then reflected in those applications. This is functional parity, not pixel parity.

Each platform must use its recommended native component for the same job. A macOS sidebar may become an Android adaptive navigation surface, an iOS `NavigationSplitView`, a Windows `NavigationView`, or a libadwaita navigation split view. The content and behavior stay equivalent while layout, interaction, menus, shortcuts, animation and window behavior follow the host platform.

Before planning unfamiliar native functionality, verify the current official platform documentation and human-interface guidance. Record the source in the implementation plan or pull request rather than guessing from another platform.

## Native feature conventions

Use [the common layout](PORT_ALIGNMENT_PLAN.md#common-source-layout) for new and migrated features. Keep platform project roots, native entry points and resource conventions. Group related screens, state and tests by feature. Reuse the same stem for the same responsibility, such as `Features/Reciters/RecitersViewModel`. Match the filename to the principal declaration. Use lowercase Kotlin packages and the native screen suffix (`View`, `Page` or `Screen`).

- The app creates the shared library and owns long-lived services. Pass each feature the values, actions or narrow interfaces it needs. A reusable component must work without constructing a library or reaching into a global service registry.
- Inject `Catalog` for browsing and queues, `UserLibrary` for favorites and collections, and `ListeningHistory` for sessions. Share one core instance among these adapters. Serialize store mutations and finish pending saves before disposing the core.
- A view sends actions to its state owner and renders observable state. Use a native view model to coordinate filtering, loading or other nontrivial state. Keep purely visual state local. Native playback and routing outlive the feature.
- Pure product decisions live in `shared` under `domain/policy`. Domain code depends only on domain values and contracts. Provider mapping and storage stay in `data`. Keep simple queries direct and add an application operation when several steps need coordination.
- Run [the dependency check](../Tilawa/scripts/check_architecture.py) alongside tests. It checks production domain imports, library construction in feature and component folders, and any global `Services` lookup in the Windows app. All three desktops follow [the layout](PORT_ALIGNMENT_PLAN.md#desktop-layout-after-migration). The mobile apps adopt it as their features land.

## Shared-core responsibilities

The KMP shared module owns logic that must behave identically everywhere:

- Reciter, riwayah, recording edition, surah, verse and timing models.
- Catalog retrieval and mapping.
- Recording identity and text/audio/timing compatibility rules.
- Featured-reciter ordering rules.
- Canonical recording order and selection. Resolve a supplied recording identity directly, otherwise return the first edition matching all active filters or the unfiltered default. Native navigation and card actions use that same identity.
- `editions()` and `allEditions()` preserve canonical order within each provider and reciter. `EditionsResult.matchingEditionIndices` selects one index per matching reciter. Keep indices with their exact result snapshot. Recompute for changed filter IDs, canonical styles or Verse Sync, then reuse the selection across query changes. Keep explicit recording links independent of the filter. The first entry is the default only when it has playable surahs. Zero-surah entries remain addressable by filters and explicit links.
- The reciter filter's choices: `allEditions()` returns the chips as `EditionsResult.filterRiwayat` and `filterStyles`, and the rest, for each group's More menu, as `moreRiwayat` and `moreStyles`.
- Playback-track and queue policy, including Play All order. The native app owns the audio engine.
- Pure position-to-ayah resolution using the native player's reported position. [PlaybackPolicy](../Tilawa/shared/src/com/hashem/tilawa/domain/policy/PlaybackPolicy.kt) also decides the Previous-surah window, next and previous āyah seek targets, and when a session is worth saving. `QuranLibrary` answers āyah questions from timing it already cached, so no timing list crosses the bridge on each clock tick.
- Download records with their reconciliation policy, and the imports document. Each native host owns its transfers and files.
- Listening session identity, latest position, duration, derived ayah, ordering and safe resume. Use one eligibility and seek rule. Exclude zero, invalid duration, observed completion, the final two seconds and known revision mismatches. Keep legacy documents readable. A historical maximum never determines resume.
- Collections: identity, the pinned Favorites rule, manual order, item validity and the reciters Favorites keeps.
- Ayah bookmarks (later): edition, surah, ayah and media position identity.
- Storage-budget accounting (later): used bytes, per-reciter totals and the limit-reached decision.
- Search normalization and matching predicates over reciters, editions, surahs and library items. Display text stays verbatim.
- The durable library store and its schema, migrations and queries.
- Networking and serialization where a portable implementation is sufficient.
- Portable validation, errors and cancellation semantics.
- Pure business-use cases and their tests.

The shared module must not own:

- Views, UI components, navigation stacks or window management.
- Platform view models whose purpose is binding to a native UI toolkit.
- Audio decoding, audio focus, interruptions or media sessions.
- Lock-screen, notification, taskbar, menu-bar or desktop media controls.
- Platform background services or transfer schedulers.
- Platform filesystem locations, permissions, package identity or distribution.
- Platform-specific accessibility implementation.

The exported shared API stays intentionally small. Only stable product-facing types and operations are public. Internal repositories, transport DTOs and implementation details are not exported merely because a generator can expose them.

## Dependency policy

Use this order for every dependency decision:

1. Kotlin or platform standard library.
2. Official native platform API or component.
3. A dependency already used by Tilawa.
4. A maintained, widely adopted library that solves a demonstrated requirement.

Prefer the existing Kotlin foundations including coroutines, Flow, kotlinx.serialization, kotlinx-datetime, Ktor and kotlinx-io. Each shell owns logging. Add a database or framework only for a demonstrated requirement supported on all affected targets.

Native libraries may be added under the same rule. Check maintenance, license, target support, packaging impact and compatibility first. Do not add two libraries that solve the same bridge or lifecycle problem.

Compiler plugins and interop generators must be version-pinned. Upgrade their compatible toolchain as a unit, never independently.

## Platform stacks

### Android

| Concern | Decision |
|---|---|
| Language | Kotlin |
| Shared integration | Direct Kotlin/JVM dependency on the shared module |
| UI | Jetpack Compose with Material 3 and adaptive layouts |
| Navigation | Current official Navigation Compose APIs and adaptive navigation components |
| State/lifecycle | Android lifecycle APIs, ViewModel and lifecycle-aware Flow collection |
| Media | AndroidX Media3 ExoPlayer with a `MediaSessionService` |
| Downloads | Media3 `DownloadManager` in a `dataSync` foreground `DownloadService`. No scheduler, so a transfer waiting for Wi-Fi carries on only while the process lives or at the next launch |
| Images | Platform-supported loading; Coil only when remote-image caching is actually needed |
| Distribution | Android App Bundle through Google Play-compatible tooling |

The application must handle audio focus, interruptions, media notification controls, Bluetooth/headset actions, process recreation and adaptive window sizes according to Android guidance.

Primary references: [Jetpack Compose](https://developer.android.com/develop/ui/compose), [adaptive layouts](https://developer.android.com/develop/ui/compose/layouts/adaptive), [Media3 background playback](https://developer.android.com/media/media3/session/background-playback), [Media3 downloads](https://developer.android.com/media/media3/exoplayer/downloading-media).

### iOS

| Concern | Decision |
|---|---|
| Language | Swift |
| Shared integration | Swift Export via the Xcode build phase (iOS 18+) |
| UI | SwiftUI, with UIKit only when it provides a required system capability |
| Navigation | `NavigationStack` and `NavigationSplitView` as appropriate for the device class |
| State/lifecycle | Swift Observation and structured concurrency around the exported API |
| Media | AVFoundation `AVPlayer`; `AVQueuePlayer` only when a real multi-track queue requires it |
| System playback | `AVAudioSession`, Now Playing information and remote commands |
| Downloads | Background `URLSession`, with app-owned file validation and metadata |
| Distribution | Signed App Store archive |

The [local Kotlin Toolchain plugins](../Tilawa/toolchain/README.md) run `embedSwiftExportForXcode` on iOS and `exportSwiftPackage` on macOS. Release builds optimize the native bridge. Both apps consume the Shared module. The core has no Swift package dependencies.

Primary references: [Swift Export](https://kotlinlang.org/docs/native-swift-export-setup.html), [SwiftUI navigation](https://developer.apple.com/documentation/swiftui/navigation), [AVPlayer](https://developer.apple.com/documentation/avfoundation/avplayer), [background downloads](https://developer.apple.com/documentation/foundation/downloading-files-in-the-background).

### macOS

| Concern | Decision |
|---|---|
| Language | Swift |
| Shared integration | Swift Export via a generated Swift package (macOS 15+) |
| UI | SwiftUI, with AppKit for capabilities not adequately exposed by SwiftUI |
| Navigation | Native macOS split views, sidebars, commands and window behavior |
| State/lifecycle | Swift Observation and structured concurrency around the exported API |
| Media | AVFoundation `AVPlayer` owned at application level |
| System playback | Now Playing, remote commands, media keys and interruption handling |
| Downloads | `URLSession` with resumable ranges, app-owned validation and atomic replacement |
| YouTube import | Pinned `yt-dlp` and QuickJS-NG, installed on first use and verified by SHA-256 before every run |
| Materials | Liquid Glass on macOS 26+: system sidebar, toolbar, search and segmented controls, a full-width glass player bar floating over the content, glass (`.glass`, `.glassProminent`) action buttons, and reciter filters as glass chips (`FilterChips`). Content cards stay opaque. The bar lives in its own `NSHostingView`, added to the window's frame view above the content view (`FloatingPlayerBar`). `NavigationSplitView`'s columns are AppKit views stacked over anything SwiftUI floats on top of them, so a SwiftUI overlay or `safeAreaInset` let clicks through to rows beneath and was covered by pushed pages. Scroll views get the bar's height as bottom `contentMargins` so every page ends above it. Below macOS 26 the same views fall back to flat fills through `DesignSystem/Glass.swift` and `PillButton` |
| SDK stamp | `Package.swift` links with `-platform_version macos 15.0 26.0`. SwiftPM's default `swiftbuild` backend otherwise stamps the deployment target (15.0) as the SDK version, and AppKit then runs the app in pre-26 compatibility mode with no Liquid Glass chrome. Check with `otool -l .build/debug/TilawaMac \| grep -A5 LC_BUILD_VERSION` |
| Lists | Card lists of surah rows, without column headers. One `SurahRow` serves the reciter page, Favorites, collections, History and the queue |
| Search | `.searchable` with native filter controls |
| Distribution | Signed and notarized macOS application for Apple Silicon, updated via Sparkle 2 |

The macOS application remains the canonical product implementation, but it must still follow current macOS guidance rather than introducing custom controls where native ones already fit.

Primary references: [macOS design guidance](https://developer.apple.com/design/human-interface-guidelines/designing-for-macos), [SwiftUI](https://developer.apple.com/xcode/swiftui/), [AVFoundation](https://developer.apple.com/av-foundation/).

### Windows

| Concern | Decision |
|---|---|
| Language | C# on .NET |
| Shared integration | `mingwX64` Kotlin/Native DLL packaged by `kotlin-native-nuget` with generated C# bindings |
| UI | WinUI 3 and Windows App SDK |
| Navigation | `NavigationView`, `Frame` and native window patterns |
| State/lifecycle | .NET async/cancellation and WinUI binding patterns |
| Media | `Windows.Media.Playback.MediaPlayer` and `MediaPlaybackList` when a queue is required |
| System playback | System Media Transport Controls |
| Downloads and import | `HttpClient` engine shared with Linux in `Tilawa/desktopShared`, with the same pinned import tools for Windows |
| Distribution | Velopack x64 `Setup.exe` installer (in-app delta auto-updates) and Microsoft Store x64 MSIX |

The generated NuGet package is the C# entry point to the shared core. Kotlin suspend functions, Flow/state and disposable Kotlin objects must be consumed through the generator's supported mappings and .NET lifecycle patterns. Generated bindings are checked into or retained as a build artifact for review, and `Interop.cs` is diffed on every generator upgrade.

Primary references: [kotlin-native-nuget](https://github.com/xxfast/kotlin-native-nuget), [WinUI 3](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/), [Windows media playback](https://learn.microsoft.com/en-us/windows/apps/develop/media-playback/media-playback), [Background Transfer](https://learn.microsoft.com/en-us/windows/apps/develop/networking/background-transfers).

### Linux

| Concern | Decision |
|---|---|
| Language | C# on .NET |
| Shared integration | `linuxX64` Kotlin/Native `.so` packaged by `kotlin-native-nuget` with generated C# bindings |
| Native bindings | Gir.Core packages for GTK, Adwaita, GStreamer, Gio and related GNOME libraries |
| UI | GTK 4 and libadwaita, following the GNOME HIG |
| Navigation | libadwaita adaptive navigation and split-view components |
| State/lifecycle | .NET async/cancellation coordinated with the GLib main context |
| Media | GStreamer through Gir.Core |
| System playback | MPRIS over D-Bus/Gio |
| Downloads and import | `HttpClient` engine shared with Windows in `Tilawa/desktopShared`, with the same pinned import tools for Linux |
| Distribution | x64 `.deb` (APT repo) and `.rpm` (DNF repo) packages; Flatpak retained for future Flathub submission |

The Linux C# host has two independent dependency paths:

- The Tilawa shared-core NuGet supplies generated C# bindings and the Kotlin/Native `.so` runtime asset.
- Gir.Core supplies C# bindings for GTK 4, libadwaita, GStreamer and other GObject libraries.

Gir.Core does not package Tilawa's Kotlin core, and `kotlin-native-nuget` does not provide GNOME UI bindings. The Flatpak/runtime must provide the required native GTK, libadwaita and GStreamer libraries.

Primary references: [Gir.Core](https://github.com/gircore/gir.core), [libadwaita](https://gnome.pages.gitlab.gnome.org/libadwaita/), [GNOME HIG](https://developer.gnome.org/hig/), [MPRIS](https://specifications.freedesktop.org/mpris-spec/latest/).

## Interop rules

### Apple

- Use Swift Export for the public Kotlin API and keep implementation dependencies private.
- Prefer immutable values and explicit cancellation/lifecycle ownership.
- Keep UI-specific Swift models in the Swift application when they do not belong to shared product logic.

### Windows and Linux

- Publish the shared core as a RID-aware NuGet package using `kotlin-native-nuget`.
- Include only the public packages intended for native applications.
- Prefer bridge-supported primitives, values, collections, suspend functions and flows.
- Dispose generated wrapper objects deterministically where required.
- Propagate cancellation, failures and nullability without converting them to empty success values.
- Pin the plugin and diff generated bindings during upgrades.
- Run generated-binding smoke tests on both Windows and Linux.

`kotlin-native-nuget` is currently pre-1.0. Its Windows x64 target is exercised upstream; its Linux targets are mapped but are not exercised in upstream CI. Tilawa therefore requires its own Linux integration test and release gate. Gir.Core is also pre-1.0, so its version is pinned and upgrades require a native UI/media smoke test.

The Kotlin Toolchain 0.15.0 wrapper uses Java 25 and Kotlin 2.5.0. The NuGet plugin 0.10.0 reports Kotlin 2.4.20 as its last tested compiler. Verify generated bindings on both desktop hosts when upgrading.

References: [NuGet compatibility and targets](https://github.com/xxfast/kotlin-native-nuget/blob/main/docs/topics/prerequisites.md), [Kotlin/Native target support](https://kotlinlang.org/docs/native-target-support.html).

## Native implementation rule

For every platform-specific feature:

1. Start from the equivalent macOS product behavior.
2. Read the current official platform documentation and design guidance.
3. Select the platform's recommended component or service.
4. Define only the minimal shared contract needed by product logic.
5. Implement the behavior in the native shell.
6. Verify lifecycle, cancellation, offline behavior, accessibility and system integration on that platform.

Examples:

| Product behavior | Shared core owns | Native application owns |
|---|---|---|
| Play a surah | Recording identity, URL/local reference, queue policy and timing data | Decoder, player, audio focus, media session and actual playback state |
| Highlight an ayah | Pure mapping from media position to a validated timing segment | Position observation, rendering, scrolling and animation |
| Download a surah | Download identity, requested state and metadata rules | Background transfer, file destination, permissions and OS scheduling |
| Navigate reciter → edition → surahs | Available entities and selection state | Navigation container, transitions, restoration and window/device adaptation |
| Open the reader | The text for a verified recording and the ayah whose recitation started last | The panel in the queue's slot, scrolling, fading and the guarantee that audio is untouched |
| Resume a surah | Eligibility and safe position for the current recording revision | Observe position and end events, seek and restore the screen |
| Keep a collection | Collection and item identity, manual order and validity | Reorder gesture, rename affordance, drag and drop and list animation |
| Bookmark an ayah (later) | Edition, surah, ayah and media position | Creation affordance, list presentation and opening the reader at that ayah |
| Report storage use (later) | Byte totals, per-reciter grouping and limit | Budget controls and native storage management |
| Search the library | Normalized matching predicates over shared entities | Search field, debounce, result presentation and the no-results state |
| Display an error | Stable error meaning and retry eligibility | Native message, alert, inline state and accessibility announcement |

## Persistence and content

Tilawa has one durable store: serialized documents on disk, owned by the shared core.

A document is read once into memory, changed there and rewritten whole. Writes go to a temporary file and then atomically replace the target, so a crash mid-write never leaves a partial document.

| Document | Holds |
|---|---|
| `downloads.json` | Download records: identity, revision, file, bytes and checksum |
| `imports.json` | Imported recordings on desktop: names, source video ID, file, length and checksum (`LibraryStore`) |
| `sessions.json` | Latest media position, duration, derived ayah, timestamp and historical `heardFraction` for compatibility (`LibraryStore`) |
| `collections.json` | Favorites first, then user collections with their manual order and items (`LibraryStore`) |
| `queue.json` | The play queue and the surah it is on, which a relaunch restores; cleared with history (`LibraryStore`) |
| `bookmarks.json` | Ayah bookmarks, when they return with the reader |
| `preferences.json` | Last selected filters, when a preference needs persisting |

This fits the data. The whole library is a few thousand small records on one device. Ordering, day grouping, per-reciter grouping, byte sums and name search are operations on an in-memory list, not queries that need an index. Rewriting one document costs a few hundred kilobytes.

See the [T2 storage decision and evidence](verification/parity.md#t2). Future Quran text search would index the bundled text separately.

Native hosts keep unfinished work beside the audio, not in the shared store: `transfers.json` for downloads and `import-job.json` for the one running import. Resolve verified local files before requiring the network. Write to a temporary file, validate completion, then atomically replace the final file. Reconcile missing, partial and corrupt files at startup.

Content packages must record source, edition, riwayah/layout compatibility, revision, checksum, license and notices. Apply the [timing compatibility rules](decisions/timing-compatibility.md). Edition discovery and per-surah validation are distinct. Immutable audio binding remains open.

## Localization

Decided 2026-12-07. The display rules are in `PRODUCT.md` (Languages).

The English text is the key on every platform, so an untranslated string shows in English.

| Platform | Strings | Extraction |
|---|---|---|
| macOS (and iOS) | `macosApp/Localizable.xcstrings`, a String Catalog with plural variants | `swift build -emit-localized-strings`, then `xcstringstool sync`, in `setup/dev-mac.sh`. The catalog compiles into the bundle's `.lproj` folders. CI fails when a build changes the catalog |
| Windows, Linux | `Strings.resx` in each app, read by `ResourceManager` through `L.T`, `L.F` and `L.N` (`L.cs`) | `scripts/sync_strings.py` writes each `Strings.resx` from the `L` calls. CI runs it with `--check` |

- SwiftUI labels take `LocalizedStringKey`, and other text uses `String(localized:)`. A label passed as a plain `String` is not extracted.
- In C#, `L.T("Play All")` is plain text, `L.F("Pause {0}", name)` takes values, and `L.N(count, "{0} surah", "{0} surahs")` picks the plural form. A translation adds one entry per plural form, keyed `"{0} surahs|few"`. Keys must be literals, and must not differ only in case, since `.resx` names are case-insensitive.
- Apps show failures by `QuranErrorCode`, in their own words. The shared core's `QuranFailure.message` is for logs only.
- Content names, such as reciter, surah, riwayah and style names, come from the shared core, not the string tables. It supplies Arabic beside English: `Reciter.arabicName`, `Chapter.arabicName`, `Riwayah.arabicName` and `RecitationEdition.arabicStyle`, the Arabic catalog's muṣḥaf name without its riwayah. Saved `SurahRecording` items keep `reciterArabicName`, `arabicStyle` and `arabicRiwayah` snapshots, and `FavoriteReciter` keeps `arabicName`. All are null in documents written earlier, and apps prefer the live catalog's name.
- Each app decides the display name in one place per model (`displayName`, `secondaryName` on chapters, and `displayStyle` on macOS; `DisplayName`, `SecondaryName` and `DisplayStyle` in C#). Reciter names carry no secondary Arabic text outside Arabic. In Arabic, chapter secondary names are also null.
- `.resx` translations sit beside each table as `Strings.ar.resx`. `sync_strings.py` prunes keys the code no longer uses and reports untranslated ones. Arabic plural keys carry the CLDR forms `zero`, `one`, `two`, `few`, `many` and `other`, and `L.N` picks the form by the CLDR rule.

### Choosing the language

| Platform | Mechanism |
|---|---|
| macOS | `LanguageChoice` writes the app's `AppleLanguages` default, the same list System Settings › Language & Region › Applications sets. Before `TilawaMacApp.main()`, `applyAtLaunch` sets `AppleTextDirection` and an `AppleLocale` with `numbers=arab` in Arabic, and clears both otherwise, since AppKit mirrors only with the first and Foundation formats Arabic-Indic digits only with the second. Restart Now opens a new instance and quits; a build run from the terminal has no bundle to reopen, so it shows the note only |
| Windows | `Preferences.Language` (`"en"`, `"ar"` or null). `App.OnLaunched` calls `L.Start` before any text loads and sets `ApplicationLanguages.PrimaryLanguageOverride` for WinUI's own strings. Arabic sets the root `FlowDirection` to right to left. Restart Now uses `AppInstance.Restart`. `Package.appxmanifest` declares the `ar` resource |
| Linux | `preferences.json` `Language`. `Program.cs` reads it, calls `L.Start` and exports `LANGUAGE` for GTK's own strings before GTK starts, then sets `Gtk.Widget.SetDefaultDirection` before the window exists, since `gtk_init` sets it from the system locale |

- .NET formats every culture with ASCII digits. `L.Digits` maps them to Arabic-Indic digits and `,` to `٬` in Arabic, `L.Number` formats a count, and `L.F` passes numbers and dates through `L.Digits`, keeping format specifiers such as `{0:N0}`. Text built without `L`, such as a clock time, calls `L.Digits` itself.
- Desktop search uses `ListeningRules.searchKey` for Arabic and transliterated names and converts Arabic-Indic, Persian and full-width digits to ASCII for exact surah-number matching. Keep display strings unchanged.
- Playback controls and the timeline stay left to right: `.environment(\.layoutDirection, .leftToRight)` on macOS, `FlowDirection.LeftToRight` on the Windows player centre, and `SetDirection(Ltr)` on the Linux transport, seek bar and media icons, which GTK would otherwise swap for their `-rtl` variants.
- WinUI's `TitleBar` does not mirror its back arrow, so `MainWindow` flips `PART_BackButton` with `ScaleX = -1` in Arabic. Right to left, the sidebar toggle sits beside the caption buttons, then Back. `TitleBar` also sizes its caption-button gap in pixels as if they were DIPs, too wide above 100% scale, so `MainWindow` sizes that column itself. `FontIcon` chevrons set `MirroredWhenRightToLeft`.
- Without a window manager, as under Xvfb, GTK places a right-to-left window off screen; a desktop session places it normally.

## Monitoring and diagnostics


Decided 2026-12-05 for the desktop shells. Local logs always. Sentry crash reports and release health only with the listener's consent, as `PRODUCT.md` (General settings, Private by default) defines.

| Concern | Shared core | macOS | Windows | Linux |
|---|---|---|---|---|
| Local log | `crash.log` beside the documents, for uncaught Kotlin/Native exceptions (`setUnhandledExceptionHook`) | `os.Logger`, subsystem `com.hashem.tilawa` | `%LOCALAPPDATA%\Tilawa\windows.log`, one rollover at 1 MB | stderr, which the journal keeps |
| Native crashes, without consent | — | `~/Library/Logs/DiagnosticReports` | Windows Error Reporting (Event Viewer, event 1000) | systemd-coredump (`flatpak-coredumpctl`) |
| Time to first audio | — | `first-audio` signpost and log line | Log line | Log line |
| Crash reporting | — | SentrySPM 9.35.0, SwiftPM | Sentry 7.0.1, NuGet | Sentry 7.0.1, NuGet |

- iOS and macOS compile the `SentrySPM` product from `getsentry/sentry-cocoa` and import `SentrySwift`. Keep the Xcode and macOS package pins on the same version. SwiftPM may also download the repository’s prebuilt products when resolving the package.
- Mobile projects in `ahmed-hashem` are `tilawa-android` (Sentry Android 8.68.0) and `tilawa-ios` (Sentry Cocoa 9.35.0). Supply the corresponding public DSN via `SENTRY_DSN_ANDROID` for the Android runner or the `SENTRY_DSN_IOS` build setting for Xcode. Leave both unset for local tests. Without a DSN, the consent prompt and Settings switch stay hidden.
- On 2026-12-16, synthetic CLI events in both projects confirmed that Sentry removed a test IP and replaced a dummy password with `[Filtered]`. This checks server settings only. Inspect actual SDK payloads after opt-in and verify that withdrawal stops reporting before distributing.
- Each desktop platform has its own Sentry project: `tilawa-macos`, `tilawa-windows` and `tilawa-linux` in the `ahmed-hashem` organization, EU region (created 2026-12-08). The DSN is set at build time: the `SentryDSN` Info.plist key on macOS, `-p:SentryDsn=` on Windows and Linux. `desktop-release.yml` passes the repository variables `SENTRY_DSN_MACOS`, `SENTRY_DSN_WINDOWS` and `SENTRY_DSN_LINUX` to the packaging scripts as `SENTRY_DSN`. The `SENTRY_DSN` environment variable also serves development. A build without a DSN never asks and shows no setting.
- Sent: unhandled crashes, sessions under the release `tilawa-<platform>@<version>`, app hangs on macOS, and one `first-audio` transaction per playback start. Automatic performance instrumentation is off.
- Exclude breadcrumbs, request URLs, failed-request events, device and host names, time zone, locale, reciter, surah and search text. Log playback failure domain and code only.
- Each Sentry project must also turn on Prevent Storing of IP Addresses and keep server-side data scrubbing on. These are project settings, outside the app, and all three have them (2026-12-08). Sentry still derives a country (`user.geo`) from the connection; the address itself is not stored.
- WinUI's `Application.UnhandledException` and Gir.Core's `GLib.UnhandledException` are captured explicitly. Sentry captures AppDomain and unobserved-task exceptions itself. Gir.Core still exits with code 1 after its handler.
- WinUI fails fast (stowed exception `0xc000027b`) on an exception in a `DispatcherQueue` callback, without raising `Application.UnhandledException`. Every `TryEnqueue` and timer `Tick` therefore goes through `Diagnostics.Enqueue` or `Diagnostics.Guard`, which report the crash first. Sentry's own WinUI hook is off (`DisableWinUiUnhandledExceptionIntegration`), so each crash is reported once. Exceptions from `async void` handlers already reach `Application.UnhandledException`.
- The macOS release job uploads the release binary's dSYM with `sentry debug-files upload` when the `SENTRY_AUTH_TOKEN` secret exists. Without it, TilawaMac frames show addresses only. .NET frames carry method names without an upload.
- A native fault inside `kn_tilawa_core.dll` or `libkn_tilawa_core.so` ends the .NET process unseen by the managed SDK. Windows Error Reporting and systemd-coredump record it. Capturing it needs sentry-native, which is deferred until such a crash is seen.
- Gir.Core 0.8.1 cannot parse a GStreamer error message, so the Linux log records the failure without its domain and code.
- Android and iOS have no diagnostics yet. This is a tracked parity gap.

## Application updates

Decided 2026-12-07 (updated 2026-12-08 for native installers across all three desktop platforms). Updates follow each platform's native distribution and trust model; the shared core owns none of it.

| Concern | macOS | Windows | Linux |
|---|---|---|---|
| Mechanism | Sparkle 2.10.1 (`Sparkle.xcframework` binary target) | Velopack 1.2.161 (`Tilawa-Setup.exe` in-app delta updates) or Microsoft Store (`StoreContext`) | GPG-signed APT (`.deb`) and DNF (`.rpm`) repositories with in-app `latest.json` Software Updater banner; `org.freedesktop.portal.Flatpak.UpdateMonitor` for future Flathub builds |
| In-app UI | *Tilawa → Check for Updates…*, Settings *Updates* section, Sparkle native sheet | Top WinUI 3 `InfoBar` banner + Settings *Updates* section | Top `Adw.Banner` (*Update* / *Restart* / *Download*) |
| Feed hosting | GitHub Pages (`https://ahmedvhashem.dev/Tilawa/appcast.xml`) | GitHub Pages (`https://ahmedvhashem.dev/Tilawa/windows/releases.win.json`) or Microsoft Store | GitHub Pages (`https://ahmedvhashem.dev/Tilawa/apt`, `/rpm/x86_64/`, and `latest.json`) or Flathub |
| Dev / preview behavior | Active in `.app` bundles carrying HTTPS `SUFeedURL` + `SUPublicEDKey` (both notarized and ad-hoc preview releases); inactive in `swift run` | Active in Velopack `Setup.exe` installs (both signed and unsigned preview releases) and Microsoft Store builds; inactive in local `dev-win.ps1` runs | Active in `.deb`/`.rpm` installs built with `UpdateFeedUrl` and Flatpak remote installs; inactive in local `dev-linux.sh` runs and Flathub builds without `UpdateFeedUrl` |

- **macOS signing:** `setup/packaging/package-mac.sh` embeds `Sparkle.framework` into `Tilawa.app/Contents/Frameworks/` and injects `SUFeedURL`, `SUPublicEDKey`, and `SUEnableAutomaticChecks` when `SPARKLE_PUBLIC_ED_KEY` is set. `setup/packaging/sign-mac.sh` signs Sparkle's nested components (`Installer.xpc`, `Downloader.xpc`, `Autoupdate`, `Updater.app`), `Sparkle.framework`, and `Tilawa.app` inside-out (never `codesign --deep`). Because Sparkle 2 verifies updates with EdDSA (`SUPublicEDKey` + `sparkle:edSignature`), both notarized Developer ID releases and ad-hoc preview releases support in-app Sparkle updates.
- **Windows Velopack & MSIX/Store coexistence:** `TilawaWindows.csproj` defines `DISABLE_XAML_GENERATED_MAIN` (`Program.cs`) and conditionally references `Velopack` (`TILAWA_VELOPACK`) only when `WindowsPackageType == None`—keeping signed MSIX and Microsoft Store builds 100% free of third-party updater binaries and without declaring the restricted `packageManagement` capability. `setup/packaging/package-windows-velopack.ps1` packs `Tilawa-v<VERSION>-windows-x64-Setup.exe` (`--packId com.hashem.Tilawa`, `--runtime win-x64`, installing per-user into `%LOCALAPPDATA%\com.hashem.Tilawa` so user data in `%LOCALAPPDATA%\Tilawa` is preserved across installs and uninstalls, with Start Menu/Desktop shortcuts and Windows Installed Apps registration), `-full.nupkg`, automatic `-delta.nupkg` binary patches, and `releases.win.json`. In-app `TilawaVelopackSource` fetches `https://ahmedvhashem.dev/Tilawa/windows/releases.win.json` (avoiding GitHub API rate limits), streams `.nupkg` assets from verified HTTPS GitHub Release URLs while Velopack validates SHA-256/SHA-1 hashes, and applies + restarts after flushing the listening session. Microsoft Store (`StoreContext`) updates remain active for Store MSIX builds.
- **Linux `.deb`/`.rpm` repositories & Flathub support:** `setup/packaging/package-linux-deb.sh` and `setup/packaging/package-linux-rpm.sh` package `/opt/tilawa`, `/usr/bin/tilawa`, desktop/metainfo/icon assets, and embedded repository configurations (`/etc/apt/sources.list.d/tilawa.sources` + `/usr/share/keyrings/tilawa-archive-keyring.gpg` for `.deb`; `/etc/yum.repos.d/tilawa.repo` + `/etc/pki/rpm-gpg/RPM-GPG-KEY-tilawa` for `.rpm`). `setup/publishing/build-linux-repos.sh` generates GPG-signed `apt/` (`InRelease`/`Release.gpg`) and `rpm/x86_64/` (`repodata/repomd.xml.asc`) repositories on GitHub Pages so OS Software Updaters (`apt`/`dnf`/Ubuntu Software Updater/GNOME Software) upgrade Tilawa automatically. In-app, `.deb`/`.rpm` builds check `latest.json` and open the native Software Updater (or release download page fallback). Flatpak packaging (`setup/packaging/package-linux-flatpak.sh`) and `org.freedesktop.portal.Flatpak.UpdateMonitor` + `FLATPAK_SPAWN_FLAGS_LATEST_VERSION` remain intact for CI headless smoke testing and future Flathub submission.
- **Two-stage CI publishing:** `.github/workflows/desktop-release.yml` builds and attaches macOS `.zip` + `.sparkle.json`, Windows Velopack `Setup.exe` + `.nupkg` + `releases.win.json` (plus signed `.msix` when `unsigned_preview: false`), and Linux `.deb` + `.rpm` on the **draft** release without touching live feeds. `.github/workflows/publish-update-feeds.yml` runs when a non-draft GitHub Release is published, edited, or deleted (or manually dispatched), builds `appcast.xml`, `windows/releases.win.json`, `latest.json`, and GPG-signed `apt/` + `rpm/x86_64/` repositories, and deploys them to GitHub Pages—preventing live feeds from ever pointing at unpublished draft URLs. The same job publishes the product website from `website/`, English at the Pages root and Arabic at `ar/`, copying the `docs/images` screenshots and the app icon beside it; the page reads `latest.json` for its download links. A push to `main` that changes `website/` or `docs/images/` redeploys it. Once any stable (`prerelease: false`) release exists for a feed, prereleases are excluded from that feed so preview tags never shadow stable releases.
- **Required GitHub configuration for live feeds:** Enable GitHub Pages (source: *GitHub Actions*), add `SPARKLE_PRIVATE_KEY` and `LINUX_GPG_PRIVATE_KEY` as repository secrets, and add `SPARKLE_PUBLIC_ED_KEY` and `LINUX_GPG_PUBLIC_KEY` as repository variables (or secrets). Optional `TILAWA_UPDATES_BASE_URL` overrides the default GitHub Pages base URL.
- Android and iOS receive updates natively via Google Play and the App Store.

## Testing and CI

Use native CI hosts and record cross-platform results in the [evidence log](verification/parity.md). A build on one host proves only that host.

Hosted CI builds all five apps, and desktop prereleases build macOS, Windows and Linux. The Android lane runs JVM tests and lint and builds the release and instrumentation APKs, but does not yet run the instrumentation tests on an emulator. The iOS lane runs the unit tests and the UI journey on a simulator.

| CI lane | Required checks |
|---|---|
| Shared | Common unit tests, API compatibility, content/timing validation and durable-document round-trip tests |
| Android | JVM/unit tests, Compose UI smoke test and Media3 lifecycle test |
| iOS | Swift Export build, Swift compile and simulator flow test |
| macOS ARM64 | Swift Export build, Swift build, product-flow test and packaging smoke test |
| Windows x64 | Native core/NuGet generation, WinUI build, generated-binding lifecycle test and MSIX smoke test |
| Linux x64 | Native core/NuGet generation, Gir.Core app build, GTK/GStreamer integration test and Flatpak smoke test |

The minimum cross-platform acceptance slice is one reciter, two surahs, streaming, seek, one resumed session after restart, one collection item, native system controls, cancellation and one visible failure and retry path.

Each platform CI lane additionally writes a document on its real target and reads it back in a second process.

## Definition of done for a feature

A feature is complete only when:

- Its product behavior is defined in `PRODUCT.md`.
- Shared logic is implemented once when the behavior is genuinely shared.
- Every supported application has the equivalent behavior or an explicitly tracked parity gap.
- Each application uses native UI and platform integration rather than imitating macOS controls.
- Cancellation, failures, offline behavior and accessibility are handled.
- The relevant native build and smallest meaningful test pass on the target OS.
