<div align="center">

<img src="Tilawa/linuxApp/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg" width="96" height="96" alt="Tilawa icon" />

# Tilawa · تلاوة

**A fast, calm, native Quran audio player for macOS, Windows, Linux, iOS, and Android.**

[![Tilawa CI](https://github.com/AhmedvHashem/Tilawa/actions/workflows/platform-ci.yml/badge.svg)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/platform-ci.yml)
![Kotlin Multiplatform](https://img.shields.io/badge/Kotlin_Multiplatform-2.4.10-7F52FF?logo=kotlin&logoColor=white)
![Platforms](https://img.shields.io/badge/Platforms-macOS_%7C_Windows_%7C_Linux_%7C_iOS_%7C_Android-1B7A5A)

[Overview](#overview) · [Listening Journey](#the-listening-journey) · [Native Platforms](#native-on-every-platform) · [Architecture](#architecture) · [Getting Started](#getting-started) · [Roadmap](#roadmap)

<br />

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-reciters-dark.png" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-reciters-light.png" />
  <img src="docs/images/macos-reciters-light.png" alt="Tilawa on macOS — Reciters catalog with filters and persistent player bar" width="100%" />
</picture>

</div>

---

## Overview

> *Discover a reciter, choose a riwayah and recording style, then listen to a continuous surah through a calm, reliable native player.*

**Tilawa** is designed around listening and contemplation. Version 1 focuses intentionally on audio streaming and a local personal library—no feeds, no social noise, no user accounts, and no visual clutter.

- **Curated & Full Reciter Catalog** — Opens with 10 curated featured reciters alongside the full [MP3Quran](https://www.mp3quran.net/) catalog (240+ reciters). Search in English, Arabic, or transliteration, and combine filters for *riwayah* (*Ḥafṣ ʿan ʿĀṣim*, *Warsh*, *Qālūn*, *Al-Dūrī*), recording style (*Murattal*, *Mujawwad*, *Muʿallim*), and **Verse Sync**.
- **Gapless Continuous Surah Playback & Verse Sync** — Plays one continuous audio file per surah (never chained per-ayah clips) through a persistent player bar present on every screen. When verified timing is available, the scrubber displays ayah seek markers and a live `Āyah X of Y` badge driven directly by the native player's reported media position.
- **Now Playing Queue** — Inspect and reorder upcoming surahs, insert with **Play Next** or **Add to Queue**, or start **Play All** and **Shuffle** from any edition or collection.
- **Local History & Collections** — Pick up where you stopped from the **Continue listening** card, browse day-grouped listening **History**, and organize reciters and recitations into **Favorites** and custom **Collections** saved atomically on-device.
- **Respectful Quranic Craft** — Formal *riwayah* transliteration, optical ink-bounds centering for `Amiri Quran` Arabic initials and Arabic-Indic surah numerals (`١..١١٤`), Light and Dark appearances, and System, Green, and Gold accents.

---

## The Listening Journey

Tilawa follows a clear listening chain—**Home / Reciters → Reciter Detail → Recording Edition → Persistent Player**—surrounded by a local library of **History**, **Favorites**, and user **Collections**.

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Editions by Riwayah &amp; Style</strong><br />
      <sub>Grouped by <em>riwayah</em> and style with exclusive <strong>Verse Sync</strong> and <strong>Full Audio</strong> badges.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-reciter-detail-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-reciter-detail-light.png" />
        <img src="docs/images/macos-reciter-detail-light.png" alt="Reciter detail screen grouping editions by riwayah and style" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Recording Edition &amp; Queue</strong><br />
      <sub>All 114 surahs in <em>muṣḥaf</em> order with Play All, Shuffle, and a reorderable Now Playing queue.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-light.png" />
        <img src="docs/images/macos-edition-queue-light.png" alt="Recording edition surah list alongside the Now Playing queue sidebar" width="100%" />
      </picture>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>History &amp; Instant Resume</strong><br />
      <sub>Continue listening card with exact position and remaining time, plus day-grouped history.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-history-light.png" />
        <img src="docs/images/macos-history-light.png" alt="History screen showing Continue listening and day-grouped sessions" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Favorites &amp; Collections</strong><br />
      <sub>Keep favorite reciters and custom recitation playlists locally with manual reordering.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-favorites-light.png" />
        <img src="docs/images/macos-favorites-light.png" alt="Favorites pinned collection with favorite reciters and recitations" width="100%" />
      </picture>
    </td>
  </tr>
</table>

---

## Native on Every Platform

Tilawa targets **functional parity, not pixel parity** ([design/DESIGN_SYSTEM.md](design/DESIGN_SYSTEM.md)). Roughly **80%** of each shell uses its host OS toolkit—navigation split views, materials, keyboard shortcuts, accessibility, and system media controls—while **20%** carries Tilawa's shared Quranic identity (emerald/gold accents, warm *muṣḥaf* & ornament tiles, and `Amiri Quran` typography).

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Windows 11 · WinUI 3 / Fluent 2</strong><br />
      <sub><code>Mica</code> &amp; <code>DesktopAcrylic</code> surfaces, <code>NavigationView</code>, titlebar <code>AutoSuggestBox</code>, SMTC.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-reciters-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-reciters-light.png" />
        <img src="docs/images/windows-reciters-light.png" alt="Tilawa Windows 11 WinUI 3 design direction" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>GNOME Linux · GTK 4 + libadwaita</strong><br />
      <sub><code>Adw.NavigationSplitView</code>, split <code>Adw.HeaderBar</code>s, <code>Adw.SearchBar</code>, GStreamer + MPRIS.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-reciters-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-reciters-light.png" />
        <img src="docs/images/linux-reciters-light.png" alt="Tilawa GNOME Linux GTK 4 and libadwaita design direction" width="100%" />
      </picture>
    </td>
  </tr>
</table>

| Platform | Target | UI Stack | Native Media &amp; System Controls | Shared Core Bridge | Current Status |
|---|---|---|---|---|---|
| **macOS** | `macosArm64` (Apple Silicon) | SwiftUI + AppKit (Liquid Glass on macOS 26+) | `AVPlayer` + Now Playing &amp; media keys | XCFramework + [SKIE](https://skie.touchlab.co/) | **Canonical v1 built** (accessibility &amp; offline polish ongoing) |
| **Android** | Kotlin/JVM (`minSdk` 30) | Jetpack Compose + Material 3 Adaptive | Media3 `ExoPlayer` + `MediaSessionService` | Direct Kotlin/JVM | Interop proved; v1 product UI upcoming |
| **iOS** | `iosArm64`, `iosSimulatorArm64` | SwiftUI (`NavigationSplitView` / `NavigationStack`) | `AVPlayer` + `AVAudioSession` + Control Center | XCFramework + SKIE | Interop proved; v1 product UI upcoming |
| **Windows** | `win-x64` (`mingwX64`) | C# (.NET 10) + WinUI 3 / Windows App SDK | `Windows.Media.Playback.MediaPlayer` + SMTC | `kotlin-native-nuget` DLL | Native v1 app and signed x64 MSIX build |
| **Linux** | `linux-x64` (`linuxX64`) | C# (.NET 10) + [Gir.Core](https://github.com/gircore/gir.core) (GTK 4 + libadwaita) | GStreamer + MPRIS (D-Bus) | `kotlin-native-nuget` `.so` | Native v1 app and Flatpak build |

---

## Architecture

One **Kotlin Multiplatform** shared core ([`Tilawa/shared`](Tilawa/shared)) owns everything that must behave identically across devices, while five thin native shells own UI, navigation, audio decoding, lifecycle, and OS integration.

```mermaid
flowchart LR
    subgraph Shared["Kotlin Multiplatform Shared Core (Tilawa/shared)"]
        API["QuranLibrary API"]
        Domain["Catalog, Riwayah &amp; Timing Resolver"]
        Store["LibraryStore (atomic kotlinx-io JSON)"]
        HTTP["Ktor Client (OkHttp · Darwin · WinHTTP · libcurl)"]
        API --> Domain
        API --> Store
        Domain --> HTTP
    end

    Shared -->|"Direct Kotlin/JVM"| Android["Android · Compose + Media3"]
    Shared -->|"XCFramework + SKIE"| iOS["iOS · SwiftUI + AVPlayer"]
    Shared -->|"XCFramework + SKIE"| macOS["macOS · SwiftUI/AppKit + AVPlayer"]
    Shared -->|"kotlin-native-nuget (DLL)"| Windows["Windows · WinUI 3 + MediaPlayer"]
    Shared -->|"kotlin-native-nuget (.so)"| Linux["Linux · Gir.Core GTK 4/Adw + GStreamer"]
```

- **Shared Core Owns**: [`QuranLibrary`](Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/QuranLibrary.kt) composition root, MP3Quran catalog retrieval & mapping, recording/riwayah/timing compatibility rules, pure `[start, end)` position-to-ayah resolution, queue policy, checksum-pinned bundled Quran chapter/verse metadata (114 surahs, 6,236 āyāt for validation and counts), and atomic document persistence via `kotlinx-io` ([`LibraryStore`](Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/LibraryStore.kt)).
- **Native Shells Own**: Views, navigation stacks, windowing, audio playback engines (`AVPlayer`, Media3 `ExoPlayer`, WinRT `MediaPlayer`, GStreamer), audio focus/interruptions, lock-screen/system media transport controls, and platform accessibility.

---

## Repository Layout

```text
.
├── .ai/                         # Authoritative product & technical specs (PRODUCT.md, TECH.md)
├── .github/workflows/           # Desktop CI and release packaging
├── design/                      # Cross-platform design system, tokens.json & HTML spec boards
│   ├── DESIGN_SYSTEM.md         # 80/20 platform expression matrix & component contract
│   ├── macOS/                   # Canonical macOS design boards
│   ├── windows/                 # WinUI 3 / Fluent 2 design boards + TilawaTokens.xaml
│   └── linux/                   # GNOME GTK 4 / libadwaita design boards + style*.css
├── docs/images/                 # Light & Dark screenshots rendered from the design boards
└── Tilawa/                      # Multiplatform Gradle, SwiftPM, and .NET workspaces
    ├── shared/                  # KMP shared core (domain, MP3Quran client, LibraryStore, Quran data)
    ├── macosApp/                # Canonical macOS SwiftUI/AppKit app (SwiftPM)
    ├── androidApp/              # Android Jetpack Compose shell
    ├── iosApp/                  # iOS SwiftUI Xcode project
    ├── windowsApp/              # Windows x64 WinUI 3 application and MSIX
    ├── linuxApp/                # Linux x64 Gir.Core (GTK 4 + libadwaita) application and Flatpak
    ├── interopSmoke/            # .NET runtime smoke tests for Windows & Linux NuGet bindings
    └── scripts/                 # Content integrity check & design token generator
```

---

## Getting Started

### Desktop prerequisites

- **All platforms**: JDK 21, Python 3
- **macOS** requires Xcode 26+
- **Desktop (.NET shells)**: .NET 10 SDK (`win-x64` for WinUI 3; `linux-x64` with GTK 4 / libadwaita / GStreamer for GNOME)

### Verify, Build, and Run

CI runs on pull requests, pushes to `main`, and manual dispatch. It checks the bundled Quran data before building macOS, Windows, and Linux. Android and iOS builds are paused in hosted CI. [Workflow definition](.github/workflows/platform-ci.yml)

1. **Verify bundled Quran content integrity** (checks pinned SHA-256, all 114 chapters, and 6,236 compiled verses):

   ```sh
   python3 Tilawa/scripts/check_content.py
   ```

2. **Build and run the macOS app** from the repository root.

   ```sh
   ./setup/dev-mac.sh --core
   ```

3. **Build the Windows or Linux app** from the repository root.

   ```sh
   # Linux (x64 host)
   ./setup/dev-linux.sh --core --build-only
   ```

   ```powershell
   # Windows (x64 host)
   .\setup\dev-win.ps1 -Core -BuildOnly
   ```

4. **Regenerate cross-platform design tokens or inspect the design boards locally**.

   ```sh
   python3 Tilawa/scripts/generate_tokens.py
   python3 -m http.server -d design 8080
   ```

### Linux Flatpak

The native build uses GTK 4.20, libadwaita 1.8, GStreamer with MP3 playback, Fontconfig, and `glib-compile-resources`. The Flatpak uses the GNOME 49 runtime. After building the shared NuGet package, run from the repository root on an x64 Linux host with Flatpak Builder and elfutils installed.

```sh
flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo
flatpak install --user flathub org.gnome.Platform//49 org.gnome.Sdk//49
./setup/package-linux.sh
flatpak install --user --bundle Tilawa/linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
flatpak run com.hashem.Tilawa
```

The Linux app bundles Noto Naskh Arabic 2.021 for Arabic labels and Arabic-Indic numerals. The pinned font has SHA-256 `6f0a92031367b2f5a2078fe9d24f3433122b61a0bad57c423aad8f3c39aa2e6e`. [Upstream release](https://github.com/notofonts/arabic/releases/tag/NotoNaskhArabic-v2.021) · [SIL Open Font License](Tilawa/linuxApp/fonts/OFL.txt).

### Desktop releases

1. Push a version tag such as `v0.1.0` for the commit on `main` you want to release.
2. In Actions, run **Prepare desktop release** from `main` and enter that tag. Select **Prepare a prerelease without signing credentials** for an unsigned preview. The workflow creates a draft or uses the existing draft for the tag.
3. Open the draft from the workflow summary and publish it after reviewing the release notes and all three assets. GitHub locks assets once a release is published. [Release workflow](.github/workflows/desktop-release.yml) · [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)

| Platform | Signed release | Unsigned preview |
|---|---|---|
| Windows x64 | Signed MSIX | Self-contained ZIP. Extract it and run `TilawaWindows.exe`. |
| macOS Apple Silicon | Signed and notarized `Tilawa.app` in a ZIP | Ad-hoc-signed `Tilawa.app` in a ZIP |
| Linux x64 | Flatpak using the GNOME 49 runtime from Flathub | Flatpak using the same runtime |

Windows security policies may block the preview. macOS may require approval in Privacy & Security after the first launch attempt. [Windows Smart App Control](https://support.microsoft.com/en-us/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions) · [macOS Gatekeeper](https://support.apple.com/en-us/102445)

For signed releases, configure the GitHub Actions secrets below. Keep the Windows certificate subject consistent across releases so Windows recognizes updates to the installed package.

| Platform | Secrets |
|---|---|
| Windows | `WINDOWS_CERTIFICATE_PFX` (base64-encoded trusted code-signing PFX), `WINDOWS_CERTIFICATE_PASSWORD` |
| macOS | `MACOS_CERTIFICATE_P12` (base64-encoded Developer ID Application identity), `MACOS_CERTIFICATE_PASSWORD`, `APPLE_ID`, `APPLE_APP_SPECIFIC_PASSWORD`, `APPLE_TEAM_ID` |

---

## Roadmap

Version 1 ships the streaming audio experience and local library across all five platforms first ([`.ai/PRODUCT.md`](.ai/PRODUCT.md)). Planned post-v1 milestones include:

- Full v1 native UI parity on **Android** and **iOS**
- **Offline downloads** with per-reciter storage budgets and background transfer reconciliation
- **Read-along Quran reader** with accessible reflowing Unicode text, focus mode, and independent text sizing
- **Ayah bookmarks**, repeat modes (surah, ayah, range), and verified seamless cross-surah transitions
- **Quran text search**, citation-preserving copy/share, and additional *riwayah* / Mushaf packs

---

## Attributions

- **Audio & Reciter Catalog**: Reciter catalog, continuous-surah audio streams, and ayah-timing metadata are provided by [MP3Quran](https://www.mp3quran.net/).
- **Quran Typography**: [Amiri Quran](https://github.com/aliftype/amiri) and [Scheherazade New](https://software.sil.org/scheherazade/) under the SIL Open Font License 1.1.
- **Bundled Quran Text**: Checksum-pinned Ḥafṣ text and chapter metadata bundled strictly for ayah counts and timing validation in v1.
