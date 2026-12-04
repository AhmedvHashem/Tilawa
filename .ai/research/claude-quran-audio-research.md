# Quran audio sources: alternatives to MP3Quran

Research snapshot, 29 November 2026. Counts come from live API calls on that date and will drift; re-run the commands under [Method](#method) before relying on them. [Product definition](../PRODUCT.md) · [Platform plan](../TECH.md)

## Conclusion

Keep MP3Quran as the only v1 audio source. No alternative matches it on catalog size, riwayat breadth and keyless access together. The one real gap is word-level timing. Quran Foundation and QUL both provide it, but each needs infrastructure v1 excludes: a server holding OAuth credentials, or self-hosted audio.

## Comparison

| Source | Catalog | Riwayat | Files | Timing | Access | Terms | Fit |
|---|---|---|---|---|---|---|---|
| **MP3Quran** (current) | 244 reciters, 299 editions, 213 with all 114 surahs | **20**: Ḥafṣ 233 editions, Warsh ~17, Qālūn ~14, Dūrī, Shuʿbah, Ibn Dhakwān and others | One MP3 per surah. 297 of 299 editions on one host, `cdn.mp3quran.net` | Ayah timing for 115 editions, plus Mushaf page polygons | No key | None published | ✅ Primary |
| **Quran Foundation** (Quran.com) | 14 chapter reciters (QDC), 12 verse-by-verse recitations | Ḥafṣ only | Surah and ayah files | **Word level**: `[word, start_ms, end_ms]` | OAuth2 client credentials; the secret must stay server-side | Developer terms dated 2026-11-20: commercial use allowed; no redistribution or sublicensing; cache at most 7 days, except offline audio the user asks for, kept in private storage; credit QF and the reciter | ⚠️ Needs the token broker [TECH.md](../TECH.md) anticipates |
| **QUL** (Tarteel) | 133 recitations: 115 surah files, 18 ayah files | Mostly Ḥafṣ | Surah and ayah files | **Best dataset**: ~59 recitations with segments, as JSON or SQLite | No API; data downloads | Licence per resource; many pages say "We don't have copyright information for this resource." Docs say not to hotlink `audio-cdn.tarteel.ai` and to self-host | ⚠️ Timing is excellent, but Tilawa would host the audio |
| **QuranicAudio** | 177 qaris: 109 standard, 47 Haramain Tarāwīḥ, 10 non-Ḥafṣ, 11 with translation | A few | Surah MP3s, plus torrents | None of its own | No key | About page: personal use only, not commercial | ❌ Without permission |
| **Al Quran Cloud** / Islamic Network | 190 audio editions: 152 surah-by-surah, 32 verse-by-verse, 6 translation | 6 non-Ḥafṣ (Abdur-Rasheed Sufi in four riwayat, Al-Huthaify in Qālūn) | `cdn.islamic.network/quran/audio-surah/128/{edition}/{n}.mp3`; ayah files at 128 or 64 kbps | None | No key; soft per-IP rate limit | Reciters keep copyright and may ask for removal; commercial use allowed; caching encouraged | ✅ Possible backup |
| **EveryAyah** | 79 folders, ~59 reciters at several bitrates | Few | **Ayah files only** (`001001.mp3`) | Separate timing files | No key | None published on the homepage | ❌ v1 (breaks one file per surah); ✅ later for repeat and memorization |
| **King Fahd Complex** (KFGQPC) | Official but small; its app ships 5 reciters | Ḥafṣ | Downloads | Inside its own app | No API | Licence per item | ❌ Authority, not a catalog |
| **Internet Archive** | Very large | Mixed | Mixed | None | No key | Rights vary | ❌ Metadata too inconsistent |
| Assabile, TVQuran, Quran Central | Large | Some | — | — | No public API found | — | ❌ Would need scraping |

### Findings that change the picture

- **Quran Foundation audio sits on QuranicAudio's servers.** Its QDC chapter files are served from `download.quranicaudio.com/qdc/...`. QF's 2026-11-20 developer terms cover audio on that host, which conflicts with QuranicAudio's own "personal use only" note. Ask QF which applies before using either.
- **The legacy `api.quran.com/api/v4` still answers without a key.** QF's migration guide moves everyone to authenticated Content APIs. No sunset date was found. Do not build on the legacy host.
- **Timing does not transfer between sources.** QUL lists Maher al-Muaiqly's surah recitation (resource 405) "With segments". MP3Quran has no timing for his edition 102. QUL's timings describe Tarteel's copy of the recording, so [TECH.md](../TECH.md)'s revision rule forbids applying them to MP3Quran's file. That changes only if the two files are proved identical by checksum or exact duration, which is a quick test and not yet done.
- **MP3Quran already carries live audio.** `/api/v3/live-tv` returns HLS streams for the Saudi Quran channel (Makkah) and the Sunnah channel (Madinah). `/api/v3/radios` lists 177 continuous reciter stations. Every Tilawa engine plays HLS natively: AVPlayer, ExoPlayer, Windows `MediaPlayer` and GStreamer.

```text
timing depth ▲
  word-level │  Quran Foundation (14)     QUL (~59, self-hosted audio)
  ayah-level │  MP3Quran (115 of 299)  ◄── Tilawa today
  none       │  Al Quran Cloud (190)      QuranicAudio (177)
             └──────────────────────────────────────────► catalog + riwayat
```

## Listening experience roadmap

Ordered by value against cost, within the product's calm, no-gimmicks principles. None of this is v1 scope until [PRODUCT.md](../PRODUCT.md) adopts it.

**Free with the current source**

1. **Live audio from Makkah and Madinah** through `/live-tv`.
2. **177 reciter radio stations** through `/radios`: continuous listening with no choices to make.
3. **Other riwayat of this surah.** MP3Quran's 20 riwayat are unmatched. A quiet "also in Warsh / Qālūn" link from the player would be unique to Tilawa.

**Cheap native wins**

4. **Preload the next surah** so transitions are near-instant: `AVQueuePlayer`, or ExoPlayer's playlist.
5. **Sleep timer**: after N minutes or at the end of the surah, with a fade-out.
6. **Playback speed** from 0.75× to 1.5× with pitch preserved (`audioTimePitchAlgorithm` on Apple). Useful for review.
7. **CarPlay, Android Auto, AirPlay and Chromecast.** Android Auto comes almost free with T4's Media3 session. CarPlay needs Apple's audio entitlement.

**Larger, already in Later features**

8. **Offline downloads.** The biggest reliability gain for travel, commutes and Hajj.
9. **Repeat an ayah or range N times** for memorization. Surah files plus the 115 timing maps can loop `[start, end)` without ayah files, so the one-file-per-surah rule holds.
10. **Word-level highlighting** when the reader returns. That is the moment to add the Quran Foundation token broker, not before.

Skipped: a fallback CDN mirroring MP3Quran. Different files are different recordings and break timing. Add one only if outages show up in practice.

## Method

Each catalog was fetched directly and counted; terms pages were read on 29 November 2026.

```bash
curl -s "https://www.mp3quran.net/api/v3/reciters?language=eng"
curl -s "https://www.mp3quran.net/api/v3/riwayat?language=eng"
curl -s "https://www.mp3quran.net/api/v3/ayat_timing/reads"
curl -s "https://www.mp3quran.net/api/v3/radios?language=eng"
curl -s "https://www.mp3quran.net/api/v3/live-tv?language=eng"
curl -s "https://api.qurancdn.com/api/qdc/audio/reciters"
curl -s "https://api.quran.com/api/v4/resources/recitations"
curl -s "https://api.quran.com/api/v4/chapter_recitations/7/1?segments=true"
curl -s "https://quranicaudio.com/api/qaris"
curl -s "https://quranicaudio.com/api/sections"
curl -s "https://api.alquran.cloud/v1/edition?format=audio"
curl -s "https://everyayah.com/data/recitations.js"
curl -s "https://qul.tarteel.ai/resources/recitation"
```

Not verified: Quran Foundation's published rate limits, everyayah.com subpage terms, KFGQPC's full recitation list, and whether QUL's Maher file matches MP3Quran's. [Codex's report](codex-quran-audio-research.md) covers further sources not probed here: Itqan, Way2Quran, GlobalQuran and Quranic Universal Audio.

## Sources

- [MP3Quran API](https://www.mp3quran.net/eng/api)
- [Quran Foundation migration guide](https://api-docs.quran.foundation/docs/quickstart/migration/) · [Developer terms](https://api-docs.quran.foundation/legal/developer-terms/) · [Chapter audio endpoint](https://api-docs.quran.com/docs/content_apis_versioned/4.0.0/chapter-reciter-audio-file/)
- [QUL recitations](https://qul.tarteel.ai/resources/recitation) · [QUL FAQ](https://qul.tarteel.ai/faq) · [QUL end-to-end tutorial](https://qul.tarteel.ai/docs/tutorial-recitation-end-to-end)
- [QuranicAudio about](https://quranicaudio.com/about)
- [Al Quran Cloud terms](https://alquran.cloud/terms-and-conditions)
- [EveryAyah](https://everyayah.com/)
- [King Fahd Complex](https://qurancomplex.gov.sa/en) · [KFGQPC app](https://apps.apple.com/app/id1616321992)
- [quran_android](https://github.com/quran/quran_android)
- [Makkah Live](https://makkahlive.net/en/radio)
