<div align="center">

<img src="Tilawa/linuxApp/icons/hicolor/scalable/apps/com.hashem.Tilawa.svg" width="96" height="96" alt="Tilawa app icon" />

# Tilawa · تلاوة

**A fast, calm, native Quran audio player for macOS, Windows, and Linux.**

[![macOS](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-macos.yml?event=pull_request&label=macOS)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-macos.yml)
[![Windows](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-windows.yml?event=pull_request&label=Windows)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-windows.yml)
[![Linux](https://img.shields.io/github/actions/workflow/status/AhmedvHashem/Tilawa/ci-linux.yml?event=pull_request&label=Linux)](https://github.com/AhmedvHashem/Tilawa/actions/workflows/ci-linux.yml)
![Kotlin Multiplatform 2.4.10](https://img.shields.io/badge/Kotlin_Multiplatform-2.4.10-7F52FF?logo=kotlin&logoColor=white)
![Mobile: iOS and Android coming soon](https://img.shields.io/badge/iOS_%26_Android-Coming_soon-6E7681)

[Website](https://ahmedvhashem.dev/Tilawa/) · [Overview](#overview) · [Download](#download) · [Screenshots](#screenshots) · [Listening Experience](#the-listening-experience) · [Architecture](docs/DEVELOPMENT.md#architecture) · [Roadmap](docs/PRODUCT.md#whats-next) · [Feedback](#feedback)

<br />

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-dark.png" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-light.png" />
  <img src="docs/images/macos-edition-queue-light.png" alt="Tilawa on macOS showing Saad Al-Ghamdi Murattal playing Al-Baqarah with Verse Sync and the Now Playing queue open" width="100%" />
</picture>

<sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and the Now Playing queue open. Screenshots adapt automatically to your Light or Dark theme.</sub>

</div>

---

## Overview

Tilawa is built for focused Quran listening and contemplation. Browse trusted reciters, choose a *riwāyah* and recitation style, and listen to complete surahs through a native player that stays with you as you move through your library—no accounts, no feeds, and no visual clutter.

---

## Download

**v0.2.5** is the current desktop prerelease. [View release notes on GitHub](https://github.com/AhmedvHashem/Tilawa/releases/tag/v0.2.5)

| Platform | Status | Download |
| --- | --- | --- |
| **macOS** (Apple Silicon) | Desktop preview (`v0.2.5`) | [Download for Mac (`.zip`)](https://github.com/AhmedvHashem/Tilawa/releases/download/v0.2.5/Tilawa-v0.2.5-macos-arm64.zip) |
| **Windows** (x64) | Desktop preview (`v0.2.5`) | [Download for Windows (`Setup.exe`)](https://github.com/AhmedvHashem/Tilawa/releases/download/v0.2.5/Tilawa-v0.2.5-windows-x64-Setup.exe) |
| **Linux** (x64) | Desktop preview (`v0.2.5`) | [Ubuntu / Debian (`.deb`)](https://github.com/AhmedvHashem/Tilawa/releases/download/v0.2.5/Tilawa-v0.2.5-linux-x64.deb) · [Fedora / RHEL (`.rpm`)](https://github.com/AhmedvHashem/Tilawa/releases/download/v0.2.5/Tilawa-v0.2.5-linux-x64.rpm) |
| **iOS & Android** | *Coming soon* | — |

### Installation & updates

- **macOS:** Unzip the download, drag `Tilawa.app` to Applications, and open it. Because this preview is unsigned, macOS may ask you to approve it in **Privacy & Security** ([Apple's guide](https://support.apple.com/en-us/102445)). Future releases update in-app automatically.
- **Windows:** Run `Tilawa-v0.2.5-windows-x64-Setup.exe` to install Tilawa with Start Menu and Desktop shortcuts and automatic in-app delta updates. Because this preview is unsigned, Windows SmartScreen may ask you to choose **More info → Run anyway** on first install ([Smart App Control info](https://support.microsoft.com/en-us/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions)).
- **Linux (Ubuntu 26.04+ / Debian 13+ / Fedora 42+):** Open the `.deb` or `.rpm` file in your software center to install (or run `sudo apt install ./Tilawa-v0.2.5-linux-x64.deb` / `sudo dnf install ./Tilawa-v0.2.5-linux-x64.rpm`). Installing the package automatically registers Tilawa’s GPG-signed APT/DNF repository so your system Software Updater delivers future updates automatically.

---

## The Listening Experience

- **Discover reciters effortlessly** — Start with curated featured reciters or search the full catalog in English, Arabic, or transliteration, with filters for *riwāyah*, recitation style, and **Verse Sync**.
- **Listen without interruption** — Stream complete surahs in a persistent player bar that follows you everywhere, arrange what plays next in the **Now Playing** queue, and track the current ayah (`Āyah X of Y`) on recordings with verified timing.
- **Pick up right where you left off** — Resume unfinished recitations from the **Continue Listening** card and browse your day-grouped **History**.
- **Build your personal library** — Save favorite reciters and surahs in **Favorites**, and organize recitations into your own custom collections such as *Night Recitation* and *Ramadan Time*.
- **Calm, private, and tailored** — Your listening history and collections stay on your device. Choose Light, Dark, or System appearance and System, Green, or Gold accents.

[Product status and what's planned](docs/PRODUCT.md)

---

## Screenshots

Every desktop app is built natively for its operating system while sharing the same calm listening flow. Screenshots follow your GitHub theme automatically—expand **Preview alternate theme** below any platform to compare Light and Dark.

**Jump to platform:** [macOS](#macos) · [Windows](#windows) · [Linux](#linux)

### macOS

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Recording Edition &amp; Queue</strong><br />
      <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-light.png" />
        <img src="docs/images/macos-edition-queue-light.png" alt="Tilawa on macOS playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Listening History</strong><br />
      <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-history-light.png" />
        <img src="docs/images/macos-history-light.png" alt="Tilawa on macOS showing Continue Listening and day-grouped listening history" width="100%" />
      </picture>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>Favorites</strong><br />
      <sub>Pinned favorite reciters and saved recitations in one place.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-favorites-light.png" />
        <img src="docs/images/macos-favorites-light.png" alt="Tilawa on macOS showing favorite reciters and saved favorite recitations" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Night Recitation Collection</strong><br />
      <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-collection-light.png" />
        <img src="docs/images/macos-collection-light.png" alt="Tilawa on macOS showing the Night Recitation custom collection" width="100%" />
      </picture>
    </td>
  </tr>
</table>

<details>
  <summary>Preview alternate theme (Light / Dark)</summary>
  <br />
  <table>
    <tr>
      <td width="50%" align="center">
        <strong>Recording Edition &amp; Queue</strong><br />
        <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-edition-queue-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-edition-queue-dark.png" />
          <img src="docs/images/macos-edition-queue-dark.png" alt="Tilawa on macOS playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Listening History</strong><br />
        <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-history-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-history-dark.png" />
          <img src="docs/images/macos-history-dark.png" alt="Tilawa on macOS showing Continue Listening and day-grouped listening history (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
    <tr>
      <td width="50%" align="center">
        <strong>Favorites</strong><br />
        <sub>Pinned favorite reciters and saved recitations in one place.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-favorites-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-favorites-dark.png" />
          <img src="docs/images/macos-favorites-dark.png" alt="Tilawa on macOS showing favorite reciters and saved favorite recitations (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Night Recitation Collection</strong><br />
        <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/macos-collection-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/macos-collection-dark.png" />
          <img src="docs/images/macos-collection-dark.png" alt="Tilawa on macOS showing the Night Recitation custom collection (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
  </table>
</details>

### Windows

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Recording Edition &amp; Queue</strong><br />
      <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-edition-queue-light.png" />
        <img src="docs/images/windows-edition-queue-light.png" alt="Tilawa on Windows playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Listening History</strong><br />
      <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-history-light.png" />
        <img src="docs/images/windows-history-light.png" alt="Tilawa on Windows showing Continue Listening and day-grouped listening history" width="100%" />
      </picture>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>Favorites</strong><br />
      <sub>Pinned favorite reciters and saved recitations in one place.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-favorites-light.png" />
        <img src="docs/images/windows-favorites-light.png" alt="Tilawa on Windows showing favorite reciters and saved favorite recitations" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Night Recitation Collection</strong><br />
      <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-collection-light.png" />
        <img src="docs/images/windows-collection-light.png" alt="Tilawa on Windows showing the Night Recitation custom collection" width="100%" />
      </picture>
    </td>
  </tr>
</table>

<details>
  <summary>Preview alternate theme (Light / Dark)</summary>
  <br />
  <table>
    <tr>
      <td width="50%" align="center">
        <strong>Recording Edition &amp; Queue</strong><br />
        <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-edition-queue-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-edition-queue-dark.png" />
          <img src="docs/images/windows-edition-queue-dark.png" alt="Tilawa on Windows playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Listening History</strong><br />
        <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-history-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-history-dark.png" />
          <img src="docs/images/windows-history-dark.png" alt="Tilawa on Windows showing Continue Listening and day-grouped listening history (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
    <tr>
      <td width="50%" align="center">
        <strong>Favorites</strong><br />
        <sub>Pinned favorite reciters and saved recitations in one place.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-favorites-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-favorites-dark.png" />
          <img src="docs/images/windows-favorites-dark.png" alt="Tilawa on Windows showing favorite reciters and saved favorite recitations (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Night Recitation Collection</strong><br />
        <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-collection-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/windows-collection-dark.png" />
          <img src="docs/images/windows-collection-dark.png" alt="Tilawa on Windows showing the Night Recitation custom collection (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
  </table>
</details>

### Linux

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Recording Edition &amp; Queue</strong><br />
      <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-edition-queue-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-edition-queue-light.png" />
        <img src="docs/images/linux-edition-queue-light.png" alt="Tilawa on Linux playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Listening History</strong><br />
      <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-history-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-history-light.png" />
        <img src="docs/images/linux-history-light.png" alt="Tilawa on Linux showing Continue Listening and day-grouped listening history" width="100%" />
      </picture>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>Favorites</strong><br />
      <sub>Pinned favorite reciters and saved recitations in one place.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-favorites-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-favorites-light.png" />
        <img src="docs/images/linux-favorites-light.png" alt="Tilawa on Linux showing favorite reciters and saved favorite recitations" width="100%" />
      </picture>
    </td>
    <td width="50%" align="center">
      <strong>Night Recitation Collection</strong><br />
      <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
      <br /><br />
      <picture>
        <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-collection-dark.png" />
        <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-collection-light.png" />
        <img src="docs/images/linux-collection-light.png" alt="Tilawa on Linux showing the Night Recitation custom collection" width="100%" />
      </picture>
    </td>
  </tr>
</table>

<details>
  <summary>Preview alternate theme (Light / Dark)</summary>
  <br />
  <table>
    <tr>
      <td width="50%" align="center">
        <strong>Recording Edition &amp; Queue</strong><br />
        <sub>Saad Al-Ghamdi (Murattal · Ḥafṣ) playing Al-Baqarah with Verse Sync and Up Next open.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-edition-queue-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-edition-queue-dark.png" />
          <img src="docs/images/linux-edition-queue-dark.png" alt="Tilawa on Linux playing Al-Baqarah by Saad Al-Ghamdi Murattal with the Now Playing queue open (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Listening History</strong><br />
        <sub>Continue Listening card at the top, followed by day-grouped sessions and heard progress.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-history-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-history-dark.png" />
          <img src="docs/images/linux-history-dark.png" alt="Tilawa on Linux showing Continue Listening and day-grouped listening history (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
    <tr>
      <td width="50%" align="center">
        <strong>Favorites</strong><br />
        <sub>Pinned favorite reciters and saved recitations in one place.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-favorites-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-favorites-dark.png" />
          <img src="docs/images/linux-favorites-dark.png" alt="Tilawa on Linux showing favorite reciters and saved favorite recitations (alternate theme)" width="100%" />
        </picture>
      </td>
      <td width="50%" align="center">
        <strong>Night Recitation Collection</strong><br />
        <sub>Personal collections like Night Recitation and Ramadan Time with manual reordering.</sub>
        <br /><br />
        <picture>
          <source media="(prefers-color-scheme: dark)" srcset="docs/images/linux-collection-light.png" />
          <source media="(prefers-color-scheme: light)" srcset="docs/images/linux-collection-dark.png" />
          <img src="docs/images/linux-collection-dark.png" alt="Tilawa on Linux showing the Night Recitation custom collection (alternate theme)" width="100%" />
        </picture>
      </td>
    </tr>
  </table>
</details>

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
