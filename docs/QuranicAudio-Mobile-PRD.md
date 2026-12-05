# QuranicAudio mobile app — analysis and product requirements

Version: 1.0 · Date: 11 November 2026 · Status: Draft for product review

Reference product: Quran Audio / QuranicAudio.com, published by Quran.com / Quran Foundation.

Purpose: Define an actionable mobile product specification informed by the reference product. This document separates observed facts, publisher claims, and proposed requirements. It can guide a comparable experience in Tilawa; it does not imply affiliation, permission to reuse assets, or that Tilawa already implements these features.

## 1. Executive decision

Build a calm, accessible Quran listening experience around three promises: find the intended recording, listen reliably online or offline, and return to the exact place where listening stopped.

The reference is both a web audio catalog and an official mobile product. A mobile implementation should preserve the catalog's recording distinctions while prioritizing playback continuity, clear download states, and readable Arabic. Ship a dependable listening MVP first; add deeper study and distribution features through explicit later milestones.

Proposed initial platforms: Android and iOS, with usable tablet and landscape layouts. Proposed launch languages: Arabic and English. These are planning assumptions, not confirmed business decisions. Desktop delivery remains outside this mobile PRD.

## 2. Research scope and evidence

Reviewed the live website, its four catalog categories, a representative recitation page, About and privacy pages, official Android and iOS store descriptions, iOS release notes, and visible iPhone promotional screenshots. The website directly links to both official store listings.

No native app was installed or exercised. Store descriptions are publisher claims, screenshots are presentation evidence, and release notes describe reported changes rather than independently reproduced defects. Playback quality, timing accuracy, download recovery, accessibility, and device performance remain untested. No user interviews, analytics, or market-size research were available.

