# Tilawa application stack

Status: authoritative target architecture. Updated 2026-12-11.

This document is the only technical architecture source of truth for Tilawa. Product behavior and features are defined in [PRODUCT.md](PRODUCT.md).

## Architecture decision

Tilawa uses a Kotlin Multiplatform shared core and five platform-native application shells.

```text
Kotlin Multiplatform shared core
├── Android: Kotlin/JVM API → Kotlin + Jetpack Compose
├── iOS: Kotlin/Native XCFramework → SKIE Swift overlay → Swift + SwiftUI
├── macOS: Kotlin/Native XCFramework → SKIE Swift overlay → Swift + SwiftUI
├── Windows: Kotlin/Native DLL → kotlin-native-nuget → C# + WinUI 3
└── Linux: Kotlin/Native .so → kotlin-native-nuget → C# host
                                      └── Gir.Core → GTK 4 + libadwaita
```

The governing boundary is:

> Share product logic and portable infrastructure. Implement UI, navigation, media playback, lifecycle, background execution and operating-system integration natively in each platform shell.

### Current implementation focus

- Build the audio player and its surrounding listening functionality first: fast playback startup decoupled from timing fetches, native playback engines, the persistent player bar, lifecycle, system media controls, queue and continuous surah navigation.
- Build history and collections on the durable library store with provider- and revision-namespaced identities, proved on all five targets.
- Defer downloads, the reader (verse-level sync only in a later unnamed version) and ayah bookmarks (product scope change, 2026-11-23). The shared download store and bundled text stay: the text validates timing and supplies ayah counts.
- Defer fixed-page Mushaf rendering, translations and tafsir. Word-level timing is permanently discarded (2026-12-04).

### Supported targets

| Platform | Required target | Explicitly unsupported |
|---|---|---|
| Android | Kotlin/JVM Android target | — |
| iOS | `iosArm64`, `iosSimulatorArm64` | Intel simulator support unless later required |
| macOS | `macosArm64` | `macosX64` |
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

## Shared-core responsibilities

The KMP shared module owns logic that must behave identically everywhere:

- Reciter, riwayah, recording edition, surah, verse and timing models.
- Catalog retrieval and mapping.
- Recording identity and text/audio/timing compatibility rules.
- Featured-reciter ordering rules.
- The reciter filter's choices: `allEditions()` returns the chips as `EditionsResult.filterRiwayat` and `filterStyles`, and the rest, for each group's More menu, as `moreRiwayat` and `moreStyles`.
- Playback-track and queue policy, including play-all and shuffle order, but not the audio engine.
- Pure position-to-ayah resolution using the native player's reported position.
- Download metadata, desired state, byte accounting and reconciliation policy, but not OS background execution.
- Listening sessions: identity, last media position, derived ayah, heard fraction and newest-first ordering.
- Collections: identity, the pinned Favorites rule, manual order, item validity and the reciters Favorites keeps.
- Ayah bookmarks: edition, surah, ayah and media position identity.
- Storage-budget accounting: used bytes, per-reciter totals and the limit-reached decision.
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

Popular KMP libraries may be added when needed and when all required targets are verified. Expected foundations include Kotlin coroutines and Flow, kotlinx.serialization, kotlinx-datetime, Ktor and Multiplatform Settings. Logging is native to each shell (see Monitoring and diagnostics), so the shared core has no logging library. A database, dependency-injection framework, navigation framework or caching framework is not required until a real feature needs it.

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
| Downloads | Media3 `DownloadService` for media; WorkManager only for appropriate deferrable work |
| Images | Platform-supported loading; Coil only when remote-image caching is actually needed |
| Distribution | Android App Bundle through Google Play-compatible tooling |

The application must handle audio focus, interruptions, media notification controls, Bluetooth/headset actions, process recreation and adaptive window sizes according to Android guidance.

