# Quran audio research: council gist

Research snapshot, 26 December 2026. Antigravity, Claude Code and Codex each read the three audio reports from 29 November ([Claude](claude-quran-audio-research.md), [Codex](codex-quran-audio-research.md), [Antigravity](antigravity-quran-audio-research.md)), checked them against the code and live provider pages, and agreed in two rounds. Live counts drift; recheck before relying on them. [Product definition](../PRODUCT.md) · [Roadmap](../ROADMAP.md)

## Recommended answer

1. **v1 stays MP3Quran only.** Finish five-platform release validation (P11 and T8) before anything below.
2. **Listening features after v1, in this order:**
   1. Stop after this surah, then a sleep timer that ends on an ayah boundary where timing is verified.
   2. Next-surah preloading, measured before it is promised.
   3. Playback speed with pitch preserved.
   4. Offline downloads, allowed per edition by its provider's terms. Move this earlier if listeners report connectivity problems.
   5. CarPlay and Android Auto.
   6. Single-ayah and range repeat inside the surah file, plus verse-count tables for non-Ḥafṣ riwāyāt. Both wait until timing is proved to match the exact audio file.
3. **Itqan is the first second-provider pilot**, started only after P11 and T8 and limited to editions that fill a demonstrated gap: a missing reciter, riwāyah or timing map.
4. **Before a second provider is added**, make the shared core provider-aware (see evidence below).
5. **QuranicAudio is parked**, not excluded, until Quran Foundation confirms which terms apply.
6. **Out:** word-level sync, per-ayah file chaining, a backend or self-hosted audio, a Tilawa-built duration manifest, and MP3Quran live TV and radio.

## Primary-source evidence

| Claim | Source |
|---|---|
| All three reports keep MP3Quran for v1 | `claude-quran-audio-research.md:7`, `codex-quran-audio-research.md:3`, `antigravity-quran-audio-research.md:26` |
| Word-level sync is discarded permanently | `.ai/PRODUCT.md:32`, `:624` |
| Providers are added only for demonstrated coverage gaps | `.ai/ROADMAP.md:50` |
| Stop after this surah and sleep timer come next; downloads may move earlier | `.ai/ROADMAP.md:19`, `:23` |
| Seamless transitions must be verified before they are promised | `.ai/ROADMAP.md:47` |
| Timing must be tied to the exact audio revision before ayah repeat | `.ai/decisions/timing-compatibility.md:13` |
| Playback already starts before timing loads | `QuranRepositoryImpl.kt:200`, `:209`; `QuranLibrary.kt:87`, `:94` |
| Saved items already carry provider and revision | `LibraryModels.kt:20-21` |
| The repository still hardcodes one provider | `QuranRepositoryImpl.kt:71` |
| The timing cache key holds only edition and surah | `QuranRepositoryImpl.kt:258-259` |
| Audio URLs are built as `{folder}{001..114}.mp3`; Itqan returns a URL per track | `QuranModels.kt:122-123` |
| Verse Sync is limited to riwāyah ID 1 (Ḥafṣ) | `LocalQuranTextSource.kt:32`, `QuranRepositoryImpl.kt:453` |
| Itqan reads are keyless and return duration, size, bitrate, `sha256` and ayah timings per track | [edition 11](https://api.cms.itqan.dev/recitations/11/) · [data model](https://docs.cms.itqan.dev/docs/guides/recitations-ayah-timings/) |
| Itqan publishes versions per edition | [edition 11 versions](https://api.cms.itqan.dev/recitations/11/versions/) |
| QUL tells production apps to host the audio themselves | [QUL tutorial](https://qul.tarteel.ai/docs/tutorial-recitation-end-to-end) |
| Quran Foundation operates QuranicAudio and EveryAyah; direct streaming is covered by its Developer Terms; device copies of reciters outside its API are capped at 1 week | [QF FAQ](https://api-docs.quran.com/docs/tutorials/faq/) |
| QuranicAudio's own page still says personal use only | [QuranicAudio about](https://quranicaudio.com/about) |

### Why this won

- The roadmap already says to add providers only for demonstrated gaps, so Codex's stricter trigger matched the project's own rule.
- Itqan is the only candidate that needs no backend, serves one file per surah and returns timing bound to the track it describes.
- Quran Foundation's API needs server-side credentials, and its main advantage, word-level timing, is no longer wanted.

## Corrections to the November reports

- **Coverage numbers are stale.** MP3Quran's Al-Husary edition 118 now returns all seven Al-Fātiḥah labels ([live response](https://www.mp3quran.net/api/v3/ayat_timing?surah=1&read=118)); the Codex report listed label 7 as missing (`codex-quran-audio-research.md:17`).
- **Two November findings are already fixed in code:** playback no longer waits for timing, and edition 74's broken timing is excluded (`QuranRepositoryImpl.kt:81`).
- **Antigravity's plan to stream from QUL and QuranicAudio with no hosting** (`antigravity-quran-audio-research.md:46-48`) does not survive QUL's hosting guidance or the unresolved QuranicAudio terms.

## Trade-offs and open questions

- **Itqan's revision binding is promising but unproven.** On 26 December the default track response returned a `sha256`, but the version-pinned response (`?version=1.0&surah=1`) returned `sha256: null`. Edition 11's Al-Fātiḥah was 811,488 bytes against 1,505,969 in the November report; the cause was not established. Test this in the pilot before trusting Itqan timing for ayah repeat.
- **Itqan is small.** It listed 38 reciters and 75 editions in November (`codex-quran-audio-research.md:30`). It fills gaps; it does not replace MP3Quran.
- **Al Quran Cloud** stays available as an untimed backup only (`claude-quran-audio-research.md:17`).
- **The duration manifest was dropped**, not disproved. Revisit it if per-row duration probing (`SurahLengths.swift`) proves slow in practice.
- **No dissent remained** after round 2.