| Evidence | Finding | Product implication |
|---|---|---|
| Website catalog | Alphabetical recording discovery and four categories: standard recitations, Haramain Taraweeh, non-Hafs, and translations. [Website](https://quranicaudio.com/) | Model different recordings explicitly; retain category discovery. |
| Representative recording | The Mishari al-Afasy page lists numbered surahs and durations, exposes shuffle, and links another recording. [Recording page](https://quranicaudio.com/quran/5) | A reciter and a recording collection are separate entities. |
| Specialist collections | Taraweeh is grouped by Makkah/Madinah and Hijri year; other catalogs distinguish transmission traditions and translated recordings. [Taraweeh](https://quranicaudio.com/section/2), [non-Hafs](https://quranicaudio.com/section/3), [translations](https://quranicaudio.com/section/4) | Search and labels must preserve place, year, tradition, and language. |
| Android listing | Advertises synchronized text, offline audio, favorites, playlists, speed controls, repetition, timers, Khatma, sharing, widgets, Android Auto, and Arabic/English/Russian interfaces. It describes the app as free and ad-free. Its November 6 update says voice search and AI memorization practice were removed. [Google Play](https://play.google.com/store/apps/details?id=com.quranicaudio.app) | These are existing reference capabilities, not novel differentiators. Do not assume historical features remain supported. |
| iOS listing | Advertises CarPlay and iPad layouts. Version history documents fixes involving restored playback position, interrupted downloads, and partial/grouped recordings. [App Store](https://apps.apple.com/us/app/quran-audio-by-quran-com/id6759504275) | Use these as regression scenarios; they do not establish present defects. |
| iOS screenshots | Visible previews present Recent/Favorites, selected passages, a portrait-led player, Arabic reading, and meanings. [App Store previews](https://apps.apple.com/us/app/quran-audio-by-quran-com/id6759504275) | Separate discovery, transport controls, and reading while keeping navigation consistent. |
| Content terms | The site allows free personal downloads and restricts commercial use of its files. [About](https://quranicaudio.com/about) | Confirm distribution and integration permissions for the intended product before committing to this catalog. |
| Privacy | The published iOS policy describes limited analytics, saved activity, and deletion controls. [Privacy policy](https://quranicaudio.com/privacy.html) | Define our own data behavior explicitly; do not describe the reference as collecting no data. |

### Assessment

The reference's strongest value is combining recording variety with a daily listening workflow. Its catalog carries meaningful distinctions that a simple list of reciter names would lose. Its mobile experience extends discovery into reading, repetition, and personal organization.

The main implementation risk is breadth: synchronization, offline files, queue state, reading position, and system playback controls must agree on the active recording. A visually polished player will still fail its purpose if these states diverge.

The recommended opportunity is execution quality: a short path to playback, explicit recording identity, predictable offline behavior, and accessible Arabic. These are product hypotheses, not proven competitive advantages. Validate them with prospective users before positioning the product around them.

## 3. Users and jobs to be done

These are proposed segments for discovery research, not measured audience proportions.

| Segment | Job | Success condition |
|---|---|---|
| Daily listener | “Let me continue my usual recitation without searching again.” | Resume from Home in one action. |
| Listener with limited connectivity | “Let me prepare audio before I travel.” | Understand required storage and play saved audio in airplane mode. |
| Learner | “Let me revisit a passage without constantly seeking.” | Repeat an accurately bounded section and know when timing is unavailable. |
| Listener exploring recordings | “Help me find a specific reciter, tradition, or Taraweeh year.” | Identify the intended version before playback. |
| Reader seeking meaning | “Let me understand what I am hearing.” | Open attributed meaning/study content without losing playback context. |

Recruit 8–12 participants across Arabic/English readers, both mobile platforms, and at least three people with constrained connectivity. Include screen-reader and large-text users. Test finding a recording, resuming, downloading, and interpreting unavailable synchronization.

## 4. Goals, scope, and exclusions

### Goals

1. Make first playback achievable without registration or an onboarding tutorial.
2. Make repeat listening faster than first-time discovery.
3. Keep recording identity and saved progress consistent across every playback surface.
4. Make offline availability trustworthy and storage usage understandable.
5. Present Quran content accurately, with verified provenance and respectful interaction design.

### Release priorities

P0 means required for the listening MVP. P1 means a planned follow-up after MVP reliability is demonstrated. P2 means later expansion requiring separate validation. This ordering is proposed delivery scope, not a claim about the reference app's release sequence.

| Priority | Scope |
|---|---|
| P0 | Catalog/search; recording details; streaming; background and lock-screen playback; queue; resume; individual/bulk downloads; favorites and recent listening; basic Arabic reader with capability-gated verse synchronization; whole-track repeat; sleep timer; Arabic/English; accessibility; content reporting. |
| P1 | Named playlists; timed verse/range repetition; attributed meanings and Tafsir; Khatma planning; curated passages; Russian UI; widgets; full offline study packs. |
| P2 | CarPlay/Android Auto; word highlighting where verified; audio/image/video exports; optional cross-device synchronization; additional locales. |

Out of scope: prayer times, Qibla, social feeds, public comments, AI religious answers, recitation scoring, voice recognition, user-uploaded recordings, advertising, and subscription/paywall mechanics. No claim of full reference-app parity is made for the MVP.

## 5. Proposed experience and information architecture

Use four primary destinations: Home, Browse, Library, and Settings. Keep Search prominent within Browse. A persistent mini-player opens the full player and remains accessible while navigating.

| Surface | Required content and behavior |
|---|---|
| Home | Continue listening first; recent recordings; favorite reciters/recordings; a useful browse entry when history is empty. No audio starts on launch. |
| Browse | Reciters, surahs, and collection categories; search; clear selected filters; locally available catalog when offline. |
| Recording detail | Reciter, recording label, tradition where known, language, coverage, ordered tracks, availability, download action. |
| Full player | Recording identity, elapsed/remaining time, seek, previous/next, play/pause, repeat, timer, queue, and reader entry. |
| Reader | Arabic text with surah/ayah identity; optional verified active-verse highlight; font-size controls; follow toggle; return-to-current-verse action. |
| Library | Downloaded recordings, favorites, and recent listening; storage view. Named playlists arrive in P1. |
| Settings | UI language, appearance, download network policy, storage, history/data controls, accessibility preferences, source attribution, support. |

First use: choose or accept device language → Browse → recording → track → play. Favorite reciter selection is optional and dismissible.

Returning use: Home → Continue → restore the exact recording, queue, and saved position. Opening the app restores a paused session; it does not unexpectedly start sound.

Offline preparation: recording → Download → inspect remaining bytes and missing tracks → confirm large batch → monitor progress → Library → play offline.

Learning flow, P1: reader → select valid verse range → choose repeat count and pause duration → start → show current repetition → stop or resume normal playback.

## 6. Functional requirements and acceptance criteria

All behavior below is a proposed specification. Numeric thresholds and interaction rules are product decisions to validate, not measurements of the reference.

| ID | Priority | Requirement | Acceptance criteria |
|---|---|---|---|
| CAT-01 | P0 | Preserve recording identity. | Two collections from the same reciter remain distinguishable in results, favorites, player, downloads, and history. Unknown metadata is labeled unknown rather than inferred. |
| CAT-02 | P0 | Represent actual coverage. | A partial collection displays its available tracks and missing coverage; it never offers a nonexistent track as playable. Grouped audio is labeled by its real coverage. |
| SEA-01 | P0 | Search names and numbers. | Search accepts Arabic/Latin aliases, surah names/numbers, and indexed collection metadata. Tests include common transliteration variants, Arabic diacritics, and empty results. Normalization never alters displayed Quran text. |
| SEA-02 | P0 | Filter useful subsets. | Category, favorites, and downloaded filters combine predictably; clearing filters restores results. Offline search uses cached metadata and identifies items requiring a connection. |
| AUD-01 | P0 | Play one authoritative session. | A play request replaces the active track intentionally; mini-player, full player, reader, and OS controls reflect the same track and state. Rapid taps cannot create overlapping audio. |
| AUD-02 | P0 | Provide predictable transport. | Play/pause, seek, previous/next, and repeat-off/repeat-one/repeat-queue work consistently. Next/previous follows queue order; repeat-one affects automatic completion, not an explicit Next command. |
| AUD-03 | P0 | Maintain background playback. | Locking the screen and navigating elsewhere do not interrupt audio. An audio interruption pauses or yields as required by the OS. Headphone disconnect pauses; audio does not unexpectedly move to the speaker. |
| AUD-04 | P0 | Persist progress. | Save recording ID, media version, queue, position, and mode at least every five seconds and on pause/track change. After process termination, resume is within five seconds of the last heard position when the same file remains available. |
| AUD-05 | P0 | Handle network loss. | Continue from buffered or verified local data. When exhausted, show a recoverable connection state and retain position. Recovery cannot create duplicate players or restart at zero. Explicit Pause cancels automatic recovery playback. |
| AUD-06 | P0 | Support speed and a timer. | Proposed speeds: 0.75×, 1×, 1.25×, 1.5× with pitch preservation. Timer offers 15/30/60 minutes and end-of-track. Expiry pauses once; explicit user action is required to resume. |
| QUE-01 | P0 | Keep a visible queue. | Playing a track from a collection creates a queue from that track onward in source order. Users can inspect, remove, and reorder upcoming items. Unavailable entries show an actionable error rather than silently changing reciter. |
| OFF-01 | P0 | Download selectively or in batches. | Single-track and collection downloads show remaining size where known, completed/total files, and per-file progress. Existing valid files are reused; unknown size is never shown as zero. |
| OFF-02 | P0 | Recover and validate downloads. | States are queued, downloading, paused, complete, failed, and canceled. Only a validated complete file becomes offline-playable. Restart resumes when supported; otherwise it safely restarts the affected file and explains the state. |
| OFF-03 | P0 | Respect connectivity/storage settings. | Wi-Fi-only is the proposed download default; cellular download requires an explicit setting or per-batch override. Low space stops further writes, preserves completed files, and offers storage management. Streaming uses a separately explained network policy. |
| OFF-04 | P0 | Make offline claims truthful. | After downloading a test collection, force-close, enable airplane mode, relaunch, and play every saved item. Deleting a file updates all dependent surfaces. Stream cache and explicit downloads have separate eviction rules. |
| LIB-01 | P0 | Save favorites and history locally. | Favorite/unfavorite and recent listening survive restart. Users can clear history without deleting downloads, and delete downloads without deleting favorites. Core use requires no account. |
| TXT-01 | P0 | Display verified Arabic text. | Text is sourced, versioned, and reviewed for glyph shaping, diacritics, surah/ayah identifiers, and applicable recitation compatibility. No synthetic or inferred verse text is introduced. |
| TXT-02 | P0 | Gate synchronization by capability. | Highlight and tap-to-seek are enabled only for validated timing matching the exact recording and text. Without it, audio continues normally and the reader explains that synchronized following is unavailable. |
| TXT-03 | P0 | Prevent accidental playback changes. | Scrolling does not seek. With verse-tap lock enabled, tapping text cannot change playback. Turning follow off preserves reading position; a visible action returns to the active verse. |
| LOC-01 | P0 | Support Arabic and English. | UI, errors, names, and essential metadata use the selected locale with documented fallbacks. Arabic layouts are checked for mixed-script text, numbers, truncation, and directional icons. Audio identity is unchanged by locale. |
| SUP-01 | P0 | Report content problems. | Users can open support with recording/track identifiers prefilled and choose wrong label, missing audio, or timing issue. Submission is user-initiated; listening history is not attached automatically. |
| PLS-01 | P1 | Organize named playlists. | Create, rename, reorder, and delete local playlists. Entries reference exact recordings. Removing a playlist does not delete shared downloaded files. |
| REP-01 | P1 | Repeat validated verse ranges. | Range boundaries exist and are ordered; repeats count completed passes; Stop exits deterministically. Unsupported recordings disable the feature. Range repetition overrides track repeat for the session, then restores it. |
| STD-01 | P1 | Show meanings and Tafsir. | Every selection identifies its source and language. It remains visually distinct from Quran text. Offline availability is explicit; changing commentary does not switch the audio recording. |
| KHT-01 | P1 | Plan a listening completion. | Users choose a target and reciter. Progress uses unique covered ranges, so replaying a range does not inflate completion. Seeked-over content is not counted as heard; manual completion is separately labeled. |
| SHR-01 | P2 | Share accurate passages. | Export validates text, audio boundaries, attribution, and rights; preview precedes the OS share sheet. Export failure leaves the original session and files intact. |

## 7. Content and data contracts

The content hierarchy must not assume one file per surah or one recording per reciter.

| Entity | Minimum information |
|---|---|
| Reciter | Stable ID, localized name, aliases, optional authorized artwork. |
| Recording collection | Stable ID, contributor IDs, title, category, tradition if known, translation language/source if present, place/year if applicable, verified coverage. |
| Track/media asset | Stable ID, collection ID, source order, covered surahs/ranges, URI, duration, byte size when known, media version, availability, integrity metadata when supplied. |
| Text/timing capability | Text edition/version, compatible tradition, track version, verse boundaries, optional word boundaries, validation status. |
| Local library | Favorite IDs, history, playback checkpoint, queue, download records, network preferences, later playlists. |
| Content provenance | Supplier, attribution, allowed uses, verification date, withdrawal/replacement status. |

Separate catalog metadata from availability: a listed item can be unavailable without disappearing from a user's history. A changed media version invalidates incompatible timing and requires safe position handling. Never reuse old timestamps against an unverified replacement file.

Before implementation, inventory a pilot catalog of at least ten authorized collections spanning complete, partial, translated, Taraweeh, and non-Hafs material where permissions allow. Include timed and untimed examples. Do not promise a catalog size until inventory and rights are confirmed.

Integration discovery must establish the supported catalog source/API, credentials if any, quotas, audio hosting policy, range-request behavior, metadata refresh rules, and timing coverage. No public API contract, service-level guarantee, or redistribution permission was verified in this research. Avoid making production behavior depend on scraping HTML.

## 8. Quality requirements

These are proposed release targets, to be measured on a documented low/mid/high device matrix and representative network conditions.

| Area | Target and verification |
|---|---|
| Startup | Cached Home interactive within 2 seconds at p95 on the agreed midrange devices. Measure release builds over at least 50 cold launches per platform. |
| Playback start | Local file audible within 1 second p95; streaming within 3 seconds p95 on a controlled 10 Mbps / 100 ms RTT connection, excluding unavailable media. |
| Search | Cached metadata results within 300 ms p95 after the query debounce, measured against the release catalog. |
| Stability | At least 99.5% crash-free sessions during the beta observation window; zero unresolved release-blocking playback or content-corruption defects. |
| Endurance | Two hours of screen-off playback on each representative platform device, including a long recording and multiple track transitions, without a stall or duplicated session. |
| Accessibility | All core flows operable with TalkBack/VoiceOver; meaningful labels and focus order; controls usable at 200% text scaling; proposed minimum targets of 48 dp Android / 44 pt iOS. Verify rendered contrast and focus visibility. |
| Arabic rendering | Human review of representative long verses, diacritics, mixed Arabic/Latin labels, and large text; no clipping or broken shaping. |
| Timing | On the validated pilot, sampled verse boundaries within ±500 ms of annotated references. If timing fails validation, disable synchronization for that asset. |
| Data integrity | No partial downloads marked complete; no text/recording mismatch; existing library remains readable after catalog refresh and app upgrade. |

Use light, dark, and system appearance. Favor clear typography and legible controls over decorative motion. Respect reduced-motion preferences. Photo-free reciter presentation should remain a complete, useful experience.

## 9. Privacy, distribution, and operating model

Proposed model: free core listening without ads, funded through a separately confirmed operating budget. Hosting, content review, support, and maintenance require named owners; do not assume existing Quran.com infrastructure is available to this project.

Keep favorites, history, queue, and downloads on-device for P0. Do not request contacts, location, microphone, or photo-library access for listening. Add permissions only when a later user-facing feature requires them.

Proposed optional telemetry is limited to performance and aggregate interaction events. Exclude raw search text, playlist names, verse history, and precise location. Provide an analytics control and a clear local-data deletion flow. Proposed operational event retention is 30 days, with longer-lived aggregate statistics only; confirm the provider and policy before release.

The source site's personal-download terms do not establish authorization for a separate app's distribution model. A content owner must confirm integration, caching, redistribution, branding, artwork, text, translation, and export permissions as applicable. This is a specific content dependency, not a determination of legal rights.

## 10. Success measures

No existing baselines are available. All thresholds below are proposed validation targets; revisit after the first beta cohort. Report denominators and sample sizes, and do not infer population behavior from telemetry opt-ins alone.

| Measure | Definition | Proposed target |
|---|---|---|
| First-use task success | Participants who independently find and start a requested recording. | At least 80% within 60 seconds in moderated tests. |
| Returning task success | Participants who resume their previous recording at the expected position. | At least 90% within two actions from launch. |
| Playback start success | Valid play requests reaching an audible playing state within 10 seconds / valid requests, excluding user cancellation and explicitly offline non-downloaded media. | At least 99% in beta; segment local/streaming and platform. |
| Offline reliability | Saved items that play after restart in airplane mode / tested saved items. | 100% across the release acceptance suite. |
| Qualified weekly listeners | Distinct opted-in installations with at least one session containing 5 minutes of actual playback in a rolling seven-day period. | Establish baseline; measure repeat use without maximizing time spent. |
| D7 listening retention | New opted-in installations that listen on day 7 / eligible new opted-in installations. | Establish baseline before setting a commercial target. |

Minimum events, if enabled: play_requested, playback_started, playback_failed, buffering_summary, download_started/completed/failed, resume_restored, and session_summary. Include platform/app version, online/offline state, duration buckets, and error class; exclude passage identifiers from routine analytics. Use session-scoped request IDs to prevent duplicate counting.

## 11. Delivery and release gates

Dates are intentionally uncommitted: team capacity, content permissions, integration contracts, and timing availability are not yet known.

| Milestone | Deliverable | Exit gate |
|---|---|---|
| M0 — Feasibility | Authorized pilot catalog; text/timing sample; platform decisions; user task findings. | Content provenance and source integration documented; ambiguous coverage cases represented. |
| M1 — Listening slice | Browse → play → background controls → restore → individual download on both platforms. | End-to-end flow passes online, interrupted, and offline on physical devices. |
| M2 — MVP beta | All P0 flows, localization, reader fallback, batch downloads, storage, accessibility. | P0 acceptance suite passes; qualitative task targets reached or gaps resolved. |
| M3 — Release | Validated catalog, support ownership, privacy disclosures, operational metrics, staged rollout. | No release-blocking defects; beta stability target met; monitoring and rollback plan approved by product owner. |
| M4 — Learning expansion | P1 features in dependency order. | Timing and study-content validation precede repetition and study rollout; Khatma progress independently verified. |

Release regression scenarios must include: long-track resume; process termination during playback/download; Wi-Fi-to-cellular transition; no network; low disk space; interrupted batch; duplicate download requests; shared file references; removed/replaced recording; partial/grouped collections; absent/corrupt timing; headphone disconnect; phone interruption; Arabic large text; and screen-reader navigation.

## 12. Risks and unresolved decisions

| Risk or decision | Proposed handling | Owner role / deadline |
|---|---|---|
| Integration/content permissions | Obtain source-specific authorization and confirm hosting strategy before catalog commitment. | Product/content owner, M0. |
| Incomplete timing or incompatible text | Capability flags and honest fallback; no approximated verse seeking. | Content lead, M0–M2. |
| Playback/platform divergence | One session contract; platform-specific audio adapters; physical-device regression suite. | Engineering lead, M1. |
| Storage and bandwidth expense | Explicit storage management, bounded caching, forecast usage from pilot traffic. | Engineering/operations, M2. |
| Too much launch scope | Maintain P0 boundary; gate study, exports, and vehicle surfaces separately. | Product owner, each milestone. |
| Product identity | Confirm whether this is a standalone Tilawa product, an internal benchmark, or an authorized QuranicAudio client. | Product owner, before design finalization. |
| Launch coverage | Confirm Android/iOS sequence, OS minimums, tablet priority, and launch languages. | Product/engineering, M0. |
| Distribution model | Confirm free operation, budget, branding, support channels, and analytics provider. | Product owner, M0–M3. |

## 13. Fit with the current Tilawa workspace

The local project instructions describe a Kotlin Multiplatform shared module with native Android, iOS, macOS, Windows, and Linux shells. Android uses Jetpack Compose and iOS uses SwiftUI. These are repository observations, not attributes of QuranicAudio's implementation. See [Tilawa instructions](../Tilawa/AGENTS.md).

If this PRD is adopted for Tilawa, keep catalog entities, search rules, queue policy, download records, and library behavior in shared domain contracts where appropriate; implement media sessions, background transfers, and system playback controls through native platform adapters. Match persistence choices to the existing project constraints before adding a database.

This review inspected project instructions and build configuration only. It does not establish which product features already exist, estimate remaining engineering effort, or prescribe a framework migration. A subsequent implementation audit should map each requirement ID to existing code and a verified gap.
