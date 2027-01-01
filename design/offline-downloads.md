# P9 · Offline listening on all five platforms

Proposal of 14 December 2026, built on all five platforms by 28 December · [Roadmap](../.ai/ROADMAP.md#p9-offline-listening) · [Architecture](../.ai/TECH.md) · [Existing macOS concept](macOS/Downloads.dc.html)

**Download one continuous surah from the exact recording the listener chose.** Keep the original audio once per recording revision and surah. Let every library surface use it. Make a whole recording or collection a batch of those same requests. A listener should be able to close Tilawa, turn off networking, reopen Downloads and play, seek and resume without loading the catalog.

The owner took P9 ahead of P11 and T8. This design covers deliberate, private downloads on this device. Public export, imports, automatic caching of streams, sync, a reader and timing downloads are separate decisions.

## Naming and identity

The likely [Itqan preparation guide](https://community.itqan.dev/d/129) and [Raqim discussion](https://community.itqan.dev/d/1007) concern preparing audio for publication. The [discussion of recording identity](https://community.itqan.dev/d/664) explains why the reciter alone is ambiguous. [Marqoom v0.2, File tags](https://marqoom-specs.com/docs/audio/file-names) explicitly removes the v0.1 filename rule. Keep known metadata in Tilawa. Preserve source bytes and tags. If export comes later, consider writing verified Marqoom tags to an export copy only.

- Logical key for all requests, lookups and removals = provider + edition ID + recording revision + surah number (1–114). Check reciter, riwayah and style against the selected identity. Use the actual available surah list. Never infer coverage from the highest number.
- Proposed relative file layout for file-backed adapters, with placeholders shown below. Use an allowlisted provider directory, decimal edition ID, full lowercase SHA-256 of the UTF-8 revision and three ASCII digits for the surah. Keep the root native and private. Validate containment. Never interpolate a display name, remote path or raw revision into a directory.

      audio/v1/mp3quran.net/101/<revision-hash>/002.mp3
      audio/v1/mp3quran.net/101/<revision-hash>/002.<attempt-id>.part

- The revision hash makes the current URL-derived revision safe for paths. A separate SHA-256 of the audio detects changed bytes. Neither the server folder nor an ETag proves the recording master is immutable. Keep the original requested identity across redirects. Store validators separately for transfer recovery. If bytes change under the same key, invalidate saved offsets and timing tied to the old bytes. Keep the history entry. Never silently substitute another edition.
- A saved older revision remains playable from Downloads with its saved labels. Mark it as an earlier version when known. Offer a new download explicitly. Do not mark the new edition revision as saved or discard the old copy automatically.
- On Android, use the same logical key as the Media3 content ID and cache key. Media3 owns the physical spans. Do not export a second MP3 or assume a cache filename is a playable path.

## Listener experience

**Example journey.** Open a reciter, choose a recording tab, download Al-Baqarah, then open the collection that contains it. The collection already shows it as downloaded. Downloading that collection transfers only missing tracks. Removing the collection leaves the saved audio available.

| Surface | Interaction |
| --- | --- |
| Surah row and player overflow | Download immediately on an allowed connection. Show a compact progress ring, then a downloaded check. A tap on progress opens transfer actions. A tap on the check offers removal. Keep row tap for playback and leave the player bar uncluttered. |
| Recording page | Enable the existing Download action beside Start. Preview the active recording, reciter, riwayah, style, available count, already saved count and known size. For a partial set show “Download remaining (12)”. |
| Reciter card | Open a recording picker when multiple editions exist. With one edition go straight to the batch preview. Never download every edition implicitly. |
| Collection | Freeze membership on confirmation. Show missing, saved and unavailable counts. Deduplicate across active batches. Changes later do not auto-download or delete files. Cancel only work no other request needs. |
| Library → Downloads | Put active and failed transfers first, then saved recordings grouped by reciter and edition. Show counts and bytes, expand to playable surahs in Quran order. Play downloaded tracks only from this screen. Keep failures actionable alongside successful items. |
| Settings → Downloads | Show actual usage, partial bytes, free space, optional limit, network policy and Manage downloads. Lowering the limit pauses new work. Never silently evict saved audio. |

### Compact layout example

    Downloads                                  Manage
    428 MB used                         Storage settings

    In progress
    Al-Baqarah                  18 of 42 MB    Pause
    [████████░░░░░░░░░░░]
    Al-Kahf                     Waiting for Wi-Fi

    Saved
    Reciter · Riwayah · Style                  7 surahs
      001   Al-Fatihah                       ✓     ⋯
      003   Ali 'Imran                       ✓     ⋯

Illustrative values only. Hide the total and use indeterminate progress when unknown. Avoid probing all 114 files to fill a preview. For batches show “7 of 12 saved · 1 failed” and Retry failed. An empty library offers Browse reciters. Offline with no saved items, explain that a connection is needed to download. Keep saved items accessible if catalog refresh fails.

| State | English / Arabic | Action |
| --- | --- | --- |
| Available | Download / تنزيل | Start |
| Pending | Queued / في الانتظار | Cancel |
| Network restricted | Waiting for Wi-Fi / بانتظار شبكة واي فاي | Allow once or cancel |
| Transferring | Downloading / جارٍ التنزيل | Pause or cancel |
| Paused | Paused / متوقف مؤقتًا | Resume or cancel |
| Checking | Verifying / جارٍ التحقق | Cancel |
| Ready | Downloaded / تم التنزيل | Play or remove download |
| Failed | Download failed / تعذّر التنزيل | Explain and retry |
| Storage blocked | Not enough space / المساحة غير كافية | Manage storage or cancel |

Use the platform's actual network wording for metered limits. Proposed mobile default is Wi-Fi only with an explicit one-time cellular override. Desktop follows system metering where available. Confirm bulk removal with count and reclaimable bytes. Explain that removal affects all lists on this device, preserves history and collections, and frees playing files after playback releases them. Cancel discards unfinished data. Pause retains reusable data where supported.

Keep streaming uninterrupted when a download completes. Resolve again on the next play. In a mixed queue offline, stop at the first missing track with Retry and Skip, preserving order and position. Never switch reciters. Offer “Play downloaded” for a filtered queue before starting. A missing local file online may fall back to the same verified selection under existing streaming preferences. Explain the fallback and offer repair.

Use native menus, focus order, large text, reduced motion and non-color status indicators. Announce meaningful transitions once, not each percentage. Include surah and edition in accessible action names. Mirror layout for Arabic, localize plurals and byte units, and preserve numeric direction. Keep the last row above the persistent player.

## Engineering plan

### 1. Extend the shared Kotlin core

Build on [DownloadStore](../Tilawa/shared/src/com/hashem/tilawa/data/DownloadStore.kt), [QuranLibrary](../Tilawa/shared/src/com/hashem/tilawa/QuranLibrary.kt), [models](../Tilawa/shared/src/com/hashem/tilawa/domain/model/QuranModels.kt) and [repository](../Tilawa/shared/src/com/hashem/tilawa/data/QuranRepositoryImpl.kt). Existing local-first resolution checks metadata. Its lookup omits revision, reconciliation fails every in-flight record, and starting work overwrites the record. Fix these before connecting native transfers.

- Separate saved assets from transfer attempts. Persist a versioned manifest in downloads.json with a single serialized writer, atomic snapshots and batched updates. Keep progress in memory, refresh visible rows at most four times per second and persist transitions or coarse checkpoints only. Benchmark a large library before introducing a database.
- Save the exact key, recording identity, bilingual recording snapshot, native locator kind and relative path or cache key, byte count, digest, optional duration, source attribution and completion time. Use bundled chapter labels offline. Keep transfer ID, attempt generation, native task ID, batch references, requested state, validators, partial bytes and retry reason separately. Ignore late callbacks after cancel, retry or remove.
- Migrate legacy records using identity.revision only when present and validate the locator under the expected root. Preserve unrecognized data for recovery. Never delete files because a manifest failed to parse. Add round-trip fixtures across Swift Export and generated .NET bindings.
- Expose bridge-friendly operations to enqueue a selection, list snapshots, pause, resume, cancel, remove, report native events and resolve a playback source. Pass revision through queue, history and catalog callers. Keep an explicit remote source for transfer requests to avoid downloading from a stale local reference.
- Return a typed source to native players. Resolve native file URLs at runtime, including spaces and Unicode. Use the same selection for duration probes, queue advance and system controls. Build Downloads and its queue from saved snapshots without a successful network catalog request.

### 2. Transfer, validate and recover

1. Confirm provider terms for offline use and retain required attribution. Deduplicate by key before scheduling. Start with two simultaneous transfers per device where controllable, lower priority during playback buffering and let system schedulers enforce their own limits.
2. Reserve expected remaining bytes against free space and the optional budget, counting existing data once. For unknown lengths check as bytes arrive, maintain a safety margin and handle disk-full writes. Where the OS owns temporary storage, recheck before committing and surface any overshoot. Include partials and pending deletions in usage. Report per-reciter totals.
3. Stream to staging with bounded memory. For manual resume, use a strong ETag with Range and If-Range. Append only on a matching 206 and correct Content-Range start and total. Restart safely on 200, inconsistent validators or invalid ranges. Without a reliable validator restart the item. Honor Retry-After, use bounded backoff for transient failures and surface permanent errors. See [HTTP semantics](https://www.rfc-editor.org/rfc/rfc9110#section-13.1.5).
4. Check successful transfer, nonzero size, expected length when known, audio decodability and SHA-256. Compare an authoritative digest if available. A locally computed digest establishes a baseline for subsequent corruption checks. Reject HTML error bodies and incomplete transfers. Hash while streaming where possible, otherwise read once off the UI thread.
5. Persist a pending commit, atomically promote on the same volume, then mark ready. For Media3 validate complete cache coverage and read through the cache offline before marking ready. Preserve the last good asset during replacement. Recover interrupted commits on restart.
6. Reattach native jobs before reconciling. Check existence and size cheaply, rehash changed or suspect assets off-thread and schedule bounded background integrity checks. Never hash the entire library on launch. Offer repair for missing or corrupt audio. Clean up only confirmed app-owned orphan attempts after checking active tasks and pending commits.
7. Keep playback and transfer diagnostics free of reciter names, track identifiers, URLs, local paths and listening activity. Exclude replaceable audio from backups. Never place deliberate downloads in an evictable temporary directory.

**Provider check.** On 14 December 2026 a one-byte range request to [the test recording](https://server6.mp3quran.net/akdr/001.mp3) redirected to the CDN and returned 206, bytes 0–0 of 375643 and an ETag. Test other hosts and changed responses before relying on resume. This sample establishes no catalog-wide guarantee.

### 3. Native implementations

| Platform | Transfer, storage and playback | Design |
| --- | --- | --- |
| Android | [Media3 DownloadService and DownloadManager](https://developer.android.com/media/media3/exoplayer/downloading-media), persistent private non-evicting download cache, ExoPlayer cache-only playback for saved items. Reattach via the download index. Verify custom key propagation and deletion by key. | Compose Library destination, bottom sheet for batches, adaptive list/detail on wide screens, system progress notification. |
| iOS | [Background URLSession](https://developer.apple.com/documentation/foundation/downloading-files-in-the-background), stable session ID, move temporary results promptly into Application Support staging, restore callbacks and use AVPlayer file URLs. Test system termination and user force-quit separately. | SwiftUI Library navigation, confirmation sheet, swipe actions with menu equivalents. |
| macOS | Share the Apple transfer and validation code. Use Application Support and AVPlayer. Verify relaunch and explicit Quit behavior in the packaged app. | Sidebar destination, toolbar management, keyboard and contextual actions. Follow existing surah rows and floating player insets. |
| Windows | Share a streaming .NET HttpClient worker with Linux. Use local app data and MediaPlayer local sources. Persist on quit and resume on reopen for both Velopack and MSIX. Evaluate OS background transfer only if completion after quit becomes required. | WinUI NavigationView, progress controls, InfoBar for actionable failures and confirmation dialog for bulk removal. |
| Linux | Same .NET worker, XDG data directory and GStreamer file URIs. Respect existing GNOME close behavior, resume after process exit on next launch. Check sandbox paths. | GTK/libadwaita navigation, action rows, accessible menus and inline status. |

Treat mobile background scheduling as best effort. Never promise a transfer will finish after force-quit. Show paused or waiting states truthfully. No extra desktop daemon.

## Delivery and acceptance

1. **Prove the two storage models.** Use one short and one long surah. Prototype the macOS file path and Android cache path, verify local seek after a cold offline launch and measure storage. Confirm the provider's offline-use terms. Review compact and desktop English/Arabic designs before expanding.
2. **Deliver single-surah downloads everywhere.** Implement the shared manifest, migration, typed playback resolution, retry, removal, basic Downloads list and budget enforcement. Bring up Apple and .NET workers and the Android service. Gate public controls on native readiness.
3. **Add batches and management.** Enable the recording, card and collection actions, partial completion, storage settings, network preferences, batch cancellation and accessible progress. Test overlapping collections and a recording with missing surahs.
4. **Release only after the installed-app journey passes on all five.** Use the [setup runners](../setup/SETUP.md), including core and interop smoke checks, desktop captures and physical mobile background tests. Record results in the parity log.

| Test | Pass condition |
| --- | --- |
| Two editions, two revisions, same surah | Correct recording every time. Renaming or switching language never changes a path. A stale seek never transfers to changed audio. |
| Download twice through different surfaces | One transfer, one saved asset, one usage charge. Canceling one batch preserves the other. |
| Cold launch with network blocked and catalog unavailable | Browse, play, seek, advance and resume saved audio with zero required network calls, including duration lookup. |
| Interrupt during transfer, verification, promotion and deletion | Reattach or recover once. No duplicate, false ready state, orphan playback or loss of a good prior copy. |
| Simulate changed ETag, ignored range, HTML response, truncation, corruption and disk full | No corrupt item becomes playable. Retry or Manage storage restores progress. |
| Large library and 114-surah batch | Measure startup, first audio, memory, network requests and manifest writes against streaming baseline. No full-library launch hash, per-progress disk writes or eager 114 size probes. Reconcile totals with actual stored audio bytes. |
| Accessibility and privacy | Verify English and Arabic, keyboard, screen readers, large text, contrast and player clearance. Inspect diagnostics for recording data. |

## macOS as built (27 December 2026)

Decisions made while building the Mac version. The other four apps should follow them unless their platform says otherwise.

- **One saved copy per provider, edition and surah.** The revision stays in the record and the path. A copy of an earlier revision keeps playing from Downloads under “Earlier version”. Download New Version writes into the new revision's folder and deletes the old file only after the new one passes its checks.
- **Transfers.** Two at a time, written to `.part` files with their attempts in `transfers.json`. A part continues only with a strong ETag, `Range` and `If-Range`, and only on a matching 206. A dropped connection retries after 1, 4 and 16 seconds, then shows “Download failed · The connection was lost.” Space is reserved against the limit and free space less a 200 MB margin. A size the server leaves out is checked as the bytes arrive.
- **Network wording on the Mac.** A Mac has no mobile data, so the setting reads “Download on metered networks” and covers Personal Hotspot and Low Data Mode. Waiting rows read “Waiting for an unmetered network” with Allow Once, or “Waiting for a connection”.
- **A queue that reaches an unsaved surah offline stops there.** The band takes the lens's place in the player bar and offers Retry, Skip and Play Downloaded, which keeps the saved surahs in their order. Nothing advances by itself.
- **One transfer per surah, with no owner.** A surah two batches asked for is one transfer, so cancelling either batch cancels it. The specification keeps work another request needs. That would mean storing each transfer's requesters on every platform, and asking again brings the surah back.
- **Imports are not downloads.** A collection's download button counts only catalog surahs and hides when there are none.

## The other four apps as built (28 December 2026)

Windows, Linux, Android and iOS follow the Mac decisions above. Differences:

- **Windows and Linux** share the transfer engine in `Tilawa/desktopShared/Downloads.cs`. Their wording says “this PC” and “this computer”, and the network setting reads “Download on metered networks”.
- **Android and iOS** say “Download on mobile data” and “Waiting for Wi-Fi”, with Allow Once. Android shows transfers in a notification. iOS keeps a transfer running across backgrounding.
- **Manifest.** `downloads.json` holds the records and is rewritten when one changes. A surah's timing is about three quarters of what is stored for it and never changes, so each is a file of its own under `timing/`, named after the audio's SHA-256. Records whose audio is gone leave in one write at launch.
- **Lengths.** A saved surah's row reads its length from the saved file, with no connection.
- **Play Downloaded** continues from the first saved surah after the one that stopped, or from the first saved surah when none follows, on every platform.
- **Android** defers removing a copy that is playing until the player moves on.

After the UI audit, on all five platforms:

- **A download stopped by space** offers the Storage settings instead of Try Again. Raising the limit restarts it.
- **A reciter's card menu** has Download, with a recording picker when there are several recordings.
- **Row buttons are spoken with their surah, reciter and recording** wherever a list can hold one surah twice, for example “Resume, Al-Baqarah, Saad Al-Ghamdi, Ḥafṣ · Murattal”.
- **Keyboard focus stays in its row** on Windows and Linux when a transfer changes the list.
- **Android's notification** counts the surahs that are moving, and its Cancel stops only those. Paused and failed ones stay.
- **Earlier versions** are a group of their own, so Play and Remove act on one version.
- **Sheets and dialogs scroll** at large text sizes.
- **Limits are decimal gigabytes.** On macOS and iOS a saved limit that is not one of the choices stays visible in the picker.
- **Failures** use the app's own wording, never the system's error text.
- **On an iPad**, Downloads is in the sidebar under Library, with a count.

After the third code review, on every platform the point applies to:

- **A surah is saved once its record is written.** If the disk refuses the record, the new file goes, an earlier copy stays, and Retry fetches it again.
- **A running download stops when the network becomes metered**, unless that surah was allowed once. It keeps what has arrived. On iOS the system holds the transfer, and only turning the setting off starts it again.
- **A part never continues under another version.** It is dropped and the transfer starts again.
