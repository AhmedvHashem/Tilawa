# Quran Audio Sources & Ultimate Listening Experience for Tilawa

Research snapshot, 29 November 2026. Reference documents: [Product definition](../PRODUCT.md) · [Platform stack](../TECH.md).

---

## Part 1: Current Audio Source & Extensive Alternatives Comparison

### Where Tilawa Stands Today (`MP3Quran.net` API v3)

Tilawa currently uses https://www.mp3quran.net/api/v3 in [Mp3QuranApi.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/remote/Mp3QuranApi.kt) and [QuranRepositoryImpl.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/QuranRepositoryImpl.kt). While it fits v1’s zero-backend policy and gives ~242 reciters across ~18 *riwāyāt* with continuous surah MP3s, four provider limitations directly affect the codebase today:

1. **Zero duration, bitrate, or byte-size metadata:** [SurahRow.swift](../../Tilawa/macosApp/Sources/TilawaMac/Features/Library/SurahRow.swift) (`SurahLengths`) must probe every remote MP3 over HTTP via `AVURLAsset` as rows scroll into view, and VBR uploads drift by up to ~17s ([TECH.md](../TECH.md)).
2. **No immutable revision or checksum binding:** Timing is matched heuristically by `editionId` + `folder_url` ([QuranRepositoryImpl.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/QuranRepositoryImpl.kt)). If a server replaces `002.mp3` in place, ayah seek markers silently drift ([TECH.md](../TECH.md)).
3. **Sparse Verse Sync & Hafs-only validation:** Only a fraction of the 242 reciters appear in `ayat_timing/reads`, and word-level timing is absent.
4. **Unstructured edition strings & uneven audio mastering:** Separating *riwāyah* from recitation style requires regex cleanup in [QuranRepositoryImpl.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/QuranRepositoryImpl.kt), and recordings mix 32–64 kbps live captures with 128–192 kbps studio masters without loudness metadata.

---

### Comprehensive Comparison of Quran Audio Sources

> **Key architectural filter:** Per [PRODUCT.md](../PRODUCT.md), Tilawa **only plays continuous full-surah audio files** and explicitly rejects per-ayah file chaining. Sources offering *only* split per-ayah files are included below for completeness, with their compatibility noted.