Primary references: [Jetpack Compose](https://developer.android.com/develop/ui/compose), [adaptive layouts](https://developer.android.com/develop/ui/compose/layouts/adaptive), [Media3 background playback](https://developer.android.com/media/media3/session/background-playback), [Media3 downloads](https://developer.android.com/media/media3/exoplayer/downloading-media).

### iOS

| Concern | Decision |
|---|---|
| Language | Swift |
| Shared integration | Kotlin/Native XCFramework enhanced by SKIE |
| UI | SwiftUI, with UIKit only when it provides a required system capability |
| Navigation | `NavigationStack` and `NavigationSplitView` as appropriate for the device class |
| State/lifecycle | Swift Observation and structured concurrency around the SKIE-exposed API |
| Media | AVFoundation `AVPlayer`; `AVQueuePlayer` only when a real multi-track queue requires it |
| System playback | `AVAudioSession`, Now Playing information and remote commands |
| Downloads | Background `URLSession`, with app-owned file validation and metadata |
| Distribution | Signed App Store archive |

SKIE is the selected Swift interop layer. It augments the Objective-C-compatible Kotlin framework with a Swift overlay for better Swift-facing types, coroutine APIs and Flow consumption. Kotlin Swift Export is not used alongside it.

Primary references: [SKIE](https://skie.touchlab.co/intro), [SwiftUI navigation](https://developer.apple.com/documentation/swiftui/navigation), [AVPlayer](https://developer.apple.com/documentation/avfoundation/avplayer), [background downloads](https://developer.apple.com/documentation/foundation/downloading-files-in-the-background).

### macOS

| Concern | Decision |
|---|---|
| Language | Swift |
| Shared integration | `macosArm64` Kotlin/Native XCFramework enhanced by SKIE |
| UI | SwiftUI, with AppKit for capabilities not adequately exposed by SwiftUI |
| Navigation | Native macOS split views, sidebars, commands and window behavior |
| State/lifecycle | Swift Observation and structured concurrency around the SKIE-exposed API |
| Media | AVFoundation `AVPlayer` owned at application level |
| System playback | Now Playing, remote commands, media keys and interruption handling |
| Downloads | Deferred with the product feature; background `URLSession` and atomic replacement when it returns |
| Materials | Liquid Glass on macOS 26+: system sidebar, toolbar, search and segmented controls, a full-width glass player bar floating over the content, glass (`.glass`, `.glassProminent`) action buttons, and reciter filters as glass chips (`FilterChips`). Content cards stay opaque. The bar lives in its own `NSHostingView`, added to the window's frame view above the content view (`FloatingPlayerBar`). `NavigationSplitView`'s columns are AppKit views stacked over anything SwiftUI floats on top of them, so a SwiftUI overlay or `safeAreaInset` let clicks through to rows beneath and was covered by pushed pages. Scroll views get the bar's height as bottom `contentMargins` so every page ends above it Below macOS 26 the same views fall back to flat fills through `DesignSystem/Glass.swift` and `PillButton` |
| SDK stamp | `Package.swift` links with `-platform_version macos 13.0 26.0`. SwiftPM's default `swiftbuild` backend otherwise stamps the deployment target (13.0) as the SDK version, and AppKit then runs the app in pre-26 compatibility mode with no Liquid Glass chrome. Check with `otool -l .build/debug/TilawaMac \| grep -A5 LC_BUILD_VERSION` |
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
| Downloads | Windows Background Transfer when work must survive suspension; `HttpClient` otherwise |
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
| Downloads | .NET `HttpClient`, resumable requests where supported and atomic file replacement |
| Distribution | x64 `.deb` (APT repo) and `.rpm` (DNF repo) packages; Flatpak retained for future Flathub submission |

The Linux C# host has two independent dependency paths:

- The Tilawa shared-core NuGet supplies generated C# bindings and the Kotlin/Native `.so` runtime asset.
- Gir.Core supplies C# bindings for GTK 4, libadwaita, GStreamer and other GObject libraries.

Gir.Core does not package Tilawa's Kotlin core, and `kotlin-native-nuget` does not provide GNOME UI bindings. The Flatpak/runtime must provide the required native GTK, libadwaita and GStreamer libraries.

Primary references: [Gir.Core](https://github.com/gircore/gir.core), [libadwaita](https://gnome.pages.gitlab.gnome.org/libadwaita/), [GNOME HIG](https://developer.gnome.org/hig/), [MPRIS](https://specifications.freedesktop.org/mpris-spec/latest/).

## Interop rules

### Apple

- Export a narrow Objective-C-compatible framework surface.
- Use SKIE for the Swift overlay and Flow/coroutine ergonomics.
- Prefer immutable values and explicit cancellation/lifecycle ownership.
- Keep UI-specific Swift models in the Swift application when they do not belong to shared product logic.
- Pin SKIE and Kotlin to a documented compatible pair.

### Windows and Linux

- Publish the shared core as a RID-aware NuGet package using `kotlin-native-nuget`.
- Include only the public packages intended for native applications.
- Prefer bridge-supported primitives, values, collections, suspend functions and flows.
- Dispose generated wrapper objects deterministically where required.
- Propagate cancellation, failures and nullability without converting them to empty success values.
- Pin the plugin and diff generated bindings during upgrades.
- Run generated-binding smoke tests on both Windows and Linux.

`kotlin-native-nuget` is currently pre-1.0. Its Windows x64 target is exercised upstream; its Linux targets are mapped but are not exercised in upstream CI. Tilawa therefore requires its own Linux integration test and release gate. Gir.Core is also pre-1.0, so its version is pinned and upgrades require a native UI/media smoke test.

The initial shared toolchain must use the intersection supported by SKIE and `kotlin-native-nuget`. As of this decision, that intersection is Kotlin 2.4.10. Re-check both compatibility tables before any upgrade.

References: [NuGet compatibility and targets](https://github.com/xxfast/kotlin-native-nuget/blob/main/docs/topics/prerequisites.md), [SKIE compatibility](https://skie.touchlab.co/intro), [Kotlin/Native target support](https://kotlinlang.org/docs/native-target-support.html).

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
| Download a surah (later) | Download identity, requested state and metadata rules | Background transfer, file destination, permissions and OS scheduling |
| Navigate reciter → edition → surahs | Available entities and selection state | Navigation container, transitions, restoration and window/device adaptation |
| Open the reader from the player bar (later) | Nothing; the reader reads existing playback state | Overlay presentation, focus movement, focus mode and the guarantee that audio is untouched |
| Resume a surah | Session identity, stored media position and derived ayah | Seeking the engine to that position and restoring the screen |
| Keep a collection | Collection and item identity, manual order and validity | Reorder gesture, rename affordance, drag and drop and list animation |
| Bookmark an ayah (later) | Edition, surah, ayah and media position | Creation affordance, list presentation and opening the reader at that ayah |
| Report storage use | Byte totals, per-reciter grouping and the limit decision | Budget control, disk reporting and the platform storage-management entry point |
| Search the library | Normalized matching predicates over shared entities | Search field, debounce, result presentation and the no-results state |
| Display an error | Stable error meaning and retry eligibility | Native message, alert, inline state and accessibility announcement |

## Persistence and content

Tilawa has one durable store: serialized documents on disk, owned by the shared core.

A document is read once into memory, changed there and rewritten whole. Writes go to a temporary file and then atomically replace the target, so a crash mid-write never leaves a partial document.

| Document | Holds |
|---|---|
| `downloads.json` | Download records (no v1 writer since downloads were deferred) |
| `sessions.json` | Listening sessions with media position, derived ayah and heard fraction (`LibraryStore`) |
| `collections.json` | Favorites first, then user collections with their manual order and items (`LibraryStore`) |
| `bookmarks.json` | Ayah bookmarks, when they return with the reader |
| `preferences.json` | Last selected filters, when a preference needs persisting |

This fits the data. The whole library is a few thousand small records on one device. Ordering, day grouping, per-reciter grouping, byte sums and name search are operations on an in-memory list, not queries that need an index. Rewriting one document costs a few hundred kilobytes.

T2 selected this over SQL and recorded the evidence. Quran text search stays a later feature, and it would index the bundled text, not this store.

Store enough durable metadata to reopen downloaded audio after restart. Resolve verified local files before requiring the network. Write downloads to a temporary file, validate completion, then atomically replace the final file. Reconcile missing, partial and corrupt files at startup.

Content packages must record source, edition, riwayah/layout compatibility, revision, checksum, license and notices. Audio timing must identify the exact recording revision it describes.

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
- Each app decides the display name in one place per model (`displayName`, `secondaryName` on chapters, and `displayStyle` on macOS; `DisplayName`, `SecondaryName` and `DisplayStyle` in C#). Reciter names carry no secondary Arabic text outside Arabic (macOS updated 2026-12-11; Windows and Linux pending parity); in Arabic, chapter secondary names are also null.
- `.resx` translations sit beside each table as `Strings.ar.resx`. `sync_strings.py` prunes keys the code no longer uses and reports untranslated ones. Arabic plural keys carry the CLDR forms `zero`, `one`, `two`, `few`, `many` and `other`, and `L.N` picks the form by the CLDR rule.

### Choosing the language

| Platform | Mechanism |
|---|---|
| macOS | `LanguageChoice` writes the app's `AppleLanguages` default, the same list System Settings › Language & Region › Applications sets. Before `TilawaMacApp.main()`, `applyAtLaunch` sets `AppleTextDirection` and an `AppleLocale` with `numbers=arab` in Arabic, and clears both otherwise, since AppKit mirrors only with the first and Foundation formats Arabic-Indic digits only with the second. Restart Now opens a new instance and quits; a build run from the terminal has no bundle to reopen, so it shows the note only |
| Windows | `Preferences.Language` (`"en"`, `"ar"` or null). `App.OnLaunched` calls `L.Start` before any text loads and sets `ApplicationLanguages.PrimaryLanguageOverride` for WinUI's own strings. Arabic sets the root `FlowDirection` to right to left. Restart Now uses `AppInstance.Restart`. `Package.appxmanifest` declares the `ar` resource |
| Linux | `preferences.json` `Language`. `Program.cs` reads it, calls `L.Start` and exports `LANGUAGE` for GTK's own strings before GTK starts, then sets `Gtk.Widget.SetDefaultDirection` before the window exists, since `gtk_init` sets it from the system locale |

- .NET formats every culture with ASCII digits. `L.Digits` maps them to Arabic-Indic digits and `,` to `٬` in Arabic, `L.Number` formats a count, and `L.F` passes numbers and dates through `L.Digits`, keeping format specifiers such as `{0:N0}`. Text built without `L`, such as a clock time, calls `L.Digits` itself.
- Surah-number search accepts Arabic-Indic and Persian digits: `asciiDigits` on macOS, `AsciiDigits()` on Windows and `char.GetNumericValue` on Linux.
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
| Crash reporting | — | sentry-cocoa 9.35.0, SwiftPM | Sentry 7.0.1, NuGet | Sentry 7.0.1, NuGet |

- Each platform has its own Sentry project: `tilawa-macos`, `tilawa-windows` and `tilawa-linux` in the `ahmed-hashem` organization, EU region (created 2026-12-08). The DSN is set at build time: the `SentryDSN` Info.plist key on macOS, `-p:SentryDsn=` on Windows and Linux. `desktop-release.yml` passes the repository variables `SENTRY_DSN_MACOS`, `SENTRY_DSN_WINDOWS` and `SENTRY_DSN_LINUX` to the packaging scripts as `SENTRY_DSN`. The `SENTRY_DSN` environment variable also serves development. A build without a DSN never asks and shows no setting.
- Sent: unhandled crashes, sessions under the release `tilawa-<platform>@<version>`, app hangs on macOS, and one `first-audio` transaction per playback start. Automatic performance instrumentation is off.
- Never sent: breadcrumbs (`maxBreadcrumbs` 0), request URLs or failed-request events, the device or host name, the time zone, the locale, and any reciter, surah or search text. Logged playback failures carry an error domain and code, never the file URL. Envelopes from the .NET configuration were captured on a local server on 2026-12-05: sessions, the transaction and an unhandled crash arrive, with only the random installation ID.
- Each Sentry project must also turn on Prevent Storing of IP Addresses and keep server-side data scrubbing on. These are project settings, outside the app, and all three have them (2026-12-08). Sentry still derives a country (`user.geo`) from the connection; the address itself is not stored.
- WinUI's `Application.UnhandledException` and Gir.Core's `GLib.UnhandledException` are captured explicitly. Sentry captures AppDomain and unobserved-task exceptions itself. Gir.Core still exits with code 1 after its handler.
- WinUI fails fast (stowed exception `0xc000027b`) on an exception in a `DispatcherQueue` callback, without raising `Application.UnhandledException`. Every `TryEnqueue` and timer `Tick` therefore goes through `Diagnostics.Enqueue` or `Diagnostics.Guard`, which report the crash first. Sentry's own WinUI hook is off (`DisableWinUiUnhandledExceptionIntegration`), so each crash is reported once. Exceptions from `async void` handlers already reach `Application.UnhandledException`.
- The macOS release job uploads the release binary's dSYM with `sentry debug-files upload` when the `SENTRY_AUTH_TOKEN` secret exists. Without it, TilawaMac frames show addresses only. .NET frames carry method names without an upload.
- Verified 2026-12-08: a test error from each running app arrived in its project. They were a macOS `NSException`, Windows exceptions from a XAML event, a `DispatcherQueue` callback and an `async void` handler, and a Linux GLib callback exception. A macOS crash symbolicated to file and line after its dSYM upload.
- A native fault inside `Shared.dll` or `libShared.so` ends the .NET process unseen by the managed SDK. Windows Error Reporting and systemd-coredump record it. Capturing it needs sentry-native, which is deferred until such a crash is seen.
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

- **macOS signing:** `setup/package-mac.sh` embeds `Sparkle.framework` into `Tilawa.app/Contents/Frameworks/` and injects `SUFeedURL`, `SUPublicEDKey`, and `SUEnableAutomaticChecks` when `SPARKLE_PUBLIC_ED_KEY` is set. `setup/sign-mac.sh` signs Sparkle's nested components (`Installer.xpc`, `Downloader.xpc`, `Autoupdate`, `Updater.app`), `Sparkle.framework`, and `Tilawa.app` inside-out (never `codesign --deep`). Because Sparkle 2 verifies updates with EdDSA (`SUPublicEDKey` + `sparkle:edSignature`), both notarized Developer ID releases and ad-hoc preview releases support in-app Sparkle updates.
- **Windows Velopack & MSIX/Store coexistence:** `TilawaWindows.csproj` defines `DISABLE_XAML_GENERATED_MAIN` (`Program.cs`) and conditionally references `Velopack` (`TILAWA_VELOPACK`) only when `WindowsPackageType == None`—keeping signed MSIX and Microsoft Store builds 100% free of third-party updater binaries and without declaring the restricted `packageManagement` capability. `setup/package-windows-velopack.ps1` packs `Tilawa-v<VERSION>-windows-x64-Setup.exe` (`--packId com.hashem.Tilawa`, `--runtime win-x64`, installing per-user into `%LOCALAPPDATA%\com.hashem.Tilawa` so user data in `%LOCALAPPDATA%\Tilawa` is preserved across installs and uninstalls, with Start Menu/Desktop shortcuts and Windows Installed Apps registration), `-full.nupkg`, automatic `-delta.nupkg` binary patches, and `releases.win.json`. In-app `TilawaVelopackSource` fetches `https://ahmedvhashem.dev/Tilawa/windows/releases.win.json` (avoiding GitHub API rate limits), streams `.nupkg` assets from verified HTTPS GitHub Release URLs while Velopack validates SHA-256/SHA-1 hashes, and applies + restarts after flushing the listening session. Microsoft Store (`StoreContext`) updates remain active for Store MSIX builds.
- **Linux `.deb`/`.rpm` repositories & Flathub support:** `setup/package-linux-deb.sh` and `setup/package-linux-rpm.sh` package `/opt/tilawa`, `/usr/bin/tilawa`, desktop/metainfo/icon assets, and embedded repository configurations (`/etc/apt/sources.list.d/tilawa.sources` + `/usr/share/keyrings/tilawa-archive-keyring.gpg` for `.deb`; `/etc/yum.repos.d/tilawa.repo` + `/etc/pki/rpm-gpg/RPM-GPG-KEY-tilawa` for `.rpm`). `setup/build-linux-repos.sh` generates GPG-signed `apt/` (`InRelease`/`Release.gpg`) and `rpm/x86_64/` (`repodata/repomd.xml.asc`) repositories on GitHub Pages so OS Software Updaters (`apt`/`dnf`/Ubuntu Software Updater/GNOME Software) upgrade Tilawa automatically. In-app, `.deb`/`.rpm` builds check `latest.json` and open the native Software Updater (or release download page fallback). Flatpak packaging (`setup/package-linux.sh`) and `org.freedesktop.portal.Flatpak.UpdateMonitor` + `FLATPAK_SPAWN_FLAGS_LATEST_VERSION` remain intact for CI headless smoke testing and future Flathub submission.
- **Two-stage CI publishing:** `.github/workflows/desktop-release.yml` builds and attaches macOS `.zip` + `.sparkle.json`, Windows Velopack `Setup.exe` + `.nupkg` + `releases.win.json` (plus signed `.msix` when `unsigned_preview: false`), and Linux `.deb` + `.rpm` on the **draft** release without touching live feeds. `.github/workflows/publish-update-feeds.yml` runs when a non-draft GitHub Release is published, edited, or deleted (or manually dispatched), builds `appcast.xml`, `windows/releases.win.json`, `latest.json`, and GPG-signed `apt/` + `rpm/x86_64/` repositories, and deploys them to GitHub Pages—preventing live feeds from ever pointing at unpublished draft URLs. The same job publishes the product website from `website/`, English at the Pages root and Arabic at `ar/`, copying the `docs/images` screenshots and the app icon beside it; the page reads `latest.json` for its download links. A push to `main` that changes `website/` or `docs/images/` redeploys it. Once any stable (`prerelease: false`) release exists for a feed, prereleases are excluded from that feed so preview tags never shadow stable releases.
- **Required GitHub configuration for live feeds:** Enable GitHub Pages (source: *GitHub Actions*), add `SPARKLE_PRIVATE_KEY` and `LINUX_GPG_PRIVATE_KEY` as repository secrets, and add `SPARKLE_PUBLIC_ED_KEY` and `LINUX_GPG_PUBLIC_KEY` as repository variables (or secrets). Optional `TILAWA_UPDATES_BASE_URL` overrides the default GitHub Pages base URL.
- Android and iOS receive updates natively via Google Play and the App Store.

## Testing and CI

Use native CI hosts and do not treat compilation on one host as five-platform proof.

Hosted CI and desktop prereleases build macOS, Windows, and Linux. The Android and iOS lanes below describe the checks planned for mobile.

| CI lane | Required checks |
|---|---|
| Shared | Common unit tests, API compatibility, content/timing validation and durable-document round-trip tests |
| Android | JVM/unit tests, Compose UI smoke test and Media3 lifecycle test |
| iOS | XCFramework/SKIE build, Swift compile and simulator flow test |
| macOS ARM64 | XCFramework/SKIE build, Swift build, product-flow test and packaging smoke test |
| Windows x64 | Native core/NuGet generation, WinUI build, generated-binding lifecycle test and MSIX smoke test |
| Linux x64 | Native core/NuGet generation, Gir.Core app build, GTK/GStreamer integration test and Flatpak smoke test |

The minimum cross-platform acceptance slice is one reciter, two surahs, streaming, seek, one resumed session after restart, one collection item, native system controls, cancellation and one visible failure and retry path.

Each platform CI lane additionally writes a document on its real target and reads it back in a second process.

## Version 1 technical implementation plan

### Planning rules

- Deliver one complete user journey before widening catalog or feature scope.
- Reuse the existing shared models, repository, tests and macOS screens where they satisfy this document.
- Replace target-incompatible code directly; do not preserve two bridge or shell implementations.
- Keep each native player inside its application. Share inputs, timing rules and durable metadata, not a universal player abstraction.
- Keep the current Quran rendering unchanged unless the reader specification in `PRODUCT.md` requires the change.
- Add no backend, dependency-injection framework or shared navigation framework in v1.
- Keep exactly one durable store mechanism. Every new entity is another document, never a second mechanism.
- Do not implement anything from `PRODUCT.md`'s later-feature list.
- Do not leave inactive future controls in a v1 interface.

### Current implementation baseline

| Area | Starting point | V1 gap |
|---|---|---|
| Shared core | Reciters, editions, chapters, bundled verses, MP3Quran client, playback track, timing, download-state, sessions and collections exist | Search normalization and shuffle order |
| macOS | The redesign's five screens, sidebar, persistent player bar, queue, history and collections exist (2026-11-23) | Acceptance evidence, materials and contrast checks, and the accessibility pass |
| Android | Compose template consumes shared Kotlin directly | Entire v1 product slice and Media3 integration |
| iOS | SwiftUI template consumes the Kotlin framework | SKIE and the entire v1 product slice |
| Windows | The macOS screens, player bar, queue, history, collections and settings run on the generated NuGet API, and a signed x64 MSIX builds (2026-12-05) | The clean MSIX install, and the failure-state and Narrator checks |
| Linux | Native C#/.NET Gir.Core v1 app with GStreamer, MPRIS and shared library storage. Installed Flatpak verified on GNOME Wayland and X11. | Five-platform release comparison |
| Delivery | Local shared/macOS builds are available | Native-host CI, packaging, clean-install and parity evidence |

### Phase dependency

```text
T0 Interop and toolchain proof
└── T1 Shared v1 contract and correctness
    └── T2 Durable library store on all five targets
        └── T3 Canonical macOS v1
            ├── T4 Android v1
            ├── T5 iOS v1
            ├── T6 Windows v1
            └── T7 Linux v1
                └── T8 Parity and release validation
```

**Current gate (2026-09-22): T0 is complete. T2 has chosen and proved its store on a macOS host; only its Windows and Linux CI cross-process check is open, so the library increments may start. T1 is complete for the audio scope and reopened for the redesign's library scope. P0 is reopened for the redesign's interaction contract. T3 work may proceed. The exact audio/timing revision binding stays deferred and blocks only future timing and highlighting changes, not core playback.**

T4 to T7 may proceed independently after T3 locks the behavior. They are complete only when T8 verifies the same acceptance journey on every target.

### T0 — Prove the selected toolchain and interop

Goal: make the smallest real shared API call from each selected native stack before building more UI.

Tasks:

- [x] Record a green baseline for shared tests and the current macOS build.
- [x] Align Kotlin, KSP, Gradle, SKIE and `kotlin-native-nuget` on one pinned compatibility set.
- [x] Remove the `macosX64` target and all Intel macOS packaging configuration.
- [x] Configure SKIE for `iosArm64`, `iosSimulatorArm64` and `macosArm64` frameworks.
- [x] Confirm a Swift caller can await one shared suspend operation and consume its returned models.
- [x] Configure `kotlin-native-nuget` to publish only the intended shared API for `win-x64` and `linux-x64`.
- [x] Restrict the Windows project and package output to x64.
- [x] Consume the generated core package from the existing WinUI application and call one suspend operation with cancellation and disposal.
- [x] Recreate `linuxApp` as a C#/.NET Gir.Core application using GTK 4 and libadwaita.
- [x] Consume the Linux core package and call the same suspend operation from the GLib main context.
- [x] Add minimal macOS, Windows and Linux CI lanes for framework/NuGet generation and consumer compilation.

Acceptance:

- Android calls the shared core directly.
- iOS and macOS compile against the SKIE-enhanced framework.
- Windows and Linux load the RID-specific native asset from the generated NuGet package.
- One reciter-loading call succeeds on all five targets.
- Cancellation and generated-object disposal are exercised on Windows and Linux.
- No unsupported Windows or macOS architecture appears in build or package metadata.

Stop condition: do not begin full Windows or Linux UI work until their generated bindings run on the real target OS.

Status: complete. [Run 35030465383](https://github.com/AhmedvHashem/Tilawa/actions/runs/35030465383), for commit `93d901d`, passed Apple, Windows and Linux on 2026-09-15 (verified 2026-09-21). Windows now uses Ktor WinHTTP; both C# runtime smoke checks pass native loading, catalog access, cancellation, disposal and structured failures. Apple uses Xcode 26.3. Earlier failures are superseded by this run.

T0 acceptance evidence:

- [x] Green Apple CI with Xcode 26.3, framework generation, Swift smoke and iOS compile.
- [x] Green Windows x64 runtime smoke: native load, nonempty live catalog, cancellation and deterministic disposal.
- [x] Green Linux x64 runtime smoke with the same checks.
- [x] Reciter-call runtime evidence from Android and iOS: Pixel 10 emulator and iPhone 17 / iOS 26.2 both displayed “242 reciters available” on 2026-09-15. Android required the missing `INTERNET` permission to stop an OkHttp dispatcher crash.

Local runtime command: `cd Tilawa/macosApp && swift run InteropSmoke`. C# command on each target OS: `dotnet run --project interopSmoke/InteropSmoke.csproj -r win-x64` or `-r linux-x64` from `Tilawa`. Neither a skipped native test nor a cross-compiled executable closes these gates.

### T1 — Stabilize the shared v1 contract

Goal: give every application one reliable, narrow product API.

Tasks:

- [x] Keep `QuranLibrary` as the single exported composition root.
- [x] Export only reciters, editions, chapters, verses, playback-track data, timing resolution and download metadata required by v1.
- [x] Add recording identity: provider, edition, reciter, riwayah, style and provider-folder identity.
- [ ] Establish an immutable recording revision or checksum binding for timing; deferred until timing/highlighting work resumes.
- [x] Add the bundled-content manifest and verify its checksum against both the JSON and all compiled verses.
- [x] Record the owner's 2026-09-21 confirmation that the bundled text is free to use as-is; preserve its revision, checksum and bytes. Keep exact upstream URL/license identifier explicitly unrecorded rather than inventing them.
- [x] Enforce verified-text/riwayah compatibility and match timing by edition ID plus audio folder; reject malformed, overlapping or partial timing.
- [ ] Prove exact timing/audio revision compatibility using the immutable identity above; deferred until timing/highlighting work resumes.
- [x] Return a clearly identified audio-only result when the recording has no compatible bundled text.
- [x] Validate requested surahs against the selected edition before constructing an audio URL.
- [x] Resolve a verified downloaded path before catalog or timing network work.
- [x] Make persistent settings the production default; retain the in-memory store only for tests.
- [x] Add failed download state, enumerate persisted records without network access, and require checksum, positive byte count and matching identity for completed metadata.
- [x] Reconcile missing/corrupt files and mark abandoned transfers failed after the native transfer service confirms they are inactive.
- [x] Add one pure timing resolver with `[start, end)` boundaries, unlabeled regions and repeated occurrences.
- [x] Preserve coroutine cancellation instead of catching it as a normal failure.
- [x] Distinguish successful empty results from retryable transport failures.
- [x] Cache only successful catalog responses and add explicit request timeouts/status validation.
- [x] Keep both timing-discovery and segment-request failures degradable to untimed playback; preserve cancellation and retry discovery after an outage.
- [x] Return expected failures as `QuranFailure(code, retryable, message)` inside typed catalog/edition/surah result values; preserve cancellation as an exception. Native consumers use result fields rather than parsing bridge exception text.

Smallest required tests:

- [x] Compatible and incompatible text/recording combinations.
- [x] Available and unavailable surah selection.
- [x] Local-first playback with the network unavailable.
- [x] Failed first catalog request followed by successful retry.
- [x] Cancellation is not cached as empty data.
- [x] Timing intro, exact boundary, gap, final boundary, missing timing and repeated occurrence.
- [x] Download metadata survives a new shared-store instance and reconciles a missing file.
- [x] Generated Apple, WinUI and Linux consumers compile against the exported API; Windows/Linux runtime smoke checks pass in run 35030465383.

Acceptance: a platform can implement the complete v1 flow without reaching into shared internals or reproducing a domain rule.

Status: complete for the audio-player scope. Reopened on 2026-09-22 for the redesign's library scope. The immutable audio/timing revision binding remains deferred and must be completed before timing or highlighting behavior changes.

#### T1 additions for the redesign

These extend the same exported contract. They depend on T2 for storage, so define the types first and implement persistence after T2 passes.

- [x] Add listening-session identity, last media position, derived ayah, heard fraction and newest-first ordering (`LibraryStore`, `sessions.json`).
- [x] Add collection identity, the pinned Favorites rule and manual ordering (`collections.json`). Items carry a name snapshot so an item whose recording left the catalog stays readable; native shells resolve validity against the catalog.
- [x] Add `allEditions()` so reciter filters need one catalog call, and map MP3Quran's muṣḥaf-named styles to Mujawwad and Muʿallim.
- [ ] Add search normalization and matching predicates for English names, Arabic names, transliterations and surah numbers. Keep display text verbatim. macOS uses Foundation's diacritic- and case-insensitive folding until this lands.
- [ ] Add deterministic play-all and shuffle order for an edition and for a collection. macOS uses the system shuffle until P0 defines the rule.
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
- [ ] An Arabic query and an English query find the same reciter (waits for shared normalization).

`LibraryStoreTest` covers the store; `:shared:macosArm64Test` ran 42 tests with no failures on 2026-11-24.

#### T1 contract and validation evidence

- `reciters()`, `editions()` and `surah()` return `RecitersResult`, `EditionsResult` and `SurahResult`. Check `failure` before consuming content; successful empty lists have no failure. Expected failures carry stable code, retry eligibility and safe display text; cancellation and unexpected exceptions still throw.
- `QuranLibrary.downloads()` exposes persisted metadata before network discovery. Native applications own file inspection and must reconcile records before offering local playback. Metadata checks alone do not verify a file on disk.
- Call `reconcileDownload` only after the OS transfer service confirms no active transfer for that record. A missing/checksum-mismatched/truncated file loses ready status; an abandoned transfer becomes failed and can be retried.
- Bundled text remains enabled under the existing owner decision. Custom imported JSON never inherits the bundled text's verified status.
- MP3Quran timing discovery must match both the edition ID and `folder_url` to the selected audio folder. This prevents mismatched-folder timing; it does not establish immutable audio revision identity. The remaining proof is deferred and must be completed before timing or highlighting behavior changes.
- `hasTiming` means compatible timing is advertised for the edition; a track may still be untimed when its surah timing is missing or invalid. MP3Quran trailing unmapped segments (`ayah > verseCount` without Mushaf polygon/page) normalize to unlabeled `0` regions; upstream-truncated edition `74` (missing the final ayah on 112/114 surahs, verified by `python3 Tilawa/scripts/audit_mp3quran_timing.py`) is excluded from advertising `hasTiming`.
- Run `python3 Tilawa/scripts/check_content.py` from the repository root. It checks the pinned JSON SHA-256, chapter metadata, sequential verse numbers, all 114 chapter dispatches, and exact equality of all 6,236 compiled verses.
- Run `./gradlew :shared:allTests :shared:assembleSharedReleaseXCFramework :shared:packNuget :shared:nugetReportDiagnostics :androidApp:assembleDebug` from `Tilawa`, followed by native consumer builds. Tests now cover timing discovery outage/retry, folder mismatch, invalid surah IDs, cancellation/retry, incompatible riwayah, successful empty catalog caching, incomplete/corrupt metadata and abandoned transfers.
- Source review: [MP3Quran catalog](https://www.mp3quran.net/api/v3/reciters?language=eng), [timed reads](https://www.mp3quran.net/api/v3/ayat_timing/reads), [runner Xcode inventory](https://github.com/actions/runner-images/blob/main/images/macos/macos-15-arm64-Readme.md). Live catalog checked 2026-09-15; Abdul Basit's Mujawwad edition is 51 (53 is Murattal), matching the product seed.

#### Verified locally on 2026-09-15

| Check | Result |
|---|---|
| Shared common tests on macOS ARM64 | 35 passed, zero failures/errors/skips |
| Shared common tests on iOS ARM64 simulator | 35 passed, zero failures/errors/skips |
| JSON/compiled Quran content integrity | 114 chapters and all 6,236 verses match the pinned checksum/data |
| Release XCFramework | iOS device/simulator and macOS, ARM64 only |
| NuGet generation and API diagnostics | Passed; `win-x64` DLL and `linux-x64` shared object only |
| macOS Swift application build | Passed against the updated result API |
| Swift interop runtime | 242 reciters, Al-Fatihah's 7 timing segments, and nonretryable structured unavailable-surah error |
| Android debug build and launch | Passed; emulator displayed 242 reciters after permission fix |
| iOS build and launch | Passed; iPhone 17 / iOS 26.2 displayed 242 reciters |
| C# runtime-smoke and Linux shell compilation | Passed against a fresh generated NuGet, zero compiler warnings/errors |
| Windows/Linux native runtime | Subsequently passed on their actual CI hosts in run 35030465383 |

T3 audio-player work may proceed. A proved audio/timing revision binding is required only before timing or highlighting behavior changes; the text file remains unchanged.

### T2 — Prove the durable library store on all five targets

Goal: choose one store for history, collections, bookmarks and download records, and prove it runs on every target before any feature depends on it.

Decision: **serialized documents on `kotlinx-io`**, not SQL.

Tasks:

- [x] Write the data shape from the `PRODUCT.md` content model: sessions, collections, collection items, bookmarks and download records.
- [x] Apply the dependency policy order and record the candidates with their target support.
- [x] Verify Kotlin/Native support for `mingwX64` before anything else.
- [x] Verify `linuxX64`, `macosArm64`, `iosArm64` and Android support.
- [x] Pin the store version with the existing Kotlin, SKIE and `kotlin-native-nuget` compatibility set.
- [x] Implement the common document store and one platform state directory per target.
- [x] Port `DownloadStore` onto it and delete the two mechanisms it replaced.
- [x] Prove a write in one store instance is readable by the next instance.
- [x] Prove every target compiles and links, including `mingwX64` and `linuxX64` from a macOS host.
- [ ] Prove a cross-process write and read on Windows and Linux CI hosts through the generated NuGet bindings.
- [ ] Add the document round-trip check to every platform CI lane.

#### Candidates and evidence

Checked against Maven Central module metadata on 2026-09-22.

| Candidate | `mingwX64` | `linuxX64` | Verdict |
|---|---|---|---|
| SQLDelight `native-driver` → SQLiter 1.3.3 | artifact published | artifact published | **Rejected.** The artifacts exist, but SQLiter links `-lsqlite3` against a system SQLite. The `mingwX64` target then links only on a Windows host, which breaks local and CI cross-compilation from macOS. |
| `kotlinx-io-core` 0.9.1 | published | published | **Selected.** JetBrains-maintained, covers every target this project builds, needs no system library. |

An earlier comment in `shared/build.gradle.kts` claimed SQLiter publishes no `linuxX64` variant. That was wrong: 1.3.1 and later publish both `linux_x64` and `mingw_x64`. The real constraint is the `-lsqlite3` link, not the missing artifact. The comment is replaced.

SQL was also more machinery than the data needs. See Persistence and content above.

#### What this replaced

`DownloadStore` previously used two mechanisms: Multiplatform Settings on Android, Apple and Windows, and a hand-written POSIX file store on Linux. Both are gone.

- Settings is a preference store. Holding roughly 1,248 download records in `NSUserDefaults` or the Windows registry is the wrong use, and the Windows implementation was `@ExperimentalSettingsImplementation`.
- Multiplatform Settings has no Linux target, which forced the second mechanism in the first place.
- `multiplatform-settings` is removed from the build. Preferences become another document.

#### Verified locally on 2026-09-22

| Check | Result |
|---|---|
| `:shared:allTests` | 36 passed on `macosArm64` and 36 on `iosSimulatorArm64`; zero failures, errors or skips |
| `:shared:linuxX64Binaries` | Linked from a macOS host |
| `:shared:mingwX64Binaries` | Linked from a macOS host |
| `:shared:packNuget`, `:shared:nugetReportDiagnostics` | Passed |
| `:shared:assembleSharedReleaseXCFramework` | Written for iOS device, iOS simulator and macOS, ARM64 only |
| `:androidApp:assembleDebug` | Passed; `TilawaStorageInitializer` merges into the application manifest |

`mingwX64Test` and `linuxX64Test` are skipped on a macOS host because their executables cannot run there. Linking is proved; running stays a CI-host gate, as T0 already requires.

Acceptance:

- One mechanism and one code path serve all five applications.
- A record written by one store instance is readable by the next.
- Windows and Linux exercise the store on their real CI hosts through the generated bindings.
- Cancellation and disposal behave the same as the rest of the shared API.

Status: selected and proved on a macOS host. The remaining gate is the cross-process read on the Windows and Linux CI hosts. Sessions, collections and bookmarks may now be built as further documents.

### T3 — Finish the canonical macOS v1 slice

Goal: build the redesign on macOS and make it the behavior reference for every other application.

Tasks:

- [x] Move `AVPlayer` ownership to an application-level playback controller so playback survives navigation.
- [x] Observe `AVPlayerItem.status`, `AVPlayer.timeControlStatus`, duration, buffering, end and failure instead of inferring state from commands.
- [x] Cancel or generation-guard overlapping reciter, edition and surah loads.
- [x] Continue only through surahs available in the selected edition.
- [x] Use the shared timing resolver and leave intro/gap regions without an ayah position.
- [x] Add Now Playing metadata, remote commands and media-key behavior; macOS has no `AVAudioSession`, so observed `AVPlayer` pause/wait/failure state is its native interruption path.
- [x] Rebuild the information architecture as the redesign defines it: sidebar, Home (featured reciters), Reciters (the whole catalog), the Reciter page with its riwayah tabs and recording chips, History and Collections. Each sidebar destination keeps its own navigation stack.
- [x] Move the player into a persistent 88pt bottom bar present on every screen, including the no-recording state.
- [x] Add search and the reciter filter chips (riwayah, style, Verse Sync, clear).
- [x] Build the library destinations on the T2 store: history and resume, Favorites and user collections.
- [x] Add play all and shuffle for an edition and a collection.
- [ ] Implement loading, buffering, offline, unavailable, error and retry states from `PRODUCT.md` on every screen. Catalog, playback and unavailable-item states exist; an offline banner does not.
- [ ] Apply the redesign's translucent materials, and verify contrast with reduced transparency and increased contrast.
- [ ] Add keyboard navigation, focus labels, VoiceOver labels and scalable text across the whole journey. Rows, controls and the seek bar carry labels; a full VoiceOver pass is still due.
- Deferred with the product scope change on 2026-11-23: downloads and offline restart, the reader overlay, focus mode and text-size controls.

Acceptance: the `PRODUCT.md` v1 acceptance journey passes on macOS ARM64 and becomes the reference recording and screenshots for T4 to T7.

Status: active. The redesign landed on 2026-11-23.

- `Catalog` loads reciters, every edition and the chapters once for the app. `ListeningHistory` and `UserLibrary` republish the shared history and collections, kept apart because playback saves progress every 10 seconds and only History shows it. `NowPlaying` owns the queue: play all, shuffle, continue to the next surah and resume at a stored position.
- Queue, Favorites and collection rows reorder with an in-window lift (`RowLift`), not a system drag: macOS draws a system drag image translucent. The lifted row follows the pointer opaque, its slot shows where it will land, and the gesture reads the current order, since it keeps the closures it started with. Each upcoming queue entry has a stable ID so repeated recordings can be moved or removed independently. Favorites shows its stored order reversed, so a new favorite lands on top, and moves look up indexes in the stored order. Other platforms will adopt the corresponding controls in T4–T7.
- Sessions save on pause, on the end of a surah, before switching surahs, every 10 seconds of playback and on quit.
- Space toggles playback through a key monitor that ignores text input; a bare-Space menu shortcut would swallow spaces in search and name fields.
- Surah lengths are read from each audio file by `AVURLAsset` when a row appears (`SurahLength`), because MP3Quran lists none. It is the same length the player bar shows, and matched a full frame count on constant-bitrate files; a file that changes bitrate part-way can read a few seconds off (two uploads of Alafasy's Al-Baqarah read 17s apart). The shared core builds the file URL (`RecitationEdition.audioUrl`). Lengths are cached for the session only. Other platforms read them through their own player engine.
- Rendering stays local to what changed. `PlaybackClock` holds the 5 Hz position and the current ayah, and only the player bar's time rule and āyah lens observe it. The App and `RootView` own the models without observing them, and the menu commands observe their own. Before this, every position tick rebuilt the whole window (2026-11-24: 60–100% CPU while playing, now ~7%, most of it audio decoding). Environment values must be stable: a `Color` built per render never equals the last one and re-renders every view that reads it. The lens draws between ticks only when a short surah is zoomed past a point a tick (`TimelineView`, up to 30 fps). Each redraw re-renders the bar: smoothing a long surah at 6 fps took playing CPU from 13% to 25% in a debug build (2026-12-09).
- General settings persists appearance and accent in macOS preferences. The chosen accent updates app controls and the floating player bar in place. macOS paints sidebar selection only in the system accent, so the sidebar switches that drawing off per row (`RowHighlightOff`) and draws its own accent fill, gray in an inactive window. A row's selection `.tag` must be its last modifier; a badge or menu after it breaks selection.
- Reciter and recording links and single-click selection with double-click playback are implemented on macOS. Other platform shells will adopt the corresponding navigation, playback controls and settings in T4–T7.
- The Reciter page orders recordings with `RecordingOrder`, and `Catalog` keeps each reciter's recordings in that order, so shortcuts play the recording the page opens on. A recording link (`AppRouter.openRecording`) opens the reciter's page at that recording and surah. The shared core splits a variant note from the style (`RecitationEdition.variant`, `arabicVariant`). Arabic letters and numbers in tiles are centred on their drawn shape (`ArabicGlyph`), since Amiri Quran's tall ascent sits a plainly centred glyph low.
- The shared core shows formal riwayah transliterations by MP3Quran riwayah id and the editorial English names of the featured seed. Saved history and collection items show the catalog's current reciter name, falling back to their snapshot.
- Rendered design references: the canvas boards render offline by inlining their theme variables and running headless Chrome; compared screen by screen on 2026-11-23.
- Checked by hand in the built app on 2026-11-23: browse, filters and no results, edition play, history resume at the stored position after relaunch, row removal, collection creation, the unavailable-item state and the collection filter. Not yet exercised in the app: the row ⋯ and context menus, drag reordering and Space during typing.

### T4 — Implement Android v1

Goal: reproduce the canonical behavior with Android-native Compose and Media3 patterns.

Tasks:

- [ ] Replace the template UI with the canonical destinations and the persistent player bar.
- [ ] Use Material 3 adaptive layouts: phone navigation on compact widths and list/detail or supporting panes when space permits.
- [ ] Use Android ViewModel and lifecycle-aware Flow collection around the direct shared API.
- [ ] Implement application-level playback in a Media3 `MediaSessionService` with ExoPlayer.
- [ ] Connect the UI through a media controller rather than owning ExoPlayer in a composable.
- [ ] Provide media notification, audio focus, noisy-route/headset handling and system transport controls.
- [ ] Bind the library destinations to the shared durable store.
- [ ] Implement every required state from `PRODUCT.md`, including no results and storage budget reached.
- [ ] Add one Compose navigation/UI journey test plus one playback-service lifecycle test.

Acceptance: the full v1 journey passes on a phone-sized emulator and one expanded-width emulator/device.

### T5 — Implement iOS v1

Goal: reproduce the canonical behavior with SwiftUI and Apple media/background APIs.

Tasks:

- [ ] Build Swift-facing adapters only where the SKIE API still needs presentation-friendly shaping.
- [ ] Replace the template with the canonical screens and the persistent player bar.
- [ ] Use `NavigationStack` on compact devices and `NavigationSplitView` where the device/window supports it.
- [ ] Add an application-owned AVPlayer controller with observed playback/buffering/failure state.
- [ ] Add `AVAudioSession`, Now Playing and remote-command integration.
- [ ] Bind the library destinations to the shared durable store.
- [ ] Implement every required state from `PRODUCT.md`, including no results and storage budget reached.
- [ ] Add one XCUITest for the primary journey and a focused test for player lifecycle.

Acceptance: the full v1 journey passes on an iPhone simulator/device and an iPad or regular-width simulator.

### T6 — Implement Windows v1

Goal: reproduce the canonical behavior with WinUI 3 and the generated shared-core NuGet API.

Tasks:

- [x] Remove direct shared-library calls from application UI code; use the generated NuGet API through a small C# application service.
- [x] Implement the canonical pages and the persistent player bar with `NavigationView`, `Frame` and adaptive WinUI layouts. Pages live in one page stack per destination rather than a `Frame`, so each destination keeps its own chain as on macOS.
- [x] Use `MediaPlayer` as an application-owned service and `MediaPlaybackList` only if the v1 chapter-continuation behavior requires it. It does not: `NowPlaying` continues to the next surah.
- [x] Integrate System Media Transport Controls and observed buffering/failure state.
- [x] Handle generated wrapper disposal and cancellation deterministically.
- [x] Bind the library destinations to the shared durable store through the generated bindings.
- [ ] Implement every required state from `PRODUCT.md` with keyboard and Narrator support. The states and keyboard paths exist and every interactive control has a UI Automation name; a live Narrator pass is not yet done.
- [ ] Produce and clean-install a signed-development x64 MSIX package. The package builds and is signed; the clean install is not yet done.

Acceptance: the full v1 journey passes on a clean Windows x64 environment from the installed MSIX package.

Status: active. The macOS feature set landed unpackaged on 2026-12-05.

- `Core/` holds the only callers of the generated API: `Catalog` loads reciters, every edition and the chapters once; `ListeningHistory` and `UserLibrary` republish sessions and collections and dispose each generated wrapper after reading it. `Playback/` mirrors macOS: `PlaybackController` owns one `MediaPlayer` and reports only its observed state, and `NowPlaying` owns the queue, resume and session saves.
- The screens follow the Windows boards (`design/windows/*.dc.html`) and `design/windows/TilawaTokens.xaml`. Pages are built in C#; anything that changes with theme or accent is a XAML style in `Themes/Styles.xaml`, so Light, Dark, System and the three accents switch in place. The sidebar's Library header uses its own template (`NavHeader`): the stock header shows text only and disables its content, which disabled the + button.
- One deliberate departure from the boards, chosen by the product owner on 2026-12-05: the title bar holds the sidebar toggle and then Back (Fluent's `TitleBar` places Back first, so `MainWindow` swaps their columns and their order in the tree, keeping focus order with the visual one; chosen 2026-12-07), and the queue toggle sits in the player bar beside the volume instead of the title bar. Its icon is a play mark leading a list, like Media Player's Play queue, drawn as a `PathIcon` since Segoe Fluent Icons has no such glyph. Closing the sidebar leaves an icon rail, which hides the Library header; Ctrl+N still adds a collection.
- Keyboard: Ctrl+F search, Ctrl+N new collection, Ctrl+Left and Ctrl+Right move between surahs, and Ctrl+Shift+Left and Ctrl+Shift+Right move between āyāt within the current timed surah. Alt+Left and the mouse back button go back, Ctrl+, opens Settings, and Space toggles playback outside text fields. Transport shortcuts preserve text editing while a text field has focus. Enter and double-click activate a row, and rows expose Invoke to UI Automation.
- Parity update (2026-12-12, see `build/parity/windows-phases2-7.md`): Windows Phase 1–6 parity changes (`Shell/PlayerBar.cs`, `Shell/AyahLens.cs`, `Shell/QueuePane.cs`, `Pages/LibraryPages.cs`, `MainWindow.xaml.cs`, plus `Tilawa/windowsTests/` with 30 assertions and shared `QuranRepositoryImpl` variant preservation) build cleanly (`0` warnings/errors) and pass `dev-win.ps1 -Smoke` and live UIA sweeps (`unnamed=0` across Home, Reciters, ReciterProfile, Reciter+Timed+Queue, Favorites, History, Settings; `AyahLens` step/collapse and multi-reciter switching verified after fixing shared `_error` parent detachment in `PlayerBar.cs`). Remote DWM desktop captures on `hashem-windows` returned black swapchain frames even on `refs/checkpoints/parity-1`, while in-process `RenderTargetBitmap` returned non-empty frames; live Narrator speech, physical S0ix suspend/wake and real network loss remain unverified.
- Screen capture of WinUI 3 content was black on the verification host (a blank WinUI template app was too), so screens were checked with a temporary `RenderTargetBitmap` hook, since removed, against headless-Chrome renders of the boards, with `winapp ui` driving the app and a `GlobalSystemMediaTransportControlsSessionManager` query checking SMTC. From the signed-in console session, GDI capture shows WinUI content normally, and `setup/screenshots.sh` uses it (2026-12-09).
- Checked in the built app on 2026-12-05: Home, Reciters with filters, count and Arabic search, Reciter detail, the edition with surah lengths, playback with seek markers, the āyah position and continuation to the next surah, the queue, History with the continue card, resume at the stored position, Pause and the empty state, Favorites with reciters and the Added column, collections (create, add from the row submenu, rename, delete with Cancel as default), drag reordering of the queue and a collection, the hover heart on reciter cards, Space on a focused row, Settings with live theme and accent, SMTC metadata and remote pause. A UI Automation sweep of Reciters, Reciter detail, the edition, History, Favorites and Settings found no unnamed interactive control.
- Rows are their own list containers (`RowItem`). A drag reorder re-prepares the moved row as if it held data, which empties it and drops its accessibility peer, so the row restores its content and the list rebinds after the drop. `DragItemsCompleted` reports the row's content, not the row, so the collection page finds the move by comparing orders. A focused row plays and pauses on Space, which the list would otherwise swallow.
- Packaging: Debug stays unpackaged, since CI builds it, and Release is the MSIX. `winapp package windowsApp/TilawaWindows.csproj --arch x64 --cert <pfx>` builds a trimmed package that carries .NET and depends on the Windows App Runtime 1.8 framework package. To sideload it, trust the certificate, then run `Add-AppxPackage <msix> -DependencyPath Microsoft.WindowsAppRuntime.1.8.msix`; the runtime package ships in the `Microsoft.WindowsAppSDK.Runtime` NuGet under `tools/MSIX/win10-x64`. The publisher `CN=Tilawa Dev` is a development identity, and the PFX stays out of the repository. Trimming disables reflection JSON, so `Preferences` uses a generated `JsonSerializerContext`; without it, settings silently stopped saving.
- The trimmed Release build, run unpackaged on 2026-12-05, loaded the catalog, played a timed surah with its āyah position, paused, reported to SMTC and saved settings.
- The catalog failure state was checked on 2026-12-05 by failing the first load with a temporary Debug switch, since removed: Home and Reciters showed "Couldn't reach the catalogue" with Try Again, History and Favorites stayed readable, and Try Again loaded the catalog on both pages without a restart. A real network outage is not yet exercised.
- The signed MSIX installs and runs on the development machine (2026-12-05). Not yet exercised: the clean MSIX install (Windows Sandbox fails to initialize on the verification host, 0x80070780), a real network outage and a live Narrator pass.
- Closing the window hides it (`AppWindow.Hide`), and `Shell/TrayIcon` keeps a notification-area icon through `Shell_NotifyIcon`, receiving its messages by subclassing the main window. `Program.Main` makes Tilawa one instance with `AppInstance.FindOrRegisterForKey`, so a second launch shows the hidden window. Every restart ends the process without the normal quit path, so `Services.SaveBeforeExit` removes the icon first and a failed restart restores it (2026-12-09).
- Contrast: accent text uses the system accent ramp, so a dark system accent in the Dark theme falls to about 2.2:1 (measured with a dark red accent). P10's contrast check must cover it.

### T7 — Implement Linux v1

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
- [x] Produce and clean-install an x64 Flatpak.

Closing the window while audio plays hides it (`close-request`), and GApplication's single instance and MPRIS Raise present it again (2026-12-09).

The installed x64 Flatpak passed the v1 journey in emulated GNOME Wayland and X11 sessions. Verification covered catalog search and combined filters, edition selection, timed and untimed playback, navigation during playback, queue and library actions, native GNOME media controls, and resume at the saved position after restart. Single-click selection and double-click or Enter playback worked. Empty and unavailable library states were exercised with saved-data fixtures. A successful empty catalog was verified with a catalog fixture.

Parity update (2026-12-12, see `build/parity/linux-phases2-7.md`): Linux Phase 1–6 parity changes (`PlayerViews.cs`, `AyahLens.cs`, `SurahArtwork.cs`, `layout.css`, `SavedPages.cs`, `ReciterProfile.cs`, `MainWindow.cs`, `Playback.cs`, plus `Tilawa/linuxTests/` with 19 assertions and shared `QuranRepositoryImpl` variant preservation) build with `0` warnings/errors, pass `:shared:linuxX64Test` (`55/55`), `dev-linux.sh --smoke`, `dev-linux.sh --flatpak-smoke`, live AT-SPI sweeps (`unnamed=0` across all primary views, including `ReciterProfile` after switching hero buttons to `Gtk.Button.New()`), and visual screenshot verification in Dark+Green, Light+Gold and Arabic RTL (`linux-p2-*.png`). Physical hardware sleep/wake and live Orca speech remain unverified.

Orca spoke catalog completion, elapsed and total seek times, menu actions, interruption, end of playback, and failures. Keyboard Retry restored playback after network failure. Stopping and restarting the test desktop audio service recovered the same recording through Retry. GStreamer event tests verified that buffering and interruption freeze the clock, clock loss preserves the selected recording, and playback can restart after end of stream. Rapid selection kept the latest surah playing. F6 and Shift+F6 moved focus between areas in LTR and RTL. The compact edition and retry screens remained operable with high contrast and a larger GTK font.

Acceptance: the full v1 journey passes from the Flatpak on a clean supported GNOME environment, including MPRIS and a resumed session after restart.

### T8 — Cross-platform parity and release validation

Goal: prove that five separately native applications ship one product.

Tasks:

- [ ] Run the `PRODUCT.md` acceptance journey on all five installed applications.
- [ ] Verify available and unavailable surahs, seeking, retry, cancellation and stale-selection behavior.
- [ ] Verify that history and collections survive restart on every platform.
- [ ] Verify that reported storage usage matches the bytes on disk after reconciliation.
- [ ] Verify native media controls, interruption behavior and background rules on every platform.
- [ ] Verify keyboard/pointer/touch behavior and the platform screen reader.
- [ ] Verify recording identity, bundled-content integrity, licenses and notices in release artifacts.
- [ ] Verify that no secret or unsupported architecture is packaged.
- [ ] Record explicit parity gaps; block v1 release on any gap in the v1 feature list.
- [ ] Tag the pinned Kotlin/SKIE/NuGet/Gir.Core compatibility set used by the release.

Acceptance: all five release packages pass the same product journey on clean target environments.

## Definition of done for a feature

A feature is complete only when:

- Its product behavior is defined in `PRODUCT.md`.
- Shared logic is implemented once when the behavior is genuinely shared.
- Every supported application has the equivalent behavior or an explicitly tracked parity gap.
- Each application uses native UI and platform integration rather than imitating macOS controls.
- Cancellation, failures, offline behavior and accessibility are handled.
- The relevant native build and smallest meaningful test pass on the target OS.
