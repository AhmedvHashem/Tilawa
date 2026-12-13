# Import a YouTube recording as M4A

Design proposal · 13 December 2026

A listener pastes one video link, saves the original AAC-LC audio as an M4A file on this device, and can play it again with no connection, even if the original video disappears. The file belongs to the listener’s library. Removing it from a playlist or uninstalling the import tools leaves it intact.

The [roadmap](../.ai/ROADMAP.md#youtube-to-m4a-import) places this feature immediately after P9 file downloads. Version 1 remains streaming-only.

## What the listener sees

1. **Library → Imports.** Pin Imports below Favorites and above personal collections. Keep the existing + for New Collection. Show a count of saved recordings in the sidebar and their total size on the page. With no recordings, offer **Import from YouTube…**. Also expose it in the File menu so the listener can start from any page.
2. **Paste a video link.** The sheet needs only a link. Leave Title empty to use the video title, or supply a private name. Reciter and Also add to are optional. The latter offers Favorites and existing collections, defaulting to None. The sheet names M4A and the local destination. Pasting and editing stay on device.
3. **First use only.** Continue shows the one-time installation size separately from storage for recordings. **Install & Import** installs the tools and starts this job. Back preserves the fields. Later imports go straight from the sheet to **Import M4A**. Neither opening the sheet nor installing tools by itself sends a video link.
4. **Keep listening.** Dismiss the sheet and put a single job above the saved list. Show Installing tools, Downloading, then Checking audio. Use real progress where known and an indeterminate indicator otherwise. Cancel stops the job and clears partial files. Keep Imports reachable while browsing. Closing the window follows the app’s normal background lifecycle. Quitting interrupts the job.
5. **Listen offline.** Insert the finished track at the top of Imports. Show the title, optional reciter, actual file size, duration, heart and menu. Keep the current track and queue untouched until the listener presses Play or chooses a queue action. A first import leaves the player idle.

## Library behavior

- The player shows the saved title and reciter, or “Imported recording” when the reciter is blank. Use a plain scrubber and normal system controls. An upload can contain an excerpt or several surahs. Never infer a chapter, reciter identity, riwayah, timing, calligraphy or āyah lens from a title.
- One file can appear in Imports, Favorites, multiple collections and History. Add to Favorites at the top and append to a personal collection. Mixed queues retain the listener’s order. Resolve local tracks before any catalog lookup. When offline, skip unavailable streams with a visible explanation and keep playable files available.
- A row offers Play Next, Add to Queue, Add to Collection, Edit Details and Show in Imports where applicable. Search uses title and reciter. History starts on actual playback. Resume uses the last safe position for the same file revision. Renaming a recording preserves that position.
- **Remove from Collection** only removes membership. **Delete from Library…** is available in Imports. Confirm the file name, disk space to be freed and affected references. Stop a deleted current track without auto-advancing. Remove the file, its queue entries, memberships and session. If deletion fails, keep the record and offer Retry.
- In Settings → Storage, separate Recordings from Import tools. Removing tools leaves every M4A file playable. Never evict personal recordings as cache. Do not send links, titles, local paths, video IDs or helper output to diagnostics.

## Recovery

| Situation | Response |
|---|---|
| Invalid link, channel or playlist only | Keep the sheet open. Ask for a single video. A watch link with a playlist imports only its video. A timestamp still imports the full recording. |
| Same video, different share link | Compare the canonical video ID locally before installation or transfer. Show Recording opens the existing item. Do not overwrite edits or create another copy. |
| No matching audio stream | Show “This video has no compatible M4A audio. Try another video.” Do not transcode, rename another format or add a library entry. |
| Device lacks an AAC decoder | Explain how to enable media support for this installation. Keep any existing recording intact. |
| Setup, network or file validation fails | Keep title, reciter and destination for Retry or Dismiss. On restart, mark unfinished work Interrupted. Retry is explicit and may restart the transfer. |
| Space runs out | Clean up partial output. Explain the shortfall when known and offer Retry. Never remove saved recordings to make room. |
| Private, unavailable or ongoing live video | Explain that the video cannot be imported. Offer another link. No credentials, browser cookies or sign-in in this design. |
| Destination collection deleted during transfer | Keep the M4A file in Imports. Explain that it could not be added to the collection. |
| Saved file missing or damaged | Keep the entry visible as Unavailable. Offer Reimport or Remove. A replacement with changed bytes resets resume. |

## Implementation boundaries

**Shared Kotlin.** Extend the [library model](../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/domain/model/LibraryModels.kt) with an imported recording keyed by a local UUID. Store the source video ID, relative file name, display fields, duration, byte count, checksum and import date. Reconstruct the source link from the ID, discarding share parameters. Store one reference per membership or session. Existing edition and chapter identities remain valid. Catalog download records require a specific edition and chapter, so imports need their own identity.

**Persistence.** Read existing sessions and collections as catalog entries. Validate and back up both documents before upgrading. Preserve Favorites, manual order and resume offsets. A failed migration must leave the originals recoverable. Guard against older builds overwriting mixed data. Use a recoverable pending operation for changes spanning several documents and the file system.

**Native host.** Accept HTTPS links on recognized YouTube hosts, reconstruct a single canonical video URL, and invoke a pinned helper with separate arguments and a private staging directory. Disable ambient configuration and playlists. Use [yt-dlp format selection](https://github.com/yt-dlp/yt-dlp#format-selection) with a [supported JavaScript runtime](https://github.com/yt-dlp/yt-dlp/wiki/EJS) on desktop. Select a single audio-only M4A stream with AAC-LC (mp4a.40.2), mono or stereo at 44.1 or 48 kHz. Download it directly without extraction post-processing, merging or re-encoding. Do not fall back to arbitrary audio formats.

**Before saving.** Inspect the actual container and audio profile. A file extension alone cannot establish compatibility. Require a complete, unencrypted, audio-only MPEG-4 file with a positive finite duration. Decode a sample, seek into the recording and decode again using the target player stack without disturbing current playback. On failure, remove staged data and preserve any existing copy. On success, atomically move the validated file to persistent storage under its UUID with the `.m4a` extension, then commit the library entry. Recover or clean up interrupted operations on launch.

**Size and distribution.** The macOS estimate of 39 MB covers yt-dlp and QuickJS-NG. Direct downloads skip transcoding, so the importer does not bundle FFmpeg or FFprobe. Measure the signed package, installed tools and peak temporary storage before release. Prefer an optional, signed and verified component for direct desktop builds where allowed. The system playback decoder must remain available after removing these tools.

[YouTube’s terms](https://www.youtube.com/static?template=terms) restrict downloading. Verify authorization for this import path before distribution. A permission reminder in the sheet does not establish that authorization. [App Store rules 5.2.3 and 2.5.2](https://developer.apple.com/app-store/review/guidelines/) also affect source authorization and installing executable components. Treat each distribution channel separately.

## Platform and acceptance checks

| Target | Proposed native experience | Evidence needed |
|---|---|---|
| macOS | Sidebar, sheet, persistent player and File menu | Import on a clean direct install, relaunch offline, seek and resume with media keys. |
| Windows | Navigation pane, native dialog and inline progress | Test packaged and direct builds. Check Windows N with and without the Media Feature Pack. |
| Linux | Library sidebar, Adwaita dialog and boxed rows | Require a GStreamer MP4 demuxer and AAC-LC decoder in clean Debian, RPM and Flatpak installs. Verify offline seeking and MPRIS. |
| Android | Library destination and compact import sheet | Verify AAC-LC playback and seeking on supported devices. Verify interrupted work, lock-screen playback and restart. |
| iOS | Library screen and native sheet | Verify a permitted import path and AAC-LC playback on iPhone and iPad. Verify interruption, storage and lock-screen playback. |

Playback and seeking passed on macOS, Windows 11 Pro and Ubuntu with a five-second stereo AAC-LC sample at 44.1 kHz. The tested Flatpak decoded it. Full imports, clean installations and mobile playback remain unverified. Test long recordings and real source files, including fragmented M4A, as well as files with a misleading extension or an unsupported codec. Before shipping, exercise duplicate URLs, cancellation at each stage, disk full, failed migration, replacement, deletion and mixed queues. Test keyboard focus return, screen-reader announcements at stage changes, high contrast and larger text. Localize in English and Arabic. Mirror navigation and labels in Arabic while preserving link and transport direction. Keep user-entered names verbatim.