| Provider / Ecosystem | Audio Structure | Catalog & *Riwāyāt* | Timing / Verse Sync | Duration, Size & Checksum Metadata | Audio Quality & Formats | Auth & Backend Requirement | License / App Terms | Fit for Tilawa |
|---|---|---|---|---|---|---|---|---|
| **MP3Quran.net API v3** *(Current)*<br>https://www.mp3quran.net/api/v3 | **Continuous Surah** (`001.mp3`–`114.mp3`) | **~242 reciters**, 300+ editions; **strongest multi-*riwāyah* breadth** (~20 *riwāyāt*) | **Ayah-level** (`start_time`, `end_time` ms) on a subset of editions | **None** (no duration, bitrate, file size, or checksum) | Mixed 32–192 kbps MP3 (CBR & VBR); varies widely by reciter | **None** (public REST + direct MP3 servers) | Free public API; attribution expected | **Good v1 baseline**, weak metadata & revision safety |
| **Quran Foundation API v4 (Quran.com)**<br>https://api-docs.quran.foundation | **Both** (separate `chapter_reciters` & per-ayah `recitations` catalogs) | ~20–50 curated chapter reciters (Hafs focus, studio priority) | **Ayah + Word-level** (`timestamp_from`, `timestamp_to`, `[word, start, end]` ms) | **Yes** (`duration` ms, `file_size` bytes, `format`; no SHA-256) | High-consistency 128–192 kbps MP3 on `download.quranicaudio.com/qdc/` | **OAuth2 `client_credentials`** (`x-client-id` + `x-auth-token`); requires tiny token broker ([PRODUCT.md](../PRODUCT.md)) | Free, no fixed rate limit (`429` backoff); QF API terms + attribution | **Top tier for curated quality & word/ayah sync** once token broker is acceptable |
| **Tarteel QUL (Quranic Universal Library)**<br>https://qul.tarteel.ai | **Both** (114-file gapless Surah bundles + 6,236-file Ayah bundles) | **130+ audio resources** (Murattal, Mujawwad, Muʿallim, Hafs + select *riwāyāt*) | **Ayah + Word-level** (ML-aligned + human-corrected via QUL Segment Editor) | **Yes** via downloadable **SQLite / JSON** snapshots (`duration`, boundaries) | High-quality MP3 on fast `static-cdn.tarteel.ai` & `quranicaudio` | **None at runtime** (static JSON/SQLite bundles + public CDN URLs) | Tooling is **MIT**; audio/timing assets inherit upstream terms (attribution required; verify commercial use per asset) | **Best zero-backend upgrade** for verified gapless timing & offline-ready manifests |
| **QuranicAudio.com (REST + Direct CDN)**<br>https://quranicaudio.com/api/qaris | **Continuous Surah** (`download.quranicaudio.com/quran/{path}/{001..114}.mp3`) | **~160+ reciters** (studio Murattal, Mujawwad, Haramain, rare recordings) | **Via QF API / QUL** (legacy `/api/qaris` alone has no timestamps) | Minimal on legacy endpoint (`file_formats`, `relative_path`) | **Very high** (many 192 kbps & 320 kbps studio MP3s) | **None** (unauthenticated JSON + fast global CDN) | Free / non-commercial friendly community infrastructure | **Excellent audio CDN**, best paired with QUL or QF timing maps |
| **Itqan Quranic CMS API**<br>https://api.cms.itqan.dev | **Continuous Surah** (`/recitation-tracks` per surah) | Growing curated catalog with **strictly modeled *Qirāʾāt* & *Riwāyāt*** + publisher provenance | **Ayah-level** timings attached to recitation tracks | Structured REST pagination, track counts, publisher & *riwāyah* IDs | Publisher-verified MP3 streams/downloads | **None** for public read endpoints (`Accept-Language` localization) | Open-source Quranic tech ecosystem (Itqan community) | **Strongest relational data model** for *Qirāʾāt*/*Riwāyāt* & publisher attribution |
| **Quranpedia API**<br>https://api.quranpedia.net | **Continuous Surah** (grouped by reciter & server) | Broad reciter & *riwāyah* catalog (Osoul Center) | **Word + Ayah-level** (`/recitation/{id}/word-timings/{surah}` with occurrence index) | Server paths, available surah lists, `has_word_timings` flag | Standard MP3 servers (partially overlaps MP3Quran/QuranicAudio) | **None** (free read-only JSON, no API key) | Free public access (Osoul Center) | **Great zero-auth source for word-level timing** with repeated-word occurrence data |
| **QUD (`quranic-universal-audio`)**<br>https://github.com/QUD-Technologies/quranic-universal-audio | **Unified Dataset** (maps MP3Quran, QuranicAudio, Way2Quran, tvQuran, EveryAyah) | **2,200+ recitation combinations** across *riwāyāt* & styles | **Ayah, Word & ~20ms Letter-level** (repetition- & *tajwīd*-merge aware) | Rich Parquet/JSON catalog configs, text coverage, exact alignments | Links upstream CDNs + sliced Parquet datasets on Hugging Face | **None at runtime** if exporting timing maps (gated HF download) | **`qua-dataset-1.0`**: App/feature **must be 100% free** (no paid tiers/ads blocking audio) + attribution | **Unmatched timing coverage** across 2,200+ editions *if* Tilawa remains strictly free |
| **AlQuran.cloud / Islamic Network CDN**<br>https://alquran.cloud/api | **Both** (`audio-surah/{bitrate}/{edition}/{1..114}.mp3` & per-ayah `1..6236.mp3`) | **~95–100 surah editions**, mostly Hafs + audio translations | **None for full-surah files** (sync relies on per-ayah files) | Static `by-surah/info.json` lists explicit **bitrates** (`64`, `128`, `192`) | Consistent CBR MP3 (`32`–`192` kbps) on Cloudflare-backed CDN | **None** (open REST + direct CDN, no rate-limit keys) | Open source / free public Islamic Network CDN | Good **multi-bitrate fallback CDN**, but lacks surah-level `VerseTiming` |
| **EveryAyah.com**<br>https://everyayah.com | **Per-Ayah Only** (`{SSS}{AAA}.mp3`, 6,236 files/edition) | ~45–50 editions (Hafs, Warsh, Mujawwad, Muʿallim, translations) | Implicit by file boundary (no single-surah stream) | Explicit bitrates in folder names (`64kbps`, `128kbps`, `192kbps`) | Clean ayah slices, MP3 32–192 kbps | **None** (static directory tree + `mirrors.quranicaudio.com`) | Free for Quran apps | **Incompatible as primary source** ([PRODUCT.md](../PRODUCT.md) forbids per-ayah chaining) |
| **King Saud Univ. — Ayat**<br>https://quran.ksu.edu.sa | **Per-Ayah ZIP/MP3 packages** (mirrors EveryAyah conventions) | ~35–40 classic reciters (Hafs + Warsh) | Per-ayah file indexing synced to Madani page bounds | Predictable static folder manifests | 64–128 kbps MP3 | **None** (static HTTP files) | Academic / free Islamic distribution | **Incompatible with continuous-surah model**; useful only as Mushaf layout reference |
| **King Fahd Complex (KFGQPC)**<br>https://qurancomplex.gov.sa | Official Mushaf Madinah app streams & archival *riwāyāt* | Gold-standard scholarly recordings (Hafs, Warsh, Qālūn, Al-Dūrī, Al-Sūsī, Shuʿbah) | Synced inside official KFGQPC apps | **No public documented REST API** for third-party streaming | Authoritative studio masters | Requires **formal institutional licensing/contact** (`info@qurancomplex.gov.sa`) | Strictly governed copyright & scholarly verification | Worth pursuing **post-v1** via institutional request for authenticated rare *riwāyāt* |
| **IslamHouse API v3 & Community Edges** (`quranapi.pages.dev`, `fawazahmed0`) | Mixed MP3 attachments (IslamHouse) or small static JSON mirrors | IslamHouse: broad multi-language audio; Edge APIs: ~5–15 reciters | None (or basic pass-through from Quran.com) | Basic file URLs & sizes (IslamHouse) | Mixed MP3 bitrates | IslamHouse uses public `key=`; Edge APIs require none | Free / open source | Too small (`pages.dev`) or non-specialized (`IslamHouse`) compared to QUL/MP3Quran |
| **Tilawa Curated Manifest + Multi-CDN** *(Hybrid Architecture)* | **Continuous Surah** pointing to verified QuranicAudio / Tarteel / MP3Quran / R2 URLs | Best of all worlds (~250+ reciters, 20 *riwāyāt*, curated studio editions) | **Ayah + Word-level** merged from QUL + MP3Quran + Munajjam | **100% complete**: exact `durationMs`, `byteCount`, `sha256`, `lufs`, `bitrate` | Can host **Opus / AAC / 320 kbps MP3 / FLAC** for top 20 featured reciters | **Zero auth** (static versioned JSON on GitHub Releases / Cloudflare R2) | Full provenance per edition in Tilawa’s `ContentManifest` | **The Endgame Architecture** (solves every v1 & v2 constraint simultaneously) |

