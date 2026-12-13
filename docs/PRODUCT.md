# Tilawa product status

Tilawa is a Quran audio player for listeners who want to find a reciter, choose a riwāyah and recording style, and listen to a complete surah. The first release focuses on streaming and a personal listening library on each device.

## Availability

| Platform | Current status |
| --- | --- |
| macOS | Desktop preview available for Apple Silicon Macs. The Mac app is the reference for the listening experience. |
| Windows | Desktop preview available for x64 PCs as a portable download. |
| Linux | Desktop preview available for x64 systems as a Flatpak. |
| iOS and Android | Coming soon. |

[Desktop preview release notes](https://github.com/AhmedvHashem/Tilawa/releases/tag/v0.1.0) · [Download and installation](../README.md#download)

## What you can do in the desktop preview

- **Find a recitation.** Browse featured reciters or search the MP3Quran catalog by name. Choose a recording by riwāyah and style, then pick a surah.
- **Keep listening as you browse.** The player stays visible while you move around the app. You can add surahs to the queue, change their order, or play an entire edition.
- **Follow the current ayah.** When a surah has valid timing, you can see the current ayah and seek to another one. The regular seek bar is always available.
- **Pick up where you left off.** Continue listening from the last saved position. Keep reciters and recitations in Favorites and organize recitations into your own collections.
- **Set your appearance.** Choose Light, Dark, or System and pick an accent color.

Listening history, favorites, and collections are stored on your device. You can start listening without creating an account. Builds that offer crash reporting ask for consent and exclude listening and search activity from reports.

## What's next

The priorities for version 1 are dependable playback and resume, recovery when a stream fails, accessible controls, and the same core listening features on all five platforms. The iOS and Android apps will use the navigation and media controls familiar to users of each platform.

After v1, the first candidates are a way to stop after the current surah, a sleep timer and repeat controls. Offline listening could come first if unreliable connections frequently interrupt playback. An optional reader and ayah bookmarks are longer-term possibilities. See the [roadmap](../.ai/ROADMAP.md) for priorities and open questions.

For the full feature definitions and acceptance criteria, see the [product specification](../.ai/PRODUCT.md). To report a problem with the preview, use [GitHub Issues](https://github.com/AhmedvHashem/Tilawa/issues).
