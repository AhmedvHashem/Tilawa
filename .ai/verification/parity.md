# Platform parity and verification evidence

## Platform matrix

Matrix updated 2026-12-16. Each row summarizes earlier evidence. New requirements remain open until exercised on the target. Record the date, build, OS, package, language, input or assistive technology, scenario, result and remaining gaps for each new run.

| Target | Evidence | Next proof |
|---|---|---|
| [macOS](#t3) | Signed local release, playback restart, Arabic captures and offline History, spoken VoiceOver passed | Same-process recovery, live contrast and scaling |
| [Android](#t4) | Debug APK (`Pixel_10` Android 17), emulator journey (EN/AR RTL, compact & landscape), 41 JVM + 9 emulator tests (isolated `tilawa.state.dir`), spoken TalkBack passed | App diagnostics payload verification, live audio-focus/interruption pass, physical tablet, release signing |
| [iOS](#t5) | Debug simulator build (`iPhone 18 Pro` & `iPad Pro 13-inch (M5)`, iOS 27.0), simulator journey (EN/AR RTL, compact & regular `NavigationSplitView`), 39 unit + 1 isolated local-fixture UI test (`TILAWA_STATE_DIR`), spoken VoiceOver passed | App diagnostics payload verification, physical iPad, physical Lock Screen widget, live interruption & background auto-advance on device, release signing |
| [Windows](#t6) | Clean MSIX, bilingual History and offline recovery, spoken Narrator passed | Full installed journey and contrast checks |
| [Linux](#t7) | GNOME 51 Flatpak, isolated Wayland and X11, simulated sleep, spoken Orca passed | Physical sleep/wake and immediate network recovery |

**Manual screen-reader verification, 2026-12-16.** The user confirmed spoken feedback worked on all five platforms using TalkBack on Android, VoiceOver on iOS and macOS, Narrator on Windows and Orca on Linux. This result supersedes the pending speech checks in earlier test notes. Specific builds, languages and individual flows were not recorded.

All targets still need [release validation](release-checklist.md). Desktop feature parity describes the established preview experience. Older passes do not cover the changes below.

**Tablet layouts on iPad and Android, 2027-01-02.** Debug builds of `feat/tablet-layout` on the `iPad Pro 11-inch (M5)` simulator (iOS 27.0) and the `Pixel_Tablet` emulator (Android 17). The physical iPad was unavailable and no Android tablet was attached.

- **Player:** reader open, queue open and both closed, each in portrait and landscape. Turning the tablet, closing by button, drag and (Android) Back, the failure banner, and the choice kept after a relaunch.
- **Window sizes:** an iPad window resized to a wide, a medium and a narrow one, where the close button stays clear of the window's own buttons. On Android, a window that grows from phone to tablet size keeps the open queue, and one Back then closes the player.
- **Mini player:** dragging sideways on the seek bar seeks, dragging up from it opens the player, and a drag that turns does only the first. Checked on Android at 720, 800, 850 and 960 dp.
- **Android navigation:** all seven rail pages, Back from a reciter and a collection, a reciter opened from the collection that shows without being chosen, and Back leaving the app from a rail page. A 600 × 960 dp screen was checked with a density override, and large text on the tablet.
- **Arabic** mirrors both players. Light mode was checked on both.
- **Phones** are unchanged on `iPhone 18 Pro` and `Pixel_Phone`.
- **Tests:** `iosAppTests`, 48 Android unit tests and 9 device tests on the tablet passed, and Android lint is clean.
- **Open:** a physical iPad and Android tablet, VoiceOver and TalkBack on the new controls, and two iPad apps side by side.

**Android playback regression checks, 2026-12-16.** On [2681bdc](https://github.com/AhmedvHashem/Tilawa/commit/2681bdc77ffb3f7d2ebab549f939f36dd680b3da), 41 JVM tests and 9 instrumented tests on the tablet emulator passed. New cases cover Play and Pause while the next stream loads and Retry after restarting a paused surah. Physical headset testing remains open.

### Read-along reader (2026-12-25)

Working tree on `feat/quran-reader`, based on `adb0246`, Debug builds. The shared guard test passes, and the interop smoke suites round-trip 286 ayat of Al-Baqarah on macOS, Windows and Ubuntu. Native suites passed on macOS (14 Swift tests), iOS (39 unit and 3 UI tests), Android (43 JVM and 9 emulator tests, lint with no errors), Windows (140 assertions) and Ubuntu (104 assertions).

Each live check used recording 123 (Alafasy, Hafs, timed), recording 74 (Hafs, no timing) and recording 14 (Warsh), muted, and reached its states through a temporary hook that was removed afterwards. Every platform showed: following with the other ayat faded, the fading switch off with the dot, browsing with Return to Recitation and the return, 2:282 at the largest size starting at its first line, At-Tawbah without a basmalah row, the credits line, a recording without timing with no highlight, the Warsh recording with the reader button disabled, and the Arabic interface. A second run on every platform crossed the silence between ayat 157 and 158 of Al-Baqarah (recording 123, 3601.3 s to 3602.0 s): the last ayah stays in focus, the next surah opens at its top with nothing in focus, and a recording without timing shows no highlight.

| Target | Live check |
|---|---|
| macOS | Isolated profile, light, dark and Arabic. Browsing by a mouse-wheel event, the return by a click. A gap between two ayat keeps the last one in focus, and a seek back into the intro clears it. Captures came from the window server's image of the app's own window, because `cacheDisplay` leaves the glass side panels blank. |
| iOS | `iPhone 18 Pro` and `iPad Pro 11-inch (M5)` simulators; both physical devices were unavailable. Browsing by XCUITest touches. Increased contrast drops the blur. The font notice shows under Acknowledgements. |
| Android | `Pixel_Phone` emulator, API 37; no physical device attached. Browsing by `adb shell input swipe`. Increased contrast drops the blur. Landscape works. |
| Windows | 1280×800 window on the VM. Browsing by a real mouse wheel, the return by UIA Invoke. Fades without blur. Light and dark. The published output holds the font with the pinned hash. |
| Linux | Isolated profile on the signed-in Wayland desktop. Browsing by a real pointer wheel through Mutter RemoteDesktop. Light and dark. The installed Flatpak draws the reader and holds the font with the pinned hash. |

Remaining: a fluent reader's comparison with a printed Madinah Mushaf, spoken screen-reader checks (labels were read from each accessibility tree, not heard), physical phones, Reduce Motion and Reduce Transparency at runtime, DEB, RPM and MSIX packages, and touch or keyboard scrolling on the desktops.

**Follow-up, 2026-12-26.** Before the first ayah of a timed recording the basmalah is now in focus and every ayah is faded, which replaces "nothing in focus" above. Seen paused at 0:00 of Al-Baqarah on macOS, Windows, Ubuntu and the iPhone 18 Pro simulator, and of Ali 'Imran on the Android emulator. A connected iPhone 13 Pro Max took the build but does not trust the developer certificate, so nothing was launched there. On Ubuntu, opening another reciter's page with a real click scrolled the reader to ayah 286 and showed Return to Recitation; with the fix the reader keeps following. On Windows the queue, reader and text size buttons are round and a divider separates them from the caption buttons.

**Review follow-up, 2026-12-27.** Working tree on `bbe5f23`, Debug builds, paused and muted in isolated profiles. The reader now takes the ayah whose recitation started last from the shared core (`recitedAyahAt`), so it holds its focus when opened inside a silence. Suites passed: shared (219 tests), macOS (14 Swift tests), iOS (39 unit and 3 UI tests), Android (43 JVM and 9 emulator tests, lint with no errors), Windows (140 assertions), Ubuntu (104 assertions) and the interop smoke runs on the three desktops.

| Check | macOS | iOS | Android | Windows | Linux |
|---|---|---|---|---|---|
| Opened paused at 3601.5 s of Al-Baqarah (recording 123), between ayat 157 and 158: 157 is centred and in focus | Seen | Seen | Paused inside ayah 158 instead; a silence under a second cannot be reached by hand | Seen | Seen |
| Before ayah 1 of Al-Baqarah: the basmalah is centred and in focus | Seen | Seen | Seen | Seen | Seen |
| Before ayah 1 of At-Tawbah (recording 5), which has no basmalah row: nothing is faded | Seen | Seen | Seen | Seen | Seen |
| Scrolling by hand shows every row in full ink; Return to Recitation in the intro goes back to the top | Seen | Not pressed | Seen | Seen | Seen |

iOS ran on the `iPhone 18 Pro` simulator, because the connected iPhone 13 Pro Max still does not trust the developer profile, and Android on the `Pixel_Phone` emulator with no phone attached. Linux ran the native build in a private Xvfb display with XTest input, not under Wayland, because the installed Flatpak was running on the desktop. Verse lines stop at 600 points on the `iPad Pro 11-inch (M5)` simulator and on the Android emulator resized to 800 by 1280 dp. On macOS the Return to Recitation label is dark on the gold accent in dark mode.

Keyboard and pointer results on the desktops, with real input. On Windows a press 4 px above or below each round title-bar button acts as a press on it, in English and Arabic; Tab reaches the text, which is named by its surah; Escape closes the reader and focuses its button; Return to Recitation leaves focus on the text. On Linux Space with focus on Report a Mistake plays and pauses instead of opening a browser, Tab brings that link into view, Escape closes the reader, and the text menu sits in the pane's own header, where a narrow window no longer covers it. Not checked: scales other than 100% on Windows, the Windows text-scale setting, the Arabic layout of the moved Linux menu, and following during real playback.

Two things found on the way are not the reader's: `Tilawa/linuxApp/flatpak/smoke.sh` fails when the Flatpak profile holds a saved session, because it requires `Stopped` on the first MPRIS answer and a restored session reports `Paused`; and on Android the mini-player header disappears when the activity is recreated while Now Playing is open.

**Text panel, 2026-12-27.** The text button now opens a panel with a five-stop slider between a small and a large letter button, above the fading switch. Checked on Debug builds: macOS (driven in-process on an isolated profile while the screen was locked), the iPhone 18 Pro simulator (a temporary UI test, removed afterwards) and the Android emulator. On each, either letter moves one stop and is disabled at its end, the slider saves the stop it lands on, the switch saves both ways and the text resizes behind the open panel. macOS built with its 14 Swift tests passing and Android compiled without warnings. Windows and Linux are written but not built or run, because both hosts were offline. Not checked: dragging the slider with a real pointer or finger, a screen reader, Arabic layout and light appearance.

**Text button, 2026-12-27.** On macOS the text button sits at the panel's outer edge of the toolbar, and on Android it shows a small and a large letter; both seen on Debug builds, on an isolated profile and on the emulator. On Windows the button moved from the title bar into the pane's own header, at its leading end as on Linux, and the title bar's menu and Back buttons became round. The Windows changes are written but not built or run, because the hosts were still offline.

**Reader icon, 2026-12-27.** The reader's button and its empty states show one line in focus between two faded ones in place of a book, since the panel follows the recitation and is not a mushaf. Seen on Debug builds: the toolbar button and "Nothing Is Playing" on macOS, drawn as a template image so the toolbar groups it with the queue's as it did the symbol; the Now Playing button on the Android emulator and the iOS simulator, each opening the reader. The Windows and Linux icons are written but not run, and the Android and iOS empty states were not pictured.

### Repeat Surah (2026-12-19)

Working tree based on `4864692`, Debug builds. Native suites passed on macOS (14 Swift tests), Android (16 `NowPlayingTest` JVM tests), Windows (135 assertions) and Ubuntu (98 assertions). Each covers a finish with Repeat on replaying the same surah, Next still advancing, and a finish with Repeat off advancing.

| Target | Live check |
|---|---|
| macOS | Isolated profile with a temporary in-process hook. Ar-Ra'd (surah 13) reached its end with Repeat on and restarted at 0:00 still playing. With Repeat off it moved on to Ibrahim (14). English and Arabic captures. |
| Android | `Pixel_Phone` emulator (no physical device connected). `IconToggleButton` reported checkable and checked. Al-Fatihah looped three times, then advanced to Al-Baqarah with Repeat off. |
| iOS | Physical iPhone 13 Pro Max, real profile. A temporary hook opened Now Playing and captured Repeat off and on. No playback was started, so the loop was not exercised on the device. |
| Windows | Empty profile, removed afterwards. A UIA Toggle, as Narrator sends it, turned Repeat on. Al-Fatihah restarted at the end and then advanced to Al-Baqarah with Repeat off. |
| Linux | Real profile backed up and restored. The AT-SPI toggle reported pressed. An-Nisa looped through GStreamer end-of-stream and then advanced to Al-Ma'idah with Repeat off. |

### Build tool and Sentry verification (2026-12-16)

Gradle 9.6.0 and AGP 9.5.3 passed the shared macOS suite (71 tests) and the Windows and Ubuntu core runners (132 Windows and 95 Linux assertions). Both Apple apps resolved the same Sentry 9.35.0 revision and compiled `SentrySPM` from source. The normal macOS runner passed 11 tests and Xcode passed 39 unit tests and one UI journey. The macOS release package and development-signed iOS archive each contained the intended DSN and neither embedded `Sentry.framework`.

## Recording selection pilot

2026-12-14 · Local development builds from the working tree based on `580161c`. The three interop smoke runs loaded 246 reciters each and verified Abdul Basit (reciter 51) through the generated bindings. Unfiltered selected edition 53 and Mujawwad selected 51. Cross-process replay, revision, collection and stream/timing checks passed.

| Host | Automated evidence |
|---|---|
| macOS ARM64, 27.2.1 | 65 shared tests including five ordering and four selection integration tests, six Swift tests, debug app build and Swift Export smoke passed. The card test uses the real router and a playback callback. |
| Windows x64 | MinGW shared tests, NuGet generation, WinUI build, 125 native assertions and interop smoke passed. A running debug instance locked the original DLL. After flushing Mutagen the same `dev-win.ps1 -BuildOnly` runner used `OutputPath=bin\AlignmentCheck` for the application and tests. |
| Ubuntu x64 | Linux shared tests, NuGet generation, GTK build, 81 native assertions and interop smoke passed. |

Both C# suites exercise English and Arabic search, provider collisions, chip changes and reuse of the selection when only the search changes. Dependency, resource string and Quran integrity checks passed. These runs did not exercise installed UI navigation, audible playback or performance. Verify the [reference journey](../PORT_ALIGNMENT_PLAN.md#reference-journey) on all three desktops. The follow-up below supersedes the previous Linux-only handling of zero-surah recordings.

### Desktop recording journey

2026-12-14 · Working tree based on `580161c`. Kotlin now promotes a playable default and leaves an all-empty group without one. Filters keep an exact empty match. Shared tests cover ties, missing saved editions and unavailable chapters. The Swift and .NET bridges verified empty selections. All three smoke runs loaded 246 reciters and picked 53 by default and 51 under Mujawwad. The three desktop builds and shared test runs passed.

- **macOS** — 65 Kotlin tests and nine Swift tests passed, including missing identity and provider mismatch. An isolated temporary XCTest exercised the live catalog, search, router, detail selection, queue and muted AVPlayer. English and Arabic queries selected 53 and 51, the clock advanced on each, and Back retained the filter. The test exposed a difference between عبدالباسط and عبد الباسط, now covered by shared normalization tests. The desktop was locked, so this did not check the rendered SwiftUI interface.
- **Ubuntu** — 81 native assertions passed after separating the GTK pages and three library roles. In isolated Xvfb sessions, AT-SPI opened Abdul Basit from Reciters, started Al-Fatihah, paused, went Back, applied Mujawwad and repeated in English and Arabic. MPRIS reported Playing, each private history recorded 53 then 51 with a positive position, and Back retained 8 of 246 matches. English and Arabic captures showed the selected style. At 1150 and 735 pixels wide, scrolling to a card, opening its page and pressing Alt+Left restored the same grid position. No hardware audio assessment.
- **Windows** — 125 native assertions passed. A running app held the Debug DLL, so the setup runner used `OutputPath=bin\JourneyCheck` after a Mutagen flush. In isolated English and Arabic profiles, UI Automation opened the default and Mujawwad detail pages, started and paused Al-Fatihah and returned with Back. Windows media controls reported the matching style and the app’s position slider advanced. The private histories recorded 53 then 51 and the filter remained selected. The earlier pilot captures showed the Default label only for 53. Playback was muted.

Remaining checks include the pre-migration performance comparison and visual confirmation of the empty recording state. Do not infer release readiness from these developer builds.

## Relaunch queue and calligraphy

2026-12-15. A relaunch now restores the surah Continue Listening offers, in the queue it was played from. The core saves the queue in `queue.json`. Each live run used an isolated profile with a three-surah queue across two editions and a newer, finished session outside the queue.

- **Shared and interop** — 71 Kotlin tests passed, including the restored-queue test. The C# smoke on Windows and Linux checked that a saved queue survives a process restart.
- **macOS** — Both launches restored Ya-Sin (edition 123), with Al-Fatihah (30) before it and Al-Ikhlas (30) after it, paused at 1:30. They skipped the newer, finished Al-Baqarah. In a right-to-left layout `SurahGlyph` had mirrored every surah name, because SwiftUI mirrors shapes by default. A render of the shape and of `SurahTile` confirmed the fix. The screen was locked, so the capture was in-process.
- **Windows** — 132 native assertions passed, including an outline for every surah. In English and Arabic, Al-Fatihah was restored paused at 0:20 between Ya-Sin and Al-Ikhlas, and its calligraphy shows above the title. The path had used XAML's default even-odd fill, which erased Al-Fatihah's overlapping contours, and now fills by winding like GDI+. In Arabic, the Continue tile and player calligraphy are no longer mirrored.
- **Ubuntu** — 95 native assertions passed. In isolated Xvfb, AT-SPI and MPRIS showed the same restored queue, and Al-Fatihah was paused at 20,000 ms.

## Desktop architecture alignment

2026-12-15. All three desktops moved Home, History, Collections including Favorites, the player, the queue and Settings into the [common layout](../PORT_ALIGNMENT_PLAN.md#desktop-layout-after-migration). They now take the Previous-surah window, session saving and āyah navigation from shared Kotlin. Each live run used an isolated profile and muted or very low volume, in English and Arabic.

- **Shared and interop** — 70 Kotlin tests passed, including `PlaybackPolicyTest`. The Swift and C# smoke runs on macOS, Windows and Linux checked the bridged rules and cached āyah navigation against edition 123's seven timing segments.
- **macOS** — 11 Swift tests passed, including `NowPlayingTests`. With a copied library the app stepped through āyāt in Al-Baqarah and Al-Qamar. Previous within 3 s went back a surah and later restarted it, and both the periodic and pause saves were recorded. History resume and removal, collection Play All and Clear Upcoming worked. The screen was locked, so captures were in-process renders with flat glass, and actions inside row menus were not exercised.
- **Windows** — 131 native assertions passed. UI Automation covered Home, History removal and resume, cancelling Clear History, reordering Favorites and a collection, the āyah and surah buttons on edition 53, every queue action, the Settings appearance and language options, the tray and a clean quit that saved the session. An overlapping capture launched the real-profile build mid-run, and one real History entry was removed and then restored from a shadow copy. The harness now acts only on its own process.
- **Ubuntu** — 96 native assertions passed, and the Flatpak smoke passed. In an isolated Xvfb session, AT-SPI and MPRIS covered the same journeys plus MPRIS metadata and controls, scroll restoration and relaunch at the saved position (82,828 ms). This run found and fixed History keeping a removed row on screen until navigation. Drag-and-drop reordering, keyboard shortcuts and accent colour were not exercised.

Known differences to settle in product terms. Play Next can queue a second copy of a surah already in Up Next. Windows profile isolation moves the core's documents but not preferences, the log or artwork. The restored queue, the Al-Fatihah calligraphy and the right-to-left calligraphy were fixed afterwards; see [Relaunch queue and calligraphy](#relaunch-queue-and-calligraphy).

## Desktop rows and riwayat

2026-12-14, working tree based on `114506e`. Reviewed English dark-mode captures of the native development builds on macOS, Windows and Ubuntu. Ahmad Deban’s page showed accent number tiles on each desktop and all 13 riwayat wrapped on Windows and Linux. A temporary in-memory Windows queue showed aligned Listening Now and Up Next columns beside the reciter page. An empty Linux collection showed the icon, title and instructions. The three Home captures showed favorite stars. The temporary navigation and queue setup was removed.

The three interop smoke runs passed with 246 reciters. Windows passed 116 app assertions and Linux passed 75. Live timed playback, keyboard navigation, Arabic layout and assistive technology were not exercised in this pass.

2026-12-14, follow-up on the same branch. Temporary in-memory changes exercised the English desktop views without writing to the library. The Windows vertical offset stayed at 190 when switching riwayah on Ahmad Deban’s page and at 1550 through a Favorites reorder and removal. The Linux Favorites offset stayed at 3239 through reversal and restoration of the track order. Captures on all three desktops showed the sound indicator in the current row’s number tile with simulated playback state. After removing the temporary test setup, all three apps built. Windows passed 121 assertions including five new list update checks, and Linux passed 75. These checks did not exercise pointer dragging or live playback.

2026-12-14, desktop controls. Windows Debug captures after the RTL correction showed Queue at the left edge in Arabic and beside Minimize in English. The inactive Back arrow was dim and unframed on Home. The narrower Favorites view kept both names visible with metadata below. Enlarged crops showed the full inset outline around both the number and the three bars. Linux Favorites showed the matching queue icon and neutral reciter and recording labels. The current-row previews used temporary state, with no live playback or pointer interaction.

2026-12-14, Windows Debug in English. A temporary in-memory queue with a forced scroll offset showed the top row fading below the toolbar and the Queue button matching Back’s 40 × 44 DIP footprint. The test used no live playback.

## Kotlin 2.5.0 and Swift Export

2026-12-13, worktree based on `55364e2`, Gradle 9.4.1 and JDK 26. The macOS arm64, Windows x64 and Linux x64 shared test suites each passed 59 tests. The three interop smoke runs loaded 246 reciters and passed the cross-process library checks. Windows passed 77 app assertions and Linux passed 45. The first Windows run encountered an incompatible cached `Tilawa.Core` 0.2.0 from another checkout. After setting a checkout-local NuGet cache, the base and migration builds ran concurrently on both Windows and Linux without cache overrides. Both checkouts passed their app tests and interop smoke checks on both hosts.

With a fresh Gradle user home containing only the Gradle 9.4.1 wrapper distribution, the Java 21.0.10 launcher downloaded Temurin 26.0.2.1 and started the build daemon on that JDK. The project configured successfully with `./gradlew help --no-configuration-cache`. The English and Arabic download pages both specify macOS 15.

On macOS 27.2.1 with Xcode 27.2, the debug app built and the local release bundle reported macOS 15.0 in both the executable and Info.plist. The iOS 27 iPhone 18 Pro simulator displayed Arabic and English reciter names after a clean debug build. Android assembled the debug APK. The Android unit-test task had no sources. The CI toolchain (Xcode 26.3), physical devices, release signing and installation on the minimum Apple OS versions remain unverified.

## Kotlin Toolchain migration

2026-12-19, branch `t3/migrate-kotlin-toolchain` after `53dab0d` with the review fixes. Kotlin Toolchain 0.15.0 on Java 25 replaced Gradle for every target. Android uses the toolchain's bundled AGP. The macOS arm64, Windows x64 and Linux x64 shared suites each passed 71 Kotlin tests. macOS passed 11 Swift tests, Windows 132 app assertions and Linux 95. Development links now carry debug information, and the iOS simulator `libShared.a` contained Kotlin DWARF.

- **Release cores:** With `TILAWA_RELEASE=true`, the macOS runner rebuilt a development core with `-opt`, and `package-mac.sh` produced `Tilawa.app`. Against a development core it refused. `workspace.py build linux --deb` rebuilt an optimized core and produced the `.deb`. `workspace.py build windows --release-core --smoke` loaded 246 reciters through the generated bindings and passed the interop checks, restoring the `Xxfast.Kotlin.Native.Interop` version pinned to the 0.10.0 processor.
- **iOS:** On macOS 27.2.1 with Xcode 27.2, a Debug build for the iPhone 18 Pro simulator succeeded. The Swift wrappers took iOS 18.0 from Xcode's deployment target. A generic simulator destination also builds x86_64 and fails, because the bridge is arm64 only.
- **Android:** `python3 setup/dev-android.py debug test lint instrumentation release` passed 41 unit tests, reported 0 lint errors and produced an unsigned APK and AAB with separate R8 mappings. Lint now loads the checks inside 21 AndroidX and Compose AARs. A temporary composable that created state without `remember` failed with `UnrememberedMutableState`. No phone was connected. On an API 37 emulator, the instrumentation APK showed as Tilawa Tests with no launcher entry and passed 9 tests.

Release signing, physical devices, Xcode Release and archive builds, and the Flatpak and RPM packages were not exercised in this pass.

2026-12-25, branch `t3/toolchain-cleanup`. `shared` and `androidApp` became standard toolchain modules, replacing the staged Android project and its manual signing.

- **Android:** `./kotlin test -m androidApp` passed 42 unit tests. Lint matched the previous setup at 0 errors, 36 warnings and 3 hints. `build -v release` and `package` produced an APK and AAB signed with a temporary key, and unsigned ones without it. The release manifest matched the previous build. No phone was connected. On the Pixel_Phone emulator the instrumentation APK passed 9 tests and the debug app opened Home with its saved library.
- **Desktops:** `workspace.py build all --release-core --smoke` and the development builds passed on macOS, Windows and Linux. The Swift package sources were identical to the previous build.
- **iOS:** 39 unit tests and 3 UI tests passed on the iPhone 18 Pro simulator.

The Play upload key and physical devices were not exercised.

## Desktop listening checks

2026-12-14, Shuffle removed. The reciter page shows the favorite star, Start and a disabled Download, in that order. Collections show Play All and a disabled Download, and the reciter card menu ends with a disabled Download. macOS built, and an offscreen render of Abdul Basit's page and of Favorites showed that order. The render does not draw Liquid Glass, so the disabled state was not visible there. Windows built and passed 121 assertions. Its UI Automation tree listed Add to Favorites, Start, and Download with `IsEnabled` false on the reciter page, and Play All, then Download disabled, on Favorites. Ubuntu built and passed 77 assertions. Its window capture of the reciter page showed the star, Start and a dimmed Download. No control named Shuffle remains on any of the three. Download then became an icon-only button shaped like the favorite star on each platform. Windows lists it disabled with no text beside it. Ubuntu draws it as a 34 px circle, with the star now centered as a circle too. The macOS render shows the arrow beside the star. Both remote builds passed their tests again.

2026-12-14, Home as on the phones. macOS built. Offscreen renders of the window, in English and Arabic, showed Continue listening, Recently played with See All, Favorites with Surahs and Reciters, then Featured reciters, mirrored correctly in Arabic. The Mac was locked, so `screencapture` could not run. Windows built and passed 121 assertions. Its UI Automation tree showed the same sections, with Continue listening on the restored Al-Fatihah. That launch first crashed: the paused restore updated the player bar twice in one tick and reparented its error text. The fix removes the text from the panel the title holds. Ubuntu built and passed 77 assertions. Its window capture showed the four sections, scrolled to the end, with Yusuf restored paused at 0:34.

2026-12-27, offline downloads and YouTube imports on macOS only (P9, branch `feat/offline-downloads`). Checked in the debug app with an isolated profile and a temporary in-process hook, since removed. **Downloads.** Surahs of Abdul Basit's Murattal saved two at a time, each checked for size, SHA-256 and playable audio. Pause, resume and cancel worked from the Downloads page. Quitting mid-transfer kept both parts and `transfers.json`, and the relaunch continued them to ten saved surahs. A 1 kB storage limit stopped a transfer as “Not enough space”. The recording popover, the reciter card's sheet with its recording picker, the bulk-removal confirmation and Settings → Storage rendered with real counts and sizes. A fabricated earlier-revision record listed under “Earlier version”, played from its file and was replaced by Download New Version, which deleted the old file only after the new one was saved. A saved recording absent from the catalog listed under its own saved names. **Offline.** With networking denied (`sandbox-exec`), a queue of two saved and two unsaved surahs stopped at the first unsaved one with the band in the player bar and did not advance. Play Downloaded continued with the next saved surah from its file, and a new transfer failed after three retries as “Download failed · The connection was lost.” **Imports.** Through the sheet with real clicks: an invalid link and a playlist link were refused before anything was sent, the tools step installed yt-dlp 2026.12.12 and QuickJS-NG 0.19.0 (both SHA-256 verified) and a public 19-second video saved as a 309 kB M4A. It played and sought from its file, joined a mixed queue, Favorites, a collection and History, and a rename showed in the player at once. The same link again reported the duplicate. A deleted file showed “Unavailable · file missing” and Reimport restored it under the same entry. A job left by a quit showed as interrupted, a retry of a video that does not exist failed with a plain message, and Dismiss cleared it. Deleting the import while it played removed its file and its Favorites, History and queue entries and left the next surah loaded and paused. Cancel mid-import left no staging files, and removing the tools left recordings playable. **Appearance.** Downloads, Imports, the sheets, Settings → Storage and the offline band were captured in English and Arabic and in dark and light. Shared tests (76) and Swift tests (20) passed and `check_content.py` passed. Not checked: VoiceOver speech and pointer hover states (the hook can't drive them), a real Personal Hotspot or Low Data Mode network (the waiting state was driven by a test override, since removed), a disk that fills mid-transfer, a packaged signed build, and Windows, Linux, Android and iOS, which have no download or import controls yet and have not been rebuilt against the changed core.

2026-12-28, offline downloads on Windows, Linux, Android and iOS, and YouTube imports on Windows and Linux (branch `feat/offline-downloads`). Each desktop ran its debug build on an isolated profile, driven through UI Automation or AT-SPI by exact control name. Windows passed 193 assertions and Ubuntu 157, both including the shared import engine. iOS passed 43 unit and 3 UI tests. Android passed 46 unit tests, lint with no errors and 9 of 9 device tests on an emulator, since no Android phone was attached. **Downloads.** On all four, surahs saved from the reciter page with progress in the rows, listed in Library → Downloads with sizes and played from their files. Linux, Android and iOS were also relaunched and kept them. A queue that reached an unsaved surah offline stopped with the band, and Play Downloaded carried on with the saved ones. Removal asked first on Windows, Android and iOS. Settings showed storage and the limit, and the pages mirrored in Arabic. iOS also ran on an iPhone 13 Pro Max (rows, Downloads, playing a saved surah) and kept a transfer across backgrounding in the simulator. Android showed its transfer notification and “Waiting for Wi-Fi”. **Imports, Windows and Ubuntu.** A playlist link was refused in the dialog before anything was sent. The tools step stated the size (26 MB on Windows, 44 MB on Ubuntu) and free space, then installed yt-dlp 2026.12.12 and QuickJS-NG 0.19.0 with their SHA-256 checked. A public 19-second video saved as a 309 kB M4A with no re-mux, played and ran to its end, and listed with its length and size. Edit Details with an Arabic title and reciter updated the Imports row, the player bar, Favorites, History and Home at once. The same link again reported “Already in Imports” with Show Recording. A removed file showed “Unavailable · file missing” in Imports and Favorites, with the play actions disabled, and Reimport restored it under the same entry. Delete from Library named Favorites, History and the queue, then removed the file and those references. “Also add to” put a new import in Favorites. An unavailable video failed as “This video is unavailable. Try another link.” with Retry and Dismiss. Cancel during the tools install left nothing behind. Killing the app mid-import showed “Interrupted. Tilawa quit during this import; its details are kept.” on relaunch, and Retry completed it with staging cleared. Settings → Storage listed Imports and Import tools, and Remove deleted the tools while the recording stayed playable. Both mirrored in Arabic with the link field left to right. The pinned helper also ran with the same arguments inside the installed Flatpak's sandbox (GNOME 51 runtime) and saved the same M4A. Fixed while testing: an empty riwayah tag and stray dots on an import's History row, a “0 recordings” summary during the first import, and the Linux “Also add to” picker, which needed a double-click. **Not verified.** Search on the Linux Imports page, which the harness could not type into (it passed on Windows). A full import driven inside the Flatpak app, packaged Windows builds, Windows N, clean DEB and RPM installs, a long recording, disk full during an import, media keys and MPRIS with an import, and screen-reader announcements at stage changes. YouTube import is desktop only by the owner's decision, so Android and iOS have none.

2026-12-28, release installs of 0.3.2 from the same branch, each left running. macOS: optimized core, bundle signed ad hoc, strict signature check passed, opened on an existing library with its collections, sessions, imports and downloads unchanged. Windows: the Velopack installer on a VM and on a physical PC. Ubuntu: the Flatpak, installed for the user. Android: the shrunk release APK, signed with a debug key, on the `Pixel_Phone` emulator because no phone was attached. iOS: a Release build with development signing on an iPhone 13 Pro Max. These passes checked installation, launch and a responding window only. Distribution signing, DEB, RPM and MSIX were not exercised.

2026-12-28, review and performance pass on offline downloads and imports (branch `feat/offline-downloads`, commit `f32aec0`). **Tests.** Shared tests passed (80), macOS Swift (20), Windows (196 assertions), Ubuntu (160), Android unit (46), lint and 9 of 9 device tests on an emulator. iOS compiled for a device. Its unit and UI tests were left to CI because the phone was locked. **Real apps, on isolated profiles.** macOS and Android showed the length of a saved surah with no network, wrote its timing file and deleted it on removal. macOS dropped records whose files were gone at launch. Windows and Ubuntu downloaded with their progress bars aligned, and Windows kept playing a surah deleted during playback. **Launch, macOS release builds, 1,000 saved surahs.** With the files present the window opened in a median of 484 ms, against 461 ms with an empty library and 534 ms in 0.3.2 (three or four runs each). With every file missing it opened in 1.1 s and wrote 0.9 MB, against 21.9 s and 1,736 MB in 0.3.2 (one run each). **114-surah batch, measured on 0.3.2.** It made 114 audio requests with no size probes, fetched each byte once and wrote nothing to `downloads.json` between completions. First audio was no slower than streaming. On top of 1,000 saved surahs it rewrote 456 MB of `downloads.json`. Moving verse timing out of that file cuts one write from 3.77 MB to 0.92 MB. The batch was not run again on the new build. **Not measured.** Launch and batches on a phone, and scrolling with 114 rows.

2026-12-28, second code review and UI audit of offline downloads (branch `feat/offline-downloads`). The code review read Android, Linux and the shared desktop engine. The UI audit read macOS and the iOS source. Both stopped on a usage quota before the rest. The same issues were checked by hand on the other platforms. **Tests.** macOS (20), Windows (196 assertions), Ubuntu (160), Android unit tests, lint and 9 of 9 device tests on an emulator, iOS unit (44) and UI (3) on a simulator, because the phone was locked. **Real apps, on isolated profiles.** A download over the limit offers the Storage settings on every platform. On Android 114 stopped surahs restarted when the limit was raised, and a surah removed while it was playing downloaded again and was still there after a relaunch. On iOS a saved length came from the file, a record whose file was gone left at launch, and removal deleted the audio, timing and record. On macOS the saved list opened with no network and no cached catalog. Windows and Ubuntu buttons reported their surah and reciter to accessibility tools. **Not exercised.** Renaming an import that History already shows, a transfer that spans a catalog update, and corrupt bytes on Android.

2027-01-01, Windows window resizing, measured on the physical Windows PC (3840 × 2160, 175%) with isolated profiles. **Slow with the reader open.** Each step of a height change took 440 to 500 ms with Al-Baqarah in the reader and 30 ms with the queue, because the centring room was padding on the rows and laid out every āyah again. The room now sits on the border around them, and the reader takes 28 ms, in Debug and Release. The recited āyah stayed centred at three window sizes. **Content cut after pulling a maximized window down by its title bar.** The content kept its maximized width, 1,359 pixels past the window's edge. It is a Windows App SDK bug in windows whose `TitleBar` has an icon ([#10374](https://github.com/microsoft/microsoft-ui-xaml/issues/10374)), fixed in 1.8.5. Updating from 1.8.3 to 1.8.12 alone fixed it, and the user confirmed it on that PC. The Windows suite passed 197 assertions. A mouse drag on a window edge, right-to-left and the packaged installers were not checked.

2026-12-28, catalog hang on Windows and Linux, fixed in `bcbd7ba`. The provider's reciter list grew to 248 that afternoon and Ktor's `bodyAsText` then never returned on those two, because an Arabic letter fell across two network buffers. The 0.3.4 test installs kept one CPU core busy and never refreshed the catalog. The call came with this branch, so the public 0.3.0 does not have it, judged from the source and not from a run. A new shared test hung on Ubuntu without the fix and passes with it on Ubuntu, Windows and macOS. The live smoke test passed on both desktops. Release 0.3.5 replaced 0.3.4 on the Windows VM, the physical Windows PC and Ubuntu, and all three sat idle after loading. macOS, Android and iOS stay on 0.3.4, where this decoder is not used.

2026-12-28, third code review (17 findings) and full UI audit (33 findings) of offline downloads and imports, both by Astra, on all five platforms. Every finding was fixed. **Tests.** Shared, macOS (20), Windows (197 assertions), Ubuntu (161), Android unit (46), lint with no errors and 9 of 9 device tests on an emulator, iOS unit (45) and UI (3) on simulators. The live smoke test passed on Windows and Ubuntu. **Real apps, on isolated profiles.** The three desktops opened a library of 24 imports with two files missing and one import interrupted. Missing files were left out of the total, Show in Imports scrolled to a row far down the list, on Windows with a search still typed, a new import said it replaces the stopped one, and deleting a missing file said it frees no space. On Windows and Ubuntu, keyboard focus stayed in its row while transfers changed the list. That check found two faults that reading the code had not, one in each app's focus handling, and star buttons on Linux that all had the same name. Both dialogs mirrored in Arabic. On Android the notification counted 112 moving surahs beside one paused, and its Cancel left the paused one. At the largest text sizes the iPhone download sheets and Android's storage limit could be read to the end. The iPhone's recording picker was clipped there and now wraps. The iPad's selected sidebar count and the light empty state were readable. **Not exercised.** Live screen-reader speech, a real metered network, a disk that refuses a record, and any UI on the physical phones, which were locked.

2026-12-28, release installs of 0.3.6 from `e7232bd`, by the same routes. macOS, the Windows VM, the physical Windows PC, Ubuntu, the Android emulator and an iPhone simulator were opened and left running, and the macOS library files and preferences were unchanged. The iPhone 13 Pro Max and the Pixel 6 have the build installed but were locked, so it was not opened there.

2026-12-28, release installs of 0.3.4 from `c5c834b`, by the same routes. macOS, the Windows VM, the physical Windows PC, Ubuntu, the Android emulator and an iPhone simulator were opened and left running, and the macOS library files and preferences were unchanged. The iPhone 13 Pro Max has the build installed but was locked, so it was not opened there.

2026-12-28, release installs of 0.3.3 from `f32aec0`, by the same routes as 0.3.2. macOS, the Windows VM, the physical Windows PC, Ubuntu and the Android emulator were opened and left running, and the macOS library files were unchanged. The iPhone 13 Pro Max has the build installed but was locked, so it was not opened there.

2026-12-14, paused launch restore. In an isolated English macOS debug app, Accessibility reported Al-Fatihah at 0:17 with Play available across two samples six seconds apart. The first run showed a changed history timestamp and position after closing. Two repeats preserved the session file through quit. Swift interop smoke passed. Windows and Ubuntu debug builds passed 121 and 77 assertions respectively, including a Linux queue check for no playback request on restore. Native paused launch on those two hosts still needs an interactive check.

2026-12-13, working tree based on `ce17958`. The three native shared test runs each passed 59 tests. New cases cover a completed track replayed halfway across store instances, near-end offsets, changed revisions, Arabic and Latin matching, mixed digits, combined filters and repeatable queue permutations. All three interop smoke runs passed. Bundled content and localization checks passed.

| Target | Scope and result |
|---|---|
| macOS ARM64 | The English accessibility tree showed Mujawwad · 114 surahs after filtering and opening Abdul Basit. Back retained 8 of 245 results. Clear restored 245 and Murattal opened by default. History exposed elapsed time and duration. The local release bundle passed ad hoc signing and strict signature verification. Token checks cover secondary text against solid content, card and player backgrounds in both themes. The lowest ratio was 5.29 to 1. |
| Windows x64 | The native suite passed 46 assertions. UI Automation showed Mujawwad · 114 surahs and saved time pairs in History. No unnamed buttons, sliders, checkboxes or edits were found in the sampled English views. Desktop capture intermittently returned black frames. Reviewed a successful Home capture and a temporary in-app rendering of History. Removed the capture code and rebuilt. The development-signed Release MSIX (0.1.0.5) installed in a fresh Windows Sandbox with no prior Tilawa package and launched a window titled Tilawa. The UI Automation checks were on the unpackaged build. |
| Ubuntu x64 | The native suite passed 25 assertions. AT-SPI showed the matching Mujawwad recording and no unnamed controls among sampled buttons and sliders. After correcting the History row name, AT-SPI included both position and duration. Reviewed Home and History captures. The Flatpak built with GNOME SDK 51, installed with org.gnome.Platform/x86_64/51 and passed the headless MPRIS checks for playback status, volume, Raise and Quit. The GNOME 51 smoke run logged no libadwaita theme warnings after switching to one generated stylesheet. An isolated Adw.Application loaded the compiled resources and verified tile colors and sync tag borders in light and dark modes, each with high contrast on and off. |

Reviewed the restored History bars beneath the saved position and duration on macOS and Ubuntu, and in a Windows in-app capture. The Windows rebuild without capture code passed all 46 assertions, although desktop capture returned a black frame again.

2026-12-14, working tree based on `89ae8d8`, Debug builds. The queue panel kept Now Playing at the top, with Played above it, through:

- opening the panel and Next Surah
- real pointer clicks on the first and a later Up Next row
- playing a later and an earlier surah from the page
- Clear, and removing Up Next rows one at a time

Each platform was checked as follows:

- **macOS:** the Now Playing heading's window position was logged on every display refresh.
- **Ubuntu:** every frame the window drew was recorded through the Mutter screen cast.
- **Windows:** UI Automation polled the heading's position.

The Windows suite passed 116 assertions and the Ubuntu suite 75.

Later the same day the queue headings became **Listened**, **Listening Now** and **Up Next**, and the empty player **No surah selected**. Captures showed them on all three desktops and in Arabic on macOS (استمعت إليها · تستمع الآن · التالية · لم تُختر سورة). The same suites passed again.

These checks do not establish the full spoken VoiceOver, Narrator or Orca journeys, large text and increased contrast over live materials, physical sleep and resume, real outage recovery, or end-to-end replay after process restart on every desktop. Recheck Arabic layouts and the filtered context-menu playback actions on release candidates.

## Isolated desktop checks

2026-12-13, working tree based on `ce17958`. This pass supersedes earlier results for the scenarios below. Use temporary state directories and a disposable Windows Sandbox. Keep test volume changes inside Tilawa. No system sleep or live screen readers were used.

### Repeatable checks

The [Swift smoke runner](../../Tilawa/macosApp/Sources/InteropSmoke/Smoke.swift) and [.NET smoke runner](../../Tilawa/interopSmoke/Program.cs) now start writer and reader processes with a private library. The writer verifies a unique marker before writing. It completes a track, seeks near the end, returns halfway and saves a collection item. After restart the reader expects one session, a 30-second resume offset, a zero offset for a changed revision and the same collection item. The existing desktop CI jobs invoke these runners. All three passed locally on their native hosts. Hosted CI results are pending.

### Installed applications and native playback

| Target | Observations |
|---|---|
| macOS 27.2.1 ARM64 | Packaged 0.1.0, ad hoc signed and verified. AX actions in an isolated home resumed Al-Fatihah at 0:17. Pause saved 0:21. A fresh process showed ayah 3 of 7 with 0:30 left. Denying the app network access left the two saved sessions readable with Try Again. Reviewed Arabic Home, Reciters, recording, Favorites, History and queue layouts, including the full-width History row. |
| Windows x64, host build 26300.10251 | Native build passed 77 assertions. Clean development MSIX 0.1.0.5 in Windows Sandbox. Reviewed English and Arabic History with UI Automation and captures. A program-specific outbound block left two sessions readable but initially required returning Home for retry. Added a warning and Try Again to History and collection headers. After unblocking the installed app, Try Again in History restored the 0:17 Continue card and the earlier row without relaunching. In a second clean install, app volume was set to zero and playback advanced to 0:24. A seek to 0:08 followed by playback and pause saved 11,291 ms. After process termination and restart, History showed ayah 2 with 0:40 remaining. |
| Ubuntu 26.04.1 x64 | Native suite passed 35 assertions. AT-SPI and MPRIS in a private X11 session resumed at 0:17, paused and sought back to 0:08. After Quit and reopen, 0:43 remained. Synthetic logind PrepareForSleep signals paused playback, wake kept the same position and explicit Play advanced it. The installed GNOME 51 Flatpak passed MPRIS checks under Xvfb and headless GNOME Wayland. With networking disabled for the Flatpak, both saved sessions remained readable after Retry. In the native app, restoring access after an isolated hostname failure required a second Retry after 66 seconds. The 0:17 Continue card returned without relaunching. Immediate recovery is unproven. |

Arabic high contrast at 1.3× text scale on Linux exposed an unnamed play button. Recycled rows now refresh their accessible names when the surah changes even if the icon stays the same. AT-SPI found zero unnamed controls in the sampled History (28), Favorites (15) and Reciters (64) controls after the fix. Reviewed the three captures. Desktop resources agree on Verse Sync, Full Audio, History and Resume in Arabic.

### Remaining release checks

Complete the [installed-app checklist](release-checklist.md) on the release candidates. Recheck immediate Linux recovery and a network outage followed by successful Retry in the same macOS process. The samples above do not cover every screen, keyboard path, filtered context action, live material contrast combination, update or consent flow. Physical sleep and real media keys still need dedicated testing. See the [platform matrix](#platform-matrix) for the later manual screen-reader results.

## Desktop performance checks

2026-12-13, working tree based on `ce17958`, Debug builds on each native host. Accessibility drivers repeated Home, Reciters and History switches (40 idle and 30 playing cycles), opened Al-Husary and Al-Minshawi, scrolled 114 surahs, used Favorites, the queue and every Settings option. Times are medians. User data was backed up and restored on each machine.

| Target | Result |
|---|---|
| macOS 27.2 ARM64 | Switching to History fell from 1,178 ms to 141 ms, Reciters from 135 to 101 ms and Home from 147 to 78 ms. Destinations stay alive out of sight. They keep the appearance and accent they were last shown in and catch up when shown. Reviewed History and Reciters captures after switching to Light and Gold while they were hidden. Accent changes take 85 ms, previously 151 ms. Appearance takes 324 ms, previously 303 ms. One sample of opening Al-Husary took 223 ms, previously 194 ms. Without the kept destinations it took 170 ms, so the remaining push cost needs one navigation stack per destination. |
| Windows x64 | Switching took 23 to 35 ms with up to 262 ms on the slowest switch. Hidden page stacks keep their theme through theme and accent changes and catch up in 14 to 36 ms when next shown. Accent changes fell from 173 ms to about 80 ms and theme changes from about 100 ms to 45 ms. Reviewed Favorites and Home captures after a hidden change from Green to Gold. The native suite passed 77 assertions. |
| Ubuntu 26.04 x64 | Switching to Reciters took 10 ms. Opening Al-Husary took 180 ms after the 250 ms GTK adds to accessibility activation, and 127 ms by in-app frame timing. A reciter, Favorites or collection fills one screen of rows before layout and the rest once sized. Gir.Core 0.8.1 kept every old playbin through its floating reference and bus messages, with its HTTP session and buffers. After the fix, souphttpsrc threads stay at one during playback and none after Stop, previously six. Trimming malloc arenas after teardown keeps a session flat. Resident memory ended the suite at 618 MB, previously 833 MB, and repeated navigation levels off near 470 MB. No GTK criticals. The native suite passed 45 assertions. |

All three interop smoke runs passed. These are development-build timings through accessibility drivers. Recheck on release candidates.

## Mobile first journey

On both phones choose a reciter and recording, start a surah, navigate away, lock the device and pause and resume from system controls. Interrupt playback and check actual engine state on return. Stop midway, terminate and reopen the app, then resume the same recording from History. Exercise a second surah, rapid selection and a failed request followed by Retry. Complete the [full journey](../PRODUCT.md#version-1-acceptance-journey) on compact and expanded layouts.

## Regression scenarios

These are required outcomes. See [desktop listening checks](#desktop-listening-checks) and [isolated checks](#isolated-desktop-checks) for the tested subset.

| Scenario | Expected result |
|---|---|
| Finish, replay halfway, quit and reopen | Continue offers the replay position. One history row survives. |
| Seek near the end, then back to the middle | Show the last position and duration. Never infer listening coverage from seeking. |
| End the track or change the audio revision | No stale seek. Keep the history item accessible. |
| Filter Mujawwad and choose Abdul Basit | Open and Play use edition 51. Back restores filters. Unfiltered uses 53. A saved link targets its own edition. |
| Combine riwayah, style and Verse Sync | One edition must satisfy every filter. Partial editions offer available surahs only. |
| Load an advertised edition with invalid surah timing | Audio and plain timeline remain usable. No lens or false ayah position. |
| Open a reciter without curated metadata | Hide country and dates. Check Al-Husary and Al-Minshawi specifically. |
| Relaunch after listening | Home shows Continue listening, three recent sessions and Favorites above the featured reciters. Clearing History empties the first two. |

Before the 2026-12-13 fixes, source review found that [the store](../../Tilawa/shared/src/com/hashem/tilawa/data/LibraryStore.kt) keeps the furthest progress. Desktop Continue cards used a 98% threshold while [the shared seek rule](../../Tilawa/shared/src/com/hashem/tilawa/domain/model/LibraryModels.kt) checks the last two seconds and revision. The [macOS grid](../../Tilawa/macosApp/Sources/TilawaMac/Features/Reciters/ReciterGrid.swift) passed a reciter without the matching edition.

## Historical evidence

These records describe the tested builds, including earlier scope and superseded implementation choices. Follow the current [technical plan](../TECH_PLAN.md) for open work.

### T0

**Historical checkpoint (2026-09-22): T0 is complete. T2 has chosen and proved its store on a macOS host; only its Windows and Linux CI cross-process check is open, so the library increments may start. T1 is complete for the audio scope and reopened for the redesign's library scope. P0 is reopened for the redesign's interaction contract. T3 work may proceed. The exact audio/timing revision binding stays deferred and blocks only future timing and highlighting changes, not core playback.**

Status: complete. [Run 35030465383](https://github.com/AhmedvHashem/Tilawa/actions/runs/35030465383), for commit `93d901d`, passed Apple, Windows and Linux on 2026-09-15 (verified 2026-09-21). Windows now uses Ktor WinHTTP; both C# runtime smoke checks pass native loading, catalog access, cancellation, disposal and structured failures. Apple uses Xcode 26.3. Earlier failures are superseded by this run.

T0 acceptance evidence:

- [x] Green Apple CI with Xcode 26.3, framework generation, Swift smoke and iOS compile.
- [x] Green Windows x64 runtime smoke: native load, nonempty live catalog, cancellation and deterministic disposal.
- [x] Green Linux x64 runtime smoke with the same checks.
- [x] Reciter-call runtime evidence from Android and iOS: Pixel 10 emulator and iPhone 17 / iOS 26.2 both displayed “242 reciters available” on 2026-09-15. Android required the missing `INTERNET` permission to stop an OkHttp dispatcher crash.

Local runtime command: `cd Tilawa/macosApp && swift run InteropSmoke`. C# command on each target OS: `dotnet run --project interopSmoke/InteropSmoke.csproj -r win-x64` or `-r linux-x64` from `Tilawa`. Neither a skipped native test nor a cross-compiled executable closes these gates.

### T1

- [x] Resolve a verified downloaded path before catalog or timing network work.
- [x] Make persistent settings the production default; retain the in-memory store only for tests.
- [x] Add failed download state, enumerate persisted records without network access, and require checksum, positive byte count and matching identity for completed metadata.
- [x] Reconcile missing/corrupt files and mark abandoned transfers failed after the native transfer service confirms they are inactive.

- [x] Local-first playback with the network unavailable.

- [x] Download metadata survives a new shared-store instance and reconciles a missing file.

`LibraryStoreTest` covers the store; `:shared:macosArm64Test` ran 42 tests with no failures on 2026-11-24.

#### T1 contract and validation evidence

- `reciters()`, `editions()` and `surah()` return `RecitersResult`, `EditionsResult` and `SurahResult`. Check `failure` before consuming content; successful empty lists have no failure. Expected failures carry stable code, retry eligibility and safe display text; cancellation and unexpected exceptions still throw.
- `QuranLibrary.downloads()` exposes persisted metadata before network discovery. Native applications own file inspection and must reconcile records before offering local playback. Metadata checks alone do not verify a file on disk.
- The core records only finished downloads. Each app keeps its own line of unfinished transfers and drops the record of a missing or wrongly sized file at launch.
- Bundled text remains enabled under the existing owner decision. Custom imported JSON never inherits the bundled text's verified status.
- MP3Quran timing discovery must match both the edition ID and `folder_url` to the selected audio folder. This prevents mismatched-folder timing; it does not establish immutable audio revision identity. The remaining proof is deferred and must be completed before timing or highlighting behavior changes.
- `hasTiming` means compatible timing is advertised for the edition; a track may still be untimed when its surah timing is missing or invalid. MP3Quran trailing unmapped segments (`ayah > verseCount` without Mushaf polygon/page) normalize to unlabeled `0` regions; upstream-truncated edition `74` (missing the final ayah on 112/114 surahs, verified by `python3 Tilawa/scripts/audit_mp3quran_timing.py`) is excluded from advertising `hasTiming`.
- Run `python3 Tilawa/scripts/check_content.py` from the repository root. It checks the pinned JSON SHA-256, chapter metadata, sequential verse numbers, all 114 chapter dispatches, and exact equality of all 6,236 compiled verses.
- Run `python3 setup/workspace.py build all --release-core --smoke` and `python3 setup/dev-android.py debug test lint instrumentation` from the repository root, followed by the iOS scheme tests. Tests now cover timing discovery outage/retry, folder mismatch, invalid surah IDs, cancellation/retry, incompatible riwayah, successful empty catalog caching, incomplete/corrupt metadata and abandoned transfers.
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

### T2

#### Candidates and evidence

Checked against Maven Central module metadata on 2026-09-22.

| Candidate | `mingwX64` | `linuxX64` | Verdict |
|---|---|---|---|
| SQLDelight `native-driver` → SQLiter 1.3.3 | artifact published | artifact published | **Rejected.** The artifacts exist, but SQLiter links `-lsqlite3` against a system SQLite. The `mingwX64` target then links only on a Windows host, which breaks local and CI cross-compilation from macOS. |
| `kotlinx-io-core` 0.9.1 | published | published | **Selected.** JetBrains-maintained, covers every target this project builds, needs no system library. |

An earlier comment in `shared/build.gradle.kts` claimed SQLiter publishes no `linuxX64` variant. That was wrong: 1.3.1 and later publish both `linux_x64` and `mingw_x64`. The real constraint is the `-lsqlite3` link, not the missing artifact. The comment is replaced.

SQL was also more machinery than the data needs. See [Persistence and content](../TECH.md#persistence-and-content).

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

### T3

Status: active. The redesign landed on 2026-11-23.

- `Catalog` loads reciters, every edition and the chapters once for the app. `ListeningHistory` and `UserLibrary` republish the shared history and collections, kept apart because playback saves progress every 10 seconds and only History shows it. `NowPlaying` owns the queue: play all, continue to the next surah and resume at a stored position.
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

### T4

Status: active. Android v1 implemented and verified on 2026-12-15/16 against `Pixel_10` (Android 17.0) and physical `Google Pixel 6` (Android 17, Debug APK).

- Common layout under `Tilawa/androidApp/src/com/hashem/tilawa/` (`app/`, `shell/`, `features/`, `library/`, `playback/`, `components/`, `designsystem/`, `platform/`) with Jetpack Compose, Material 3 adaptive navigation (`NavigationBar` compact / `NavigationRail` at width `>= 600dp`), `ViewModel` + `collectAsStateWithLifecycle`, app-scoped `Catalog` loading (surviving cold-launch `MainActivity` recreation and publishing local chapters immediately), Media3 `TilawaPlaybackService` (`MediaSessionService`, `ForwardingSimpleBasePlayer` dynamic queue commands, trusted-controller `onConnect`, lazy `onGetSession`, idle `onTaskRemoved` controller release) + ExoPlayer bound via `PlaybackController` (`MediaController` with reconnect-on-demand after disconnect), non-empty timeline across surah transitions (preserving Android 12+ foreground service), UI-only cold-launch paused restore (no launch-time stream or media notification until Play), audio focus/noisy-route handling, `android:allowBackup="false"` + `android:fullBackupContent="false"` + Android 12+ `dataExtractionRules` local-only privacy, `SENTRY_DSN_ANDROID`-only consent- and DSN-gated `Diagnostics` / `FirstAudioTimer`, TalkBack-labeled seek slider & loading controls, and local `TilawaIcons` (reducing debug APK from 82.7 MB to ~55 MB).
- Automated checks passed after final edits with zero warnings in `:androidApp:compileDebugKotlin`: `check_architecture.py`, `check_content.py`, 71 shared macOS tests + 11 `TilawaMacTests`, remote core builds (`:shared:mingwX64Test` + `TilawaWindowsTests` 132 assertions, `:shared:linuxX64Test` + `TilawaLinuxTests` 95 assertions, 0 warnings/errors), 35 Android JVM unit tests (`FormattingTest` 3, `HistoryViewModelTest` 1, `ReciterDetailViewModelTest` 3, `RecitersViewModelTest` 6, `UserLibraryTest` 5, `NowPlayingTest` 13, `AppRouterTest` 4), and 7/7 Android instrumented tests on physical Pixel 6 (`AyahLensGestureTest` 2, `DurableStoreRoundTripTest` 1 isolated via `tilawa.state.dir`, `MobileJourneyUiTest` 1, `TilawaPlaybackServiceTest` 3).
- Live `Pixel_10` and physical Pixel 6 (Android 17 / SDK 37) verification covered the Mobile First Journey: 246 reciters, English search, Mujawwad filter -> Abdul Basit (edition 51 preselected) -> clear filters -> Default Murattal (edition 53), timed `Al-Fatihah` playback (`dumpsys media_session` active `PLAYING(3)`, `USAGE_MEDIA` / `CONTENT_TYPE_SPEECH`, `AUDIOFOCUS_GAIN` with `DELAY_OK|PAUSES_ON_DUCKABLE_LOSS`, `isForeground=true` `MediaStyle` notification), navigating to Library while playing, seamless dark `ReciterDetailScreen` flowing behind `MiniPlayerBar` with pinned top bar, expanded `NowPlayingScreen` with `AyahLens` and unboxed gold calligraphy, `QueueSheet` drag/Move down and Remove, cold-launch paused restore keeping `TilawaPlaybackService` unstarted (no active MediaSession leak), OS keyguard locked-screen (`mWakefulness=Dozing`, `showing=true`) `pause`/`play` controls and natural locked-screen auto-advance from `Al-Fatihah` to `Al-Baqarah` preserving `isForeground=true` with zero `ForegroundServiceStartNotAllowedException`, force-stop relaunch paused restore and History Resume, rapid multi-surah selection on Al-Husary, real Wi-Fi outage error (`Couldn’t play · Tap to retry` and offline Home banner with History readable) and same-process Retry recovery, Settings Dark + Green + live Arabic RTL (`AppCompatDelegate.setApplicationLocales`, Arabic-Indic digits, 6-form plurals, strictly LTR player controls/`AyahLens`/progress bars, unmirrored calligraphy), landscape `NavigationRail` (`2424x1080`), and light status-bar icons on dark stages and Dark theme.
- 2026-12-16 Android 17 emulator — 8 instrumented tests passed, including forced compact and 1024 × 768dp journeys. Inspected the live 1280 × 900dp Reciters list/detail and Library/History split views.
- Release verification — the initial R8 9.6.3 override produced unsigned APK and AAB with the Android project DSN. A debug-signed copy of the shrunk APK showed consent on first launch. Declining allowed catalog access and persisted after cold launch. TalkBack bound and displayed focus on Home. This emulator run checked focus only.
- AGP 9.5.3 and Gradle 9.6.0 built the release APK and AAB with bundled R8 9.5.29 and no Kotlin metadata warnings. All 39 JVM tests passed. The instrumented test APK compiled.
- Remaining gaps: consented Android app payload and withdrawal checks, live external audio-focus/call interruption and physical headset unplug on hardware, non-ASCII Arabic IME entry in the live search field (covered in JVM unit tests), tablet two-pane hardware verification, and release signing.

### T5

Status: active. iOS v1 implemented and verified on 2026-12-15/16 against `iPhone 18 Pro` and `iPad Pro 13-inch (M5)` simulators (iOS 27.0) and debug-installed on physical `iPhone 13 Pro Max` (iOS 27.2.1).

- Common layout under `Tilawa/iosApp/iosApp/` (`App/`, `Shell/`, `Features/{Home,Reciters,ReciterDetail,Library,History,Collections,Player,Settings}`, `Library/`, `Playback/`, `Components/`, `DesignSystem/`, `Platform/`) with `Localizable.xcstrings` (273 EN+AR keys and 6-form Arabic plurals), Dynamic Type semantic typography, WCAG-compliant dark/stage accent foregrounds (`#062117` on Green, `#211705` on Gold), bundled `TilawaRuqaaInk-Regular.ttf` + `surah-name-v4.ttf` via `UIAppFonts`, `UIBackgroundModes = [audio]`, `Application Support/Tilawa` excluded from iCloud Backup, SwiftUI `TabView` + `.tabViewBottomAccessory` (`NavigationStack`) on compact widths and `NavigationSplitView` + detail `.safeAreaInset` on regular widths, custom `@GestureState` capsule `NowPlayingScrubber` (avoiding iOS 26/27 `Slider.onEditingChanged` FB20283439, supporting tap-to-seek, drag-to-scrub, and VoiceOver adjustable stepping), application-owned `PlaybackController` (`AVPlayer`, intent-guarded serial `audioSessionQueue`, `seekGeneration`/item-guarded seeking with uncommitted resume preservation and `.ended` -> `.paused` seek transition, explicit-pause interruption cancellation, headphone-disconnect load cancellation, UI-only cold-launch paused restore with no launch-time stream or `MPNowPlayingInfoCenter` leak, seamless surah transition without clearing `AVPlayerItem`, `MPNowPlayingInfoCenter`, and `MPRemoteCommandCenter`), active-host collection naming alert, stable-ID queue reordering, and consent- and DSN-gated `Diagnostics`.
- Automated checks passed after final edits with zero Swift compiler warnings or errors: `check_architecture.py`, `check_content.py`, `iosAppTests.xctest` (36/36 passed on BOTH `iPhone 18 Pro` iOS 27.0 simulator and physical `iPhone 13 Pro Max` iOS 27.2.1 across `CatalogTests` 5, `LocalizationTests` 4, `NowPlayingTests` 12, `PlaybackControllerLifecycleTests` 5, `ReciterDetailTests` 2, `RecitersViewModelTests` 6, `UserLibraryTests` 2 — all isolated via `TILAWA_STATE_DIR` and `registersSystemControls: false`), and `iosAppUITests.xctest` (`MobileJourneyUITests.testPrimaryMobileJourneyAndRetryAndRelaunchResume`, 1/1 passed on `iPhone 18 Pro` simulator against isolated `TILAWA_TEST_ISOLATION_ID` storage/UserDefaults and deterministic local WAV fixture verifying `-tilawa-fail-next-stream` Retry recovery to observed `Playing`, navigating to Library while playing, Now Playing + Queue sheet + live seekbar drag, unconditional dismiss & explicit pause at non-zero elapsed position, and terminate/relaunch paused restore preserving non-zero position).
- Live simulator verification: `iPhone 18 Pro` (iOS 27.0) covered first-launch Home and Continue Listening + Liquid Glass mini-player, 246 reciters, Mujawwad filter (`8 of 246`) -> Abdul Basit Mujawwad preselected -> Back retaining filter -> Clear -> Default Murattal + Verse Sync, timed `Al-Fatihah` playback, Library tab during playback, `ReciterDetailView` (Dark + Gold high-contrast buttons/chips, gold favorite star tint, no secondary Arabic reciter subtitle), `HistoryView` (session count, ContinueCard reciter/style/accessible button, offline legibility), `NowPlayingView` obsidian stage + unboxed gold calligraphy + `NowPlayingScrubber` (tap-to-seek while restored-paused, forward/backward drag while playing and paused) + `AyahLens`, natural completion auto-advancing `Al-Fatihah -> Al-Baqarah`, `QueueSheet`, background playback survival (`2:18 -> 3:11`, Āyah 14), pause midway + terminate/relaunch paused restore + History Resume, `Al-Husary` rapid surah switching, Settings Dark + Green/Gold (Privacy hidden), and Arabic RTL (`Home`, `ReciterDetailView`, and `NowPlayingView` with Arabic-Indic numerals, 6-form plurals, strictly LTR transport/scrubber/`AyahLens`/progress bars, LRI-isolated `pos / dur`, and unmirrored `SurahGlyph` calligraphy). `iPad Pro 13-inch (M5)` (iOS 27.0) covered the `NavigationSplitView` sidebar (unlabeled Home/Reciters/History, Library Favorites count, single Settings gear), 3-column adaptive Home and Reciters grids, Home Favorites subsection counts, pushed `ReciterDetailView` with the persistent dark-glass bottom `MiniPlayerBar`, `History`, and `NowPlayingView`.
- Release verification — the Apple Development archive passed strict signature verification and included the iOS project DSN. Distribution export remains open. The simulator passed 39 unit tests and one UI journey.
- Remaining gaps: consented iOS app payload and withdrawal checks, physical iPad hardware, visual Lock Screen media widget and live system interruption / background surah auto-advance check on device (simulator `lock-screen lock` landed on SpringBoard Home rather than Lock Screen UI), physical AirPods/headset unplug, live airplane/network outage beyond `-tilawa-fail-next-stream`, and release signing.

### T6

Status: active. The macOS feature set landed unpackaged on 2026-12-05.

- `Core/` holds the only callers of the generated API: `Catalog` loads reciters, every edition and the chapters once; `ListeningHistory` and `UserLibrary` republish sessions and collections and dispose each generated wrapper after reading it. `Playback/` mirrors macOS: `PlaybackController` owns one `MediaPlayer` and reports only its observed state, and `NowPlaying` owns the queue, resume and session saves.
- The screens follow the Windows boards (`design/windows/*.dc.html`) and `design/windows/TilawaTokens.xaml`. Pages are built in C#; anything that changes with theme or accent is a XAML style in `Themes/Styles.xaml`, so Light, Dark, System and the three accents switch in place. The sidebar's Library header uses its own template (`NavHeader`): the stock header shows text only and disables its content, which disabled the + button.
- One deliberate departure from the boards, chosen by the product owner on 2026-12-05: the title bar holds the sidebar toggle and then Back (Fluent's `TitleBar` places Back first, so `MainWindow` swaps their columns and their order in the tree, keeping focus order with the visual one; chosen 2026-12-07), and the queue toggle sits in the player bar beside the volume instead of the title bar. Its icon is a play mark leading a list, like Media Player's Play queue, drawn as a `PathIcon` since Segoe Fluent Icons has no such glyph. Closing the sidebar leaves an icon rail, which hides the Library header; Ctrl+N still adds a collection.
- Keyboard: Ctrl+F search, Ctrl+N new collection, Ctrl+Left and Ctrl+Right move between surahs, and Ctrl+Shift+Left and Ctrl+Shift+Right move between āyāt within the current timed surah. Alt+Left and the mouse back button go back, Ctrl+, opens Settings, and Space toggles playback outside text fields. Transport shortcuts preserve text editing while a text field has focus. Enter and double-click activate a row, and rows expose Invoke to UI Automation.
- Parity update (2026-12-12, see `build/parity/windows-phases2-7.md`): Windows Phase 1–6 parity changes (`Shell/PlayerBar.cs`, `Shell/AyahLens.cs`, `Shell/QueuePane.cs`, `Pages/LibraryPages.cs`, `MainWindow.xaml.cs`, plus `Tilawa/windowsTests/` with 30 assertions and shared `QuranRepositoryImpl` variant preservation) build cleanly (`0` warnings/errors) and pass `dev-win.ps1 -Smoke` and live UIA sweeps (`unnamed=0` across Home, Reciters, ReciterProfile, Reciter+Timed+Queue, Favorites, History, Settings; `AyahLens` step/collapse and multi-reciter switching verified after fixing shared `_error` parent detachment in `PlayerBar.cs`). Remote DWM desktop captures on `hashem-windows` returned black swapchain frames even on `refs/checkpoints/parity-1`, while in-process `RenderTargetBitmap` returned non-empty frames; that pass did not verify live Narrator speech, physical S0ix suspend/wake or real network loss.
- Screen capture of WinUI 3 content was black on the verification host (a blank WinUI template app was too), so screens were checked with a temporary `RenderTargetBitmap` hook, since removed, against headless-Chrome renders of the boards, with `winapp ui` driving the app and a `GlobalSystemMediaTransportControlsSessionManager` query checking SMTC. From the signed-in console session, GDI capture shows WinUI content normally, and the screenshot runner used it (2026-12-09).
- Checked in the built app on 2026-12-05: Home, Reciters with filters, count and Arabic search, Reciter detail, the edition with surah lengths, playback with seek markers, the āyah position and continuation to the next surah, the queue, History with the continue card, resume at the stored position, Pause and the empty state, Favorites with reciters and the Added column, collections (create, add from the row submenu, rename, delete with Cancel as default), drag reordering of the queue and a collection, the hover heart on reciter cards, Space on a focused row, Settings with live theme and accent, SMTC metadata and remote pause. A UI Automation sweep of Reciters, Reciter detail, the edition, History, Favorites and Settings found no unnamed interactive control.
- Rows are their own list containers (`RowItem`). A drag reorder re-prepares the moved row as if it held data, which empties it and drops its accessibility peer, so the row restores its content and the list rebinds after the drop. `DragItemsCompleted` reports the row's content, not the row, so the collection page finds the move by comparing orders. A focused row plays and pauses on Space, which the list would otherwise swallow.
- Packaging: Debug stays unpackaged, since CI builds it, and Release is the MSIX. `winapp package windowsApp/TilawaWindows.csproj --arch x64 --cert <pfx>` builds a trimmed package that carries .NET and depends on the Windows App Runtime 1.8 framework package. To sideload it, trust the certificate, then run `Add-AppxPackage <msix> -DependencyPath Microsoft.WindowsAppRuntime.1.8.msix`; the runtime package ships in the `Microsoft.WindowsAppSDK.Runtime` NuGet under `tools/MSIX/win10-x64`. The publisher `CN=Tilawa Dev` is a development identity, and the PFX stays out of the repository. Trimming disables reflection JSON, so `Preferences` uses a generated `JsonSerializerContext`; without it, settings silently stopped saving.
- The trimmed Release build, run unpackaged on 2026-12-05, loaded the catalog, played a timed surah with its āyah position, paused, reported to SMTC and saved settings.
- The catalog failure state was checked on 2026-12-05 by failing the first load with a temporary Debug switch, since removed: Home and Reciters showed "Couldn't reach the catalogue" with Try Again, History and Favorites stayed readable, and Try Again loaded the catalog on both pages without a restart. A real network outage is not yet exercised.
- The signed MSIX installs and runs on the development machine (2026-12-05). Not yet exercised: the clean MSIX install (Windows Sandbox fails to initialize on the verification host, 0x80070780), a real network outage and a live Narrator pass.
- Closing the window hides it (`AppWindow.Hide`), and `Shell/TrayIcon` keeps a notification-area icon through `Shell_NotifyIcon`, receiving its messages by subclassing the main window. `Program.Main` makes Tilawa one instance with `AppInstance.FindOrRegisterForKey`, so a second launch shows the hidden window. Every restart ends the process without the normal quit path, so `Services.SaveBeforeExit` removes the icon first and a failed restart restores it (2026-12-09).
- Contrast: accent text uses the system accent ramp, so a dark system accent in the Dark theme falls to about 2.2:1 (measured with a dark red accent). P10's contrast check must cover it.

### T7

On Ubuntu x64 under Xvfb (2026-12-13), dragging the āyah lens 150 px left moved the window before the fix. After the lens claimed the gesture, MPRIS reported a 50 s advance for the same drag and a 30 s rewind for a 90 px drag right. The window stayed in place and click-to-seek still worked.

Closing the window while audio plays hides it (`close-request`), and GApplication's single instance and MPRIS Raise present it again (2026-12-09).

The installed x64 Flatpak passed the v1 journey in emulated GNOME Wayland and X11 sessions. Verification covered catalog search and combined filters, edition selection, timed and untimed playback, navigation during playback, queue and library actions, native GNOME media controls, and resume at the saved position after restart. Single-click selection and double-click or Enter playback worked. Empty and unavailable library states were exercised with saved-data fixtures. A successful empty catalog was verified with a catalog fixture.

Parity update (2026-12-12, see `build/parity/linux-phases2-7.md`): Linux Phase 1–6 parity changes (`PlayerViews.cs`, `AyahLens.cs`, `SurahArtwork.cs`, `layout.css`, `SavedPages.cs`, `ReciterProfile.cs`, `MainWindow.cs`, `Playback.cs`, plus `Tilawa/linuxTests/` with 19 assertions and shared `QuranRepositoryImpl` variant preservation) build with `0` warnings/errors, pass `:shared:linuxX64Test` (`55/55`), `dev-linux.sh --smoke`, `dev-linux.sh --flatpak-smoke`, live AT-SPI sweeps (`unnamed=0` across all primary views, including `ReciterProfile` after switching hero buttons to `Gtk.Button.New()`), and visual screenshot verification in Dark+Green, Light+Gold and Arabic RTL (`linux-p2-*.png`). That pass did not verify physical sleep/wake or live Orca speech.

Orca spoke catalog completion, elapsed and total seek times, menu actions, interruption, end of playback, and failures. Keyboard Retry restored playback after network failure. Stopping and restarting the test desktop audio service recovered the same recording through Retry. GStreamer event tests verified that buffering and interruption freeze the clock, clock loss preserves the selected recording, and playback can restart after end of stream. Rapid selection kept the latest surah playing. F6 and Shift+F6 moved focus between areas in LTR and RTL. The compact edition and retry screens remained operable with high contrast and a larger GTK font.

### Desktop profiles and diagnostics

Status: macOS, Windows and Linux build this page. The country and dates line shows placeholder data for Al-Husary and Al-Minshawi until curated profiles exist. macOS fades overflowing tabs on macOS 15 and later. Windows uses WinUI's scrollable SelectorBar. Linux uses a scrollable Adwaita toggle group.

- Envelopes from the .NET configuration were captured on a local server on 2026-12-05: sessions, the transaction and an unhandled crash arrive, with only the random installation ID.
- Verified 2026-12-08: a test error from each running app arrived in its project. They were a macOS `NSException`, Windows exceptions from a XAML event, a `DispatcherQueue` callback and an `async void` handler, and a Linux GLib callback exception. A macOS crash symbolicated to file and line after its dSYM upload.