---

### Recommended Source Strategy for Tilawa

Rather than ripping out MP3Quran for another single provider that trades one flaw for another (e.g., losing 18 *riwāyāt* by switching solely to Quran.com, or needing an OAuth2 backend today), adopt a **Layered Provider + Static Manifest** approach in the KMP `shared` module:

1. **Keep `MP3Quran` + add `QuranicAudio` & `Tarteel QUL` as audio/timing upstreams:**
   - **Tarteel QUL** gives Tilawa downloadable, human-refined gapless surah timing maps (including word-level segments for future P5 reader work) and clean `static-cdn.tarteel.ai` / `download.quranicaudio.com` streams **with zero runtime auth** (verifying per-resource hosting/licensing requirements).
   - **QuranicAudio.com** upgrades featured reciters ([PRODUCT.md](../PRODUCT.md)) from variable MP3Quran bitrates to clean 192–320 kbps studio masters where permitted, while MP3Quran continues supplying long-tail reciters and rare *riwāyāt*.
   - **Itqan (`api.cms.itqan.dev`)** and **Quranpedia (`api.quranpedia.net`)** serve as clean open references for *Qirāʾāt*/*Riwāyāt* taxonomy and additional timing cross-checks.
2. **Ship a static, CI-verified `catalog_metadata.json` (bundled + CDN-refreshable):**
   - Run an offline indexing script (alongside [check_content.py](../../Tilawa/scripts/check_content.py)) that scans every audio URL once and records exact frame-accurate `durationMs`, `byteCount`, `bitrate`, integrated loudness (`lufs`), and `sha256` / `etag`.
   - **Immediate payoff:** [SurahRow.swift](../../Tilawa/macosApp/Sources/TilawaMac/Features/Library/SurahRow.swift) shows all 114 surah durations **instantly** (even offline, zero HTTP header probes, zero 17s VBR drift), and [TECH.md](../TECH.md)’s deferred immutable timing-to-audio revision check is solved cleanly.
3. **Generate missing *Riwāyāt* timings offline (Munajjam / Whisper alignment):**
   - Tools like `Munajjam` and `Munajjam-Warsh` allow offline forced alignment against untimed MP3Quran *Warsh*, *Qālūn*, or *Mujawwad* editions, validated against riwayah-specific verse counts, publishing verified **Verse Sync** for reciters few other apps support.

---

## Part 2: How to Make Tilawa the Ultimate Quran Listening Experience

Tilawa’s [PRODUCT.md](../PRODUCT.md) already makes the hardest product call right: **calm, native, clutter-free, continuous-surah listening first** — no social feeds, streaks, or noisy chrome. In addition, [Settings-Audio.dc.html](../../design/macOS/Settings-Audio.dc.html) already sketches several strong ideas (sleep timer with fade, `-16 LUFS` normalization, gapless between surahs, preferred *riwāyah*).

To make Tilawa unmistakably **the finest Quran listening app on any operating system**, focus on five pillars where generic music players and existing Quran apps fall short:

### 1. Studio-Grade Acoustic & Playback Engineering

* **True Gapless Surah-to-Surah Pre-Buffering (with *al-Anfāl → al-Tawbah* awareness):**
  Currently [NowPlaying.swift](../../Tilawa/macosApp/Sources/TilawaMac/Playback/NowPlaying.swift) waits for `AVPlayerItemDidPlayToEndTime` and then calls `open()`, incurring network/decoder startup silence between surahs. Pre-enqueueing the next `QueueEntry` into native gapless queues (`AVQueuePlayer` on Apple, `ExoPlayer` playlist on Android, `MediaPlaybackList` on Windows, GStreamer `playbin3` `about-to-finish` on Linux) eliminates inter-surah dead air — especially meaningful between Surahs 8 and 9 where no Basmalah separates them.
* **Manifest-Driven Loudness Normalization (`-16 LUFS` without DSP complexity):**
  Switching from a 1960s archival *Mujawwad* broadcast of Al-Minshawi to a modern compressed recording of Maher Al-Muaiqly causes a jarring volume jump. Instead of building real-time DSP limiters across five native toolkits, store precomputed EBU R128 integrated loudness (`lufs`) and `truePeakDb` per edition in the catalog manifest and scale native linear player volume (`min(1.0, 10^((targetLufs - trackLufs)/20))`, clamped by true peak). Zero CPU overhead, identical across all 5 OSes.
* **Adaptive Modern Codecs (Opus / AAC-LC + Archival Lossless):**
  For Tilawa’s curated featured reciters (when hosted on Tilawa’s own CDN), offering **64 kbps Opus / HE-AAC** for mobile cellular (starts playing in `<150 ms` on weak signals and sounds cleaner than 128 kbps MP3) alongside **256 kbps AAC / FLAC** for desktop headphones gives audiophile clarity and instant mobile responsiveness.
* **Pitch-Preserving Recitation Pacing (`0.8×`–`1.25×`) & Reverberant Tail Protection:**
  Listeners studying *tajwīd* or following fast *Ḥadr* recitations benefit from subtle speed adjustment using spectral/formant-preserving algorithms (`AVAudioTimePitchAlgorithm.spectral` on Apple, Sonic pitch-locked on ExoPlayer) so a Qāriʾ’s vocal timbre stays natural and dignified.

### 2. Quran-Native Timeline & Structural Intelligence

* **Magnetic Āyah-Snap Scrubbing & Structural Landmarks:**
  [PlayerBar.swift](../../Tilawa/macosApp/Sources/TilawaMac/Features/Player/PlayerBar.swift) already draws ayah tick marks when `markers.count < 120`. Take this further:
  - For long surahs like *Al-Baqarah* (286 ayat, currently hidden by `< 120`), render **Ḥizb / Rubʿ al-Ḥizb ticks** at full zoom, or reveal local ayah ticks with a hover tooltip (`Āyah 255 · Āyat al-Kursī — 1:42:18`) under the cursor.
  - Hold `Option`/`Alt` while dragging (or scrub slowly) to **magnetically snap** directly to ayah start timestamps.
  - Mark **Sajdat al-Tilāwah** (the 15 prostration verses) subtly on the timeline and in the player bar badge so a listener knows a prostration verse is approaching even in audio-only mode.
* **Instant Qāriʾ Switching at the Same Āyah ("Compare Recitation"):**
  In a music app, tracks are isolated; in the Quran, 240 reciters recite the *same text*. If a user is at *Sūrat Maryam, Āyah 19* with Al-Husary and clicks **"Switch Reciter…"** from the Player Bar context menu, Tilawa can look up `VerseTiming(verseNumber = 19).startMs` in Abdul Basit’s *Mujawwad* edition and seamlessly crossfade into the new reciter **at Āyah 19** instead of restarting Surah Maryam at `00:00`.
* **First-Class Multi-*Riwāyah* Verse Sync:**
  Right now [QuranRepositoryImpl.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/QuranRepositoryImpl.kt) restricts `hasTiming` to `rewaya_id = 1` (Hafs) because `LocalQuranTextSource` only carries Kufan verse counts (6,236). Adding lightweight per-*riwāyah* chapter-verse count tables (e.g., Madani 6,214 for *Warsh* and *Qālūn*, Basran for *Al-Dūrī*) unlocks **Verse Sync, ayah badges, and ayah skip** for non-Hafs listeners even before full multi-*riwāyah* text rendering ships.

### 3. Sacred Listening Modes (Contemplation, Sleep & *Khatmah*)

* **Āyah-Boundary Sleep Timer ("Finish the Āyah, Never Cut Mid-Verse"):**
  Standard sleep timers cut off audio mid-breath or mid-Divine Name when `30:00` expires. Because Tilawa has `VerseTiming`, a Tilawa sleep timer (`15m`, `30m`, `End of Rubʿ`, `End of Surah`) can wait until `currentAyah.endMs` (the natural *waqf* pause) and apply a gentle volume fade over the silence between ayat — deeply respectful of the recitation.
* **Continuous *Khatmah* / *Wird* Session Pointer:**
  Currently `sessions.json` ([LibraryStore.kt](../../Tilawa/shared/src/commonMain/kotlin/com/hashem/tilawa/data/LibraryStore.kt)) stores progress per `(editionId, chapterId)`. Adding a single **"Active Khatmah"** bookmark (which edition you are listening through from *Al-Fātiḥah* to *Al-Nās*, automatically advancing surah-to-surah across days) lets the Home screen offer a calm one-click **"Resume Khatmah — Al-Aʿrāf · Āyah 88"** card without gamification or streak guilt.
* **Zero-Seam Āyah & Range Looping (*Ḥifẓ* & *Tadabbur*):**
  Implement single-ayah repeat and A–B ayah range repeat (`Āyah 1–10 × 5`) **inside the single continuous surah stream** using precise `VerseTiming` boundary seeks in `PlaybackController` — zero per-ayah MP3 stitching, zero network fetches per loop, plus an optional *"Pause after each āyah for recitation"* toggle for memorization review.

### 4. Deep Editorial Curation & Recording Provenance

* **Treat Recordings Like Classical Masterpieces, Not Raw Folders:**
  Many listeners don’t know *which* recording of Abdul Basit or Al-Minshawi they are clicking. Enrich curated editions with concise, quiet editorial provenance:
  - **Acoustic setting & era:** e.g., *Egyptian Radio Studio Master (1961)*, *Masjid al-Ḥarām Taraweeh*, *Voice-only Clear Studio (Muʿallim)*.
  - **Pacing metadata (*Martabah*):** *Taḥqīq* (slow, deliberate — ideal for reflection/study), *Tadrīr / Murattal* (balanced daily listening), *Ḥadr* (brisk — ideal for long *wird* / Ramadan review).
* **Calm Contextual Collections (Curated, Never Algorithmic):**
  Offer optional, tasteful editorial collections alongside user collections: *Friday — Sūrat al-Kahf*, *Before Sleep (Al-Mulk, Al-Sajdah, Āyat al-Kursī, Last 2 Āyāt of Al-Baqarah)*, *Masterpieces of Mujawwad*, and *Clear Muʿallim for Study*.

### 5. Ubiquitous Native Presence Across All 5 Platforms

* **CarPlay & Android Auto (Highest-Frequency Listening Context):**
  Commuting is where millions of hours of Quran listening happen. Exposing Tilawa’s `MediaSessionService` (Android) and `MPPlayableContent` / `CPTabBarTemplate` (iOS) with four clean tabs (*Continue*, *Featured*, *Favorites*, *Collections*) makes Tilawa indispensable in the car.
* **Desktop Menu Bar / Tray Companion & Global Hotkeys:**
  On macOS (`MenuBarExtra`), Windows, and GNOME/Linux, a quiet menu-bar glyph showing `البقرة · ٢٥٥` with global shortcuts to Play/Pause, Jump Back 1 Āyah (`⌥⌘←`), or Favorite Current Surah lets users stay immersed while working without switching windows.
* **Smart Next-Surah Pre-Caching & Resilient Offline Mode:**
  Even before the full Downloads manager ([PRODUCT.md](../PRODUCT.md)) returns from the v1 freeze, caching the currently playing surah and pre-fetching the next upcoming queue item to temporary disk prevents subway/elevator dropouts and saves redundant bandwidth on re-listens.
