# Developing Tilawa

[![Apple](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-apple.yml?event=pull_request&label=Apple)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-apple.yml)
[![Windows](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-windows.yml?event=pull_request&label=Windows)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-windows.yml)
[![Linux](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-linux.yml?event=pull_request&label=Linux)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-linux.yml)
![Kotlin Multiplatform 2.5.0](https://img.shields.io/badge/Kotlin_Multiplatform-2.5.0-7F52FF?logo=kotlin&logoColor=white)

For desktop downloads, see the [README](../README.md). For current availability and product scope, see [Product status](PRODUCT.md).

## Architecture

The [Kotlin Multiplatform core](../Tilawa/shared) handles the reciter catalog, recording identity, ayah timing, queue policy, and local library storage. Each native app owns its UI, navigation, audio engine, lifecycle, media controls, and accessibility. macOS is the reference for the listening flow. Each platform uses its own controls and conventions. [Technical specification](../.ai/TECH.md) · [Product specification](../.ai/PRODUCT.md)

```mermaid
flowchart LR
    subgraph Shared["Kotlin Multiplatform core"]
        API["QuranLibrary API"]
        Domain["Catalog, riwayah and timing"]
        Store["LibraryStore (atomic JSON)"]
        HTTP["Ktor Client (OkHttp · Darwin · WinHTTP · libcurl)"]
        API --> Domain
        API --> Store
        Domain --> HTTP
    end

    Shared -->|"Direct Kotlin/JVM"| Android["Android · Compose + Media3"]
    Shared -->|"Swift Export"| iOS["iOS · SwiftUI + AVPlayer"]
    Shared -->|"Swift Export"| macOS["macOS · SwiftUI/AppKit + AVPlayer"]
    Shared -->|"kotlin-native-nuget (DLL)"| Windows["Windows · WinUI 3 + MediaPlayer"]
    Shared -->|"kotlin-native-nuget (.so)"| Linux["Linux · GTK 4/libadwaita + GStreamer"]
```

[`QuranLibrary`](../Tilawa/shared/src/com/hashem/tilawa/QuranLibrary.kt) exposes the shared API. The core retrieves the MP3Quran catalog, checks timing against the exact recording, and resolves reported playback positions to ayat using `[start, end)` intervals. It bundles checksum-pinned Ḥafṣ text and chapter metadata for ayah counts and timing validation. [`LibraryStore`](../Tilawa/shared/src/com/hashem/tilawa/data/LibraryStore.kt) writes library documents atomically with `kotlinx-io`.

| Platform | Target | UI | Playback and system controls |
| --- | --- | --- | --- |
| macOS 15+ | `macosArm64` | SwiftUI and AppKit, with Liquid Glass on macOS 26+ | `AVPlayer`, Now Playing, and media keys |
| Windows | `win-x64` / `mingwX64` | C# and .NET 10, WinUI 3, Fluent 2 materials and navigation | `Windows.Media.Playback.MediaPlayer` and SMTC |
| Linux | `linux-x64` / `linuxX64` | C# and .NET 10, [Gir.Core](https://github.com/gircore/gir.core), GTK 4 and libadwaita | GStreamer and MPRIS over D-Bus |
| iOS 18+ | `iosArm64`, `iosSimulatorArm64` | SwiftUI | `AVPlayer`, `AVAudioSession`, and Control Center |
| Android | Kotlin/JVM, `minSdk` 30 | Jetpack Compose and Material 3 | Media3 `ExoPlayer` and `MediaSessionService` |

The mobile rows describe the platform stacks for the iOS and Android apps in development.

## Repository layout

| Path | Contents |
| --- | --- |
| [`.ai/`](../.ai) | Authoritative product and technical specifications |
| [`.github/workflows/`](../.github/workflows) | Desktop CI and release packaging |
| [`setup/`](../setup) | Platform bootstrap, development runners, and packaging scripts |
| [`design/`](../design) | Design system, source tokens, and macOS, Windows, and Linux design boards |
| [`docs/images/`](images) | Real Full HD Light and Dark desktop screenshots for macOS, Windows, and Linux |
| [`Tilawa/shared/`](../Tilawa/shared) | Kotlin Multiplatform core, content, and shared tests |
| [`Tilawa/toolchain/`](../Tilawa/toolchain/README.md) | Local Swift Export and NuGet build plugins |
| [`Tilawa/`](../Tilawa) | Native app projects, `interopSmoke`, and maintenance scripts |

## Build and verify

Use Python 3 for the workspace runners. All targets and release builds use the pinned Kotlin Toolchain wrapper. Android uses the SDK command-line tools. macOS builds use Xcode 26 or later. Windows and Linux builds use the .NET 10 SDK. The native Linux build also needs GTK 4.20, libadwaita 1.8, GStreamer with MP3 playback, Fontconfig, and `glib-compile-resources`. See the [platform setup guide](../setup/SETUP.md) for installation, one-way sync from macOS, and interactive testing on Windows and Ubuntu.

Run the commands for your target from the repository root.

```sh
# Verify the pinned SHA-256, all 114 surahs, and 6,236 compiled ayat.
python3 Tilawa/scripts/check_content.py

# Android
(cd Tilawa && ./kotlin build -m androidApp && ./kotlin test -m androidApp)
python3 setup/dev-android.py lint instrumentation

# macOS Apple Silicon
./setup/dev-mac.sh --core

# Linux x64
./setup/dev-linux.sh --core --build-only
```

```powershell
# Windows x64
.\setup\dev-win.ps1 -Core -BuildOnly
```

CI runs on pull requests, pushes to `main` and manual runs. It verifies the bundled Quran content and checks that generated design tokens match `design/tokens.json`. The [Apple workflow](../.github/workflows/ci-apple.yml) runs iOS and macOS checks in one job on a single macOS runner. Platform builds skip changes that touch only `docs/`, `.ai/`, `website/`, `design/explorations/` or Markdown files.

[Quran content](../.github/workflows/ci-content.yml) · [Apple](../.github/workflows/ci-apple.yml) · [Windows](../.github/workflows/ci-windows.yml) · [Linux](../.github/workflows/ci-linux.yml) · [Android](../.github/workflows/ci-android.yml)

### Design tokens and boards

Edit [`design/tokens.json`](../design/tokens.json) and regenerate the Windows XAML and Linux CSS. The design boards document each platform's controls, layout, and materials. [Design system](../design/DESIGN_SYSTEM.md)

```sh
python3 Tilawa/scripts/generate_tokens.py
python3 -m http.server -d design 8080
```

### Build the Linux Flatpak

On a Linux x64 host with Flatpak Builder and elfutils installed, build the shared NuGet package with `./setup/dev-linux.sh --core --build-only`, then run the following commands from the repository root. The bundle uses GNOME 51.

```sh
flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo
flatpak install --user flathub org.gnome.Platform//51 org.gnome.Sdk//51
./setup/packaging/package-linux-flatpak.sh
flatpak install --user --bundle Tilawa/linuxApp/bin/flatpak/com.hashem.Tilawa.flatpak
flatpak run com.hashem.Tilawa
```

Use `./setup/dev-linux.sh --core --flatpak-smoke` to build and smoke-test the package with the setup runner.

Linux bundles Noto Naskh Arabic 2.021 for Arabic labels and Arabic-Indic numerals. The pinned font has SHA-256 `6f0a92031367b2f5a2078fe9d24f3433122b61a0bad57c423aad8f3c39aa2e6e`. [Font release](https://github.com/notofonts/arabic/releases/tag/NotoNaskhArabic-v2.021) · [SIL Open Font License](../Tilawa/linuxApp/fonts/OFL.txt)

## Desktop releases

1. Push a numeric version tag in the form `vMAJOR.MINOR.PATCH` for the commit on `main` you want to release.
2. Run **Prepare desktop release** from `main` in GitHub Actions and enter the tag. Select **Prepare a prerelease without signing credentials** for an unsigned preview. The workflow creates or updates a draft.
3. Open the draft from the workflow summary. Review the release notes and verify all three assets before publishing. GitHub locks release assets after publication. [Release workflow](../.github/workflows/desktop-release.yml) · [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)

| Platform | Signed release | Unsigned preview |
| --- | --- | --- |
| macOS Apple Silicon | Developer ID-signed and notarized `Tilawa.app` in a ZIP | Ad-hoc-signed `Tilawa.app` in a ZIP |
| Windows x64 | Signed MSIX | Self-contained ZIP containing `TilawaWindows.exe` |
| Linux x64 | Flatpak with the GNOME 51 runtime from Flathub | Flatpak with the same runtime |

For signed releases, configure the GitHub Actions secrets below. Keep the Windows certificate subject consistent across releases so Windows recognizes updates to the installed package.

| Platform | GitHub Actions secrets |
| --- | --- |
| Windows | `WINDOWS_CERTIFICATE_PFX` (base64-encoded trusted code-signing PFX), `WINDOWS_CERTIFICATE_PASSWORD` |
| macOS | `MACOS_CERTIFICATE_P12` (base64-encoded Developer ID Application identity), `MACOS_CERTIFICATE_PASSWORD`, `APPLE_ID`, `APPLE_APP_SPECIFIC_PASSWORD`, `APPLE_TEAM_ID` |
