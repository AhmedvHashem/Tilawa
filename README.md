<div align="center">

<img src="Tilawa/linuxApp/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg" width="96" height="96" alt="Tilawa app icon" />

# Tilawa · تلاوة

**A fast, calm, native Quran audio player for macOS, Windows, and Linux.**

[![macOS](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-macos.yml?event=pull_request&label=macOS)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-macos.yml)
[![Windows](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-windows.yml?event=pull_request&label=Windows)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-windows.yml)
[![Linux](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-linux.yml?event=pull_request&label=Linux)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-linux.yml)
[![Android](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-android.yml?event=pull_request&label=Android)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-android.yml)
[![iOS](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-ios.yml?event=pull_request&label=iOS)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-ios.yml)
![Kotlin Multiplatform 2.5.0](https://img.shields.io/badge/Kotlin_Multiplatform-2.5.0-7F52FF?logo=kotlin&logoColor=white)
![Mobile: iOS and Android coming soon](https://img.shields.io/badge/iOS_%26_Android-Coming_soon-6E7681)

[Website](https://ahmedvhashem.dev/Tilawa/) · [Overview](#overview) · [Download](#download) · [Screenshots](#screenshots) · [Listening Experience](#the-listening-experience) · [Architecture](docs/DEVELOPMENT.md#architecture) · [Roadmap](docs/PRODUCT.md#whats-next) · [Feedback](#feedback)

<br />

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-dark.png" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-light.png" />
  <img src="docs/images/macos-edition-queue-light.png" alt="Tilawa on macOS showing Saad Al-Ghamdi Murattal playing Al-Baqarah with Verse Sync and the queue open" width="100%" />
</picture>

<sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and the queue open. Screenshots adapt automatically to your Light or Dark theme.</sub>

</div>

---

## Overview

Tilawa is built for focused Quran listening and contemplation. Browse trusted reciters, choose a *riwāyah* and recitation style, and listen to complete surahs through a native player that stays with you as you move through your library—no accounts, no feeds, and no visual clutter.

---

## Download

Download Tilawa from the **[website](https://ahmedvhashem.dev/Tilawa/#download)** ([العربية](https://ahmedvhashem.dev/Tilawa/ar/#download)). It always offers the latest release, with install steps for each platform.

| Platform | Requirements | Download |
| --- | --- | --- |
| **macOS** | Apple Silicon · macOS 15 or later | [Download for Mac](https://ahmedvhashem.dev/Tilawa/#download-mac) |
| **Windows** | x64 · Windows 10 or 11 | [Download for Windows](https://ahmedvhashem.dev/Tilawa/#download-windows) |
| **Linux** | x64 · Ubuntu 26.04+, Debian 13+, Fedora 42+ | [Download `.deb` or `.rpm`](https://ahmedvhashem.dev/Tilawa/#download-linux) |
| **iOS & Android** | Coming soon | — |

Each app keeps itself up to date: Sparkle on macOS, the installer's own updates on Windows, and Tilawa's signed APT and DNF repositories on Linux. Release notes and earlier versions are on [GitHub Releases](https://github.com/AhmedvHashem/Tilawa/releases).

---

## The Listening Experience

- **Discover reciters effortlessly** — Start with curated featured reciters or search the full catalog in English, Arabic, or transliteration, with filters for *riwāyah*, recitation style, and **Verse Sync**.
- **Listen without interruption** — Stream complete surahs in a persistent player bar that follows you everywhere, arrange what plays next in the **queue**, and track the current ayah (`Āyah X of Y`) on recordings with verified timing.
- **Pick up right where you left off** — Resume unfinished recitations from the **Continue Listening** card and browse your day-grouped **History**.
- **Build your personal library** — Save favorite reciters and surahs in **Favorites**, and organize recitations into your own custom collections such as *Night Recitation* and *Ramadan Time*.
- **Calm, private, and tailored** — Your listening history and collections stay on your device. Choose Light, Dark, or System appearance and System, Green, or Gold accents.

[Product status and what's planned](docs/PRODUCT.md)

---

## Screenshots

Every desktop app is built natively for its operating system while sharing the same calm listening flow. Scroll each row sideways; screenshots follow your Light or Dark theme.

### macOS

<table>
  <tr>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-light.png" />
        <img src="docs/images/macos-edition-queue-light.png" alt="Tilawa on macOS playing Al-Baqarah by Saad Al-Ghamdi with Verse Sync and the queue open" width="640" />
      </picture>
      <br /><sub><strong>Reciter profile and queue</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-history-light.png" />
        <img src="docs/images/macos-history-light.png" alt="Tilawa on macOS showing Continue Listening and day-grouped listening history" width="640" />
      </picture>
      <br /><sub><strong>History</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-favorites-light.png" />
        <img src="docs/images/macos-favorites-light.png" alt="Tilawa on macOS showing favorite reciters and saved recitations" width="640" />
      </picture>
      <br /><sub><strong>Favorites</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-collection-light.png" />
        <img src="docs/images/macos-collection-light.png" alt="Tilawa on macOS showing the Night Recitation collection" width="640" />
      </picture>
      <br /><sub><strong>Collection</strong></sub>
    </td>
  </tr>
</table>

### Windows

<table>
  <tr>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-edition-queue-light.png" />
        <img src="docs/images/windows-edition-queue-light.png" alt="Tilawa on Windows playing Al-Baqarah by Saad Al-Ghamdi with Verse Sync and the queue open" width="640" />
      </picture>
      <br /><sub><strong>Reciter profile and queue</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-history-light.png" />
        <img src="docs/images/windows-history-light.png" alt="Tilawa on Windows showing Continue Listening and day-grouped listening history" width="640" />
      </picture>
      <br /><sub><strong>History</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-favorites-light.png" />
        <img src="docs/images/windows-favorites-light.png" alt="Tilawa on Windows showing favorite reciters and saved recitations" width="640" />
      </picture>
      <br /><sub><strong>Favorites</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-collection-light.png" />
        <img src="docs/images/windows-collection-light.png" alt="Tilawa on Windows showing the Night Recitation collection" width="640" />
      </picture>
      <br /><sub><strong>Collection</strong></sub>
    </td>
  </tr>
</table>

### Linux

<table>
  <tr>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-edition-queue-light.png" />
        <img src="docs/images/linux-edition-queue-light.png" alt="Tilawa on Linux playing Al-Baqarah by Saad Al-Ghamdi with Verse Sync and the queue open" width="640" />
      </picture>
      <br /><sub><strong>Reciter profile and queue</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-history-light.png" />
        <img src="docs/images/linux-history-light.png" alt="Tilawa on Linux showing Continue Listening and day-grouped listening history" width="640" />
      </picture>
      <br /><sub><strong>History</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-favorites-light.png" />
        <img src="docs/images/linux-favorites-light.png" alt="Tilawa on Linux showing favorite reciters and saved recitations" width="640" />
      </picture>
      <br /><sub><strong>Favorites</strong></sub>
    </td>
    <td align="center">
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-collection-light.png" />
        <img src="docs/images/linux-collection-light.png" alt="Tilawa on Linux showing the Night Recitation collection" width="640" />
      </picture>
      <br /><sub><strong>Collection</strong></sub>
    </td>
  </tr>
</table>

---

## Feedback

If something goes wrong, please include your Tilawa version, operating system, and what you were doing when it happened.

[Report a problem or suggest an improvement](https://github.com/AhmedvHashem/Tilawa/issues)

---

## Credits

- **Audio & Catalog:** Reciter catalog, continuous-surah audio streams, and ayah timing data are provided by [MP3Quran](https://www.mp3quran.net/).
- **Fonts:** [Amiri Quran](https://github.com/aliftype/amiri), [Scheherazade New](https://software.sil.org/scheherazade/), and [Noto Naskh Arabic](https://github.com/notofonts/arabic) under the [SIL Open Font License](Tilawa/linuxApp/fonts/OFL.txt).

---

## License

Tilawa is offered free of charge as sadaqah jariyah (صدقة جارية). Ahmed Hashem dedicates Tilawa’s original source code to Allah as a waqf under the **Waqf Digital Public License 1.0 draft, Khayri-Mulzim (Level 4)**.

You may modify and share the code for noncommercial purposes with attribution. Distributed forks must use the same license terms. Third-party content and dependencies retain their own terms.

The [authoritative Arabic draft dated 2026-08-31](https://waqftech.org/license/drafts/draft-2026-08-31) governs. Its SHA-256 is `00b0de3122d71c1f365e08525099e2fa1174e2dd6a7ed7de5ffbdf3a87cc1a95`. See [LICENSE](LICENSE) for the full text.

---

[Development](docs/DEVELOPMENT.md)
