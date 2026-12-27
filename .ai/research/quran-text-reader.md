# Ship one matched Quran text–font pair

Research snapshot of 24 December 2026, extended on 25 December with the ITQAN community threads, the findings digest and the delivery steps. It is the one file for what was found, what is decided and what to do next, and it replaces the display survey of 13 September, the earlier reader study and its technical plan. Sizes, versions and licence terms were read on those dates and will drift. The King Fahd Complex terms come from archived pages, Reddit could not be read, and no pairing had been rendered on Tilawa's five text stacks when the research was written. The reader was then built on all five platforms on 25 December; the [delivery steps](#delivery-steps) hold the results. [Product definition](../PRODUCT.md) · [Roadmap P5](../ROADMAP.md#p5-focused-listening-and-reading)

Tilawa should add Quran text as bundled Unicode text drawn by one bundled Quran font in a native list with one row per ayah, and the choice that decides correctness is the text–font pair, not the rendering technology. Each digital Quran text is encoded for a particular font: sukun, the silent-letter ring, open tanween and ayah numbers sit on different code points in Tanzil, King Fahd Complex (KFGQPC) and Quran.com data, so a mismatched pair shows plausible but wrong marks instead of missing glyphs. The recommended pair is the **KFGQPC Hafs verse-level text with KFGQPC's own Uthmanic Hafs font**, both unmodified and taken from the same official package. Quran Foundation calls this pairing the quickest setup, it reproduces the Madinah print's signs without per-platform font features, and it costs **about 1.6 MB** against 46–198 MiB for per-page glyph fonts or 18–125 MB for page images. If the licence check or a five-platform rendering spike fails, the fallback is Tanzil Uthmani 1.1 with an OFL font (Amiri Quran, or Scheherazade New), which has cleaner licences but draws sukun and the silent-letter ring alike. Highlighting the current ayah as a row background avoids the best-documented bug in this field, which is mid-word styling breaking Arabic shaping. Two cautions apply. No pairing was rendered on Tilawa's five text stacks in this research, and the text Tilawa already bundles matches Quran.com's `text_uthmani` encoding with no recorded upstream, so it should not go on screen as it stands. Fixed-page Mushaf layouts, tajweed colours, IndoPak script, non-Hafs texts, search and copy all wait until the plain reader proves useful.

## Findings at a glance

The sections after the delivery steps hold the evidence for each row.

| Finding | Consequence |
|---|---|
| The leading apps keep a plain Unicode text beside their page-exact Mushaf. Page images and per-page fonts cost 18–198 MB per edition and exist only to reproduce a printed page. | Draw Unicode text with one bundled font in a native list, one row per ayah. No web view, page images or custom renderer. |
| Each published text is encoded for one font. A mismatch draws wrong marks with no missing glyph. | Choose text and font as a pair. First choice: the KFGQPC Hafs verse text with its Uthmanic Hafs font, both unmodified from the same package. Fallback: Tanzil Uthmani 1.1 with Amiri Quran. |
| Tilawa's bundled text matches Quran.com's `text_uthmani` and has no recorded publisher. Quran Foundation's terms forbid a bundled copy. | Replaced with the KFGQPC pair on 25 December. No app displayed verse text before, so the swap itself changed nothing a listener saw. |
| The Complex's site has been unreachable outside Saudi Arabia since about June 2026. | Take the package from ITQAN's mirror or the community archive, verify it against the Complex's published checksum and read the terms that ship inside it. |
| The font's terms allow free use and distribution but no modification. | Ship the original TTF. No subsetting, format conversion or glyph fixes. |
| The KFGQPC text reuses code points for sukun and open tanween. | The display string is never spoken, searched or copied. Screen readers get the dataset's plain-spelling text. |
| The KFGQPC text ends each ayah with a no-break space and one repurposed code point that the font draws as the numbered marker. | No custom ayah medallion. A font that fails to load shows wrong ligatures, so font loading must fail loudly. |
| Styling part of an Arabic word breaks shaping on several toolkits. | Mark the whole ayah only. Word tracking stays permanently excluded. |
| The shared core already returns a surah's verses (`verses`), the ayah at a playback position (`ayahAt`) and whether a recording's text is compatible (`TextAvailability`). All five apps already poll `ayahAt` for the player lens. | The work is one text and font change, one small shared guard and five native views. |
| Verse counts and boundaries differ by riwayah. | Hafs recordings only. Every other recording stays audio only. |
| Nobody has rendered this pair on CoreText or DirectWrite. ITQAN developers report defects in mid-word madd and the dagger alef, and missing marks on iOS when a line does not take its full height. | The reader now draws the pair on all five toolkits, and its captures show no defect. A fluent reader's comparison with print is still open. |
| Unicode normalisation rewrites most ayat. | Pin the files by hash and never normalise them. |

Two earlier results are withdrawn. A three-font comparison of 16 December drew Tilawa's current text in every font, so its KFGQPC column showed a mismatched pair. An earlier technical plan added an audio-checksum manifest, snapshot types, occurrence indexes and a separate appearance setting. None of them is in this plan.

## Decisions

Settled by the owner:

- **Whole ayat, no word tracking** (14 December).
- **The highlight trusts the lens** (25 December). The reader highlights an ayah exactly when the player lens already shows one, with no new verification. The [timing decision](../decisions/timing-compatibility.md#synchronized-reading) records this. Add proof tying a timing map to the exact audio if a provider is ever caught replacing audio under a timing map.

- **Lyrics focus, centred, on the app surface** (25 December). The listener can switch the fading off. The reader opens the way the queue does, from player mode on phones and as a side panel on desktop. See [Chosen design](#chosen-design).

- **Build it now** (25 December). The owner scheduled steps 3 to 7 ahead of P11 and T8.

Open, for the owner:

1. **Accept the reader** on each platform, from the captures or the apps.
2. **Where a mistake is reported.** The Report a Mistake link opens a new issue on the project's public GitHub repository, which needs a GitHub account. An email address or a form would reach more listeners.
3. **One panel at a time on desktop.** The reader and the queue share one slot, so opening one closes the other.

## Chosen design

Chosen by the owner on 25 December 2026 from three variations. The study `design/explorations/reader-02-chosen.html` draws it with the real pair from step 1 embedded. Rebuild it with `python3 design/explorations/reader_chosen.py`. Both files are git-ignored, like the pair.

- **Lyrics focus.** The recited ayah is in full ink. The other ayat are faded and softly blurred, more with distance. Before the first ayah of a timed recording, the basmalah is in focus and every ayah is faded. Surahs 1 and 9 have no basmalah row, so there nothing fades until ayah 1 starts. Blur is a per-row effect on five toolkits. Fade without blur under Reduce Transparency and high contrast.
- **The fading can be switched off.** The switch sits with text size and is on by default. With it off, every ayah is in full ink and a small accent dot before its first word marks the recited ayah. Browsing looks the same, so the listener can read ahead.
- **Centred text on the app surface.** No Mushaf paper.
- **Phones open it from player mode, like the queue.** A reader button joins the queue button in player mode. The reader rises as a panel inside the stage while the mini player returns as the header, and the header returns to player mode. The stage is dark in both appearances, so the phone reader is too.
- **Desktop opens it as a side panel, like the queue.** A reader button sits beside the queue button in the macOS toolbar, the Windows title bar and the Linux header. The panel takes the queue's slot and width, 270 to 420 points on macOS, and follows the app's light or dark appearance. The reader and the queue share the slot, so only one shows at a time. Text sizes match the phone's.

Tinted row and Fade and rule were shown and not chosen.

## What every design keeps

- **Enter and leave.** The reader opens the way the queue does, from player mode on phones and as a side panel on desktop. There is one playback session. Opening, scrolling, resizing or closing the reader never changes the queue or the position. Back, collapse or Escape returns to the control that opened it.
- **Follow.** The current ayah stays in view, centred when it fits. An ayah taller than the viewport starts at its first line. Pause holds the current ayah.
- **Browse.** Any manual scroll suspends following and shows **Return to recitation**, which only scrolls. Touching text never seeks.
- **Gap or intro.** Before the first ayah the reader shows the top of the surah, so a surah that starts again scrolls back to it. The silence between two ayat keeps the last recited ayah, and the scroll position holds. Real timing leaves a silence after almost every ayah (277 of 285 boundaries in Al-Baqarah for recording 123, about 0.3 s each), so clearing the highlight there made the fading blink at every ayah. The rule is the ayah whose recitation started last, taken from the playback position by the shared core (`recitedAyahAt`), so a seek, a repeat and a reader opened in a silence all land on the right ayah.
- **No valid timing.** The same text with no highlight and no Return button.
- **Not a compatible Hafs recording.** No reader entry. The recording is audio only, and Hafs text is never shown under another riwayah.
- **Basmalah.** A separate unnumbered row at the top, except in surah 1, where it is ayah 1, and surah 9, which has none. Its text is ayah 1:1 without the marker. It is in focus until ayah 1 starts.
- **Track change.** Clear the text and highlight, then load the new surah at its position.
- **Text.** One right-to-left paragraph per ayah, even in the English interface. Loose line height that scales with the text size. No letter spacing, synthetic bold or justification. The ayah marker comes from the font.
- **Settings.** Text size and the fading switch, both kept on the device. They open from the text button as a panel that stays open: a five-stop slider with a small and a large letter at its ends, each a button that moves it one stop, above the switch. Text size is independent of the app's text size. Light and dark follow the app on desktop. The phone reader sits on the player stage, which is always dark.
- **Accessibility.** Each row is one element labelled with the ayah number and the plain-spelling text, tagged as Arabic. Focus never moves on its own. Reduce Motion removes the scroll animation.
- **Credits.** A line after the last ayah names the King Fahd Complex, the package and its year, with a Report a Mistake link.

## Delivery steps

Each step ends at a gate. Steps 1 to 6 are done. Step 7 has open checks. Steps 3 to 7 are on the `feat/quran-reader` branch.

### 1. Get and verify the pair

Done on 25 December 2026. The gate passed.

| Item | Result |
|---|---|
| Package | `UthmanicHafs_v2-0.zip`, the Complex's "Unicode Uthmanic Font (Hafs Narration)" from its developer platform. Data version 2.0, update 13.0, last modified 19 September 2023. Downloaded from the [community archive](https://github.com/quran-ws/kfgqpc-resources), because the Complex's site timed out. |
| Checksums | MD5 `cf6841aea5b1d1fd70d032b43ff08278`, SHA-1 `36ea5ab0d7ea1702f17ff43f9b50924cccd77ebf`, SHA-256 `a7b0e5591945712ec5e4d6142938ae4d1e9b49bdc89dff06222789bfebdfd72c`. The MD5 and SHA-1 equal the values on the Complex's own developer page as captured on 7 September 2025 ([KFGQPC developer platform, archived](http://web.archive.org/web/20250907020432/https://qurancomplex.gov.sa/en/techquran/dev/)). |
| Text | `hafsData_v2-0.json`, SHA-256 `d2960b3217962e7e4252abdcece67bea3d6b48271e4cd3af45bbbb2dd5c872ca`. 114 surahs, 6,236 ayat, and a plain-spelling `aya_text_emlaey` without diacritics for every ayah. |
| Font | `uthmanic_hafs_v20.ttf`, version 2.0, 795,444 bytes, SHA-256 `d560bbbc7a90a4f4d416d206a5ac48bd8a1ad00273d64d232f16ca54941bd041`. Its family name is `kfgqpc_hafs_uthmanic _script`, with a space before `_script`, and its PostScript name is `kfgqpchafsuthmanicscript-Reg`. |
| Coverage | No code point in the text is missing from the font's character map, checked with fontTools `getBestCmap()` ([fontTools](https://fonttools.readthedocs.io/en/latest/ttLib/ttFont.html)). |
| Terms | The font carries its licence in its name table. It grants "the rights to Use, Copy, Distribute" free of cost, and says the font "cannot be Sold, Modified, Altered, Translated, Reverse Engineered, Decompiled, Disassembled". The package holds no separate terms for the text. Its `read.me` lists only changes and columns. |
| Kept at | `design/explorations/reader-pair/`, which Git ignores, until step 3 moves the files into the app. |

The licence allows bundling the unmodified font while Tilawa is free of charge. A paid Tilawa would need the Complex's written approval.

Four results differ from what the research assumed:

- **The "smart devices" package is not Unicode text.** `kfgqpc_hafs_smart_4.zip` stores each ayah as Private Use Area glyph codes separated by right-to-left marks, so it means nothing without its font. It is rejected. The pair is the general Hafs package above.
- **The ayah marker is one repurposed code point, not digits.** Every ayah ends with a no-break space and the code point U+FC00 plus the ayah number minus one, taken from Arabic Presentation Forms-A. Without the font the marker shows as an unrelated ligature, and compatibility normalisation would destroy it. The 2022 release measured below used digits.
- **The text carries two more symbols.** The rub el hizb mark (U+06DE) opens 199 ayat and the sajdah mark (U+06E9) sits inside 15. Both stay, because the text ships unmodified.
- **The pair is about 2.9 MB, not 1.6 MB.** The display text is 1.36 MB, the plain-spelling text 0.73 MB and the font 0.80 MB, before compression.

**Fallback, if step 3 fails:** Tanzil Uthmani 1.1, downloaded directly without the sequential-tanween option, with Amiri Quran.

### 2. Show design variations and let the owner choose

Done on 25 December 2026. The owner's reference is a lyrics-style phone view. The current ayah is in full ink with the font's marker, the other ayat are faded and blurred, and the text sits on a plain surface above a mini player.

A study drew three variations with the real pair, for a phone and a desktop window, in light and dark, while following, while browsing and with no timing. The owner chose Lyrics focus. [Chosen design](#chosen-design) records the choice, and the other two variations are deleted from the study.

### 3. Land the text and font behind a rendering check

Done on 25 December 2026, except the comparison with print.

- `Tilawa/scripts/import_quran_text.py` verifies the publisher's JSON by hash and rewrites `quran_text.json` and `QuranTextData.kt` with the display text, byte for byte, and the plain-spelling text for each ayah.
- The manifest in `LocalQuranTextSource.kt` names the publisher, package, version, checksum, download date and terms. The text edition is now `kfgqpc-hafs-v2.0`.
- `check_content.py` pins the text and every copy of the font in the tree.
- The font and its notice are in `design/fonts/` and bundled in all five apps. Debug builds fail or log when the font does not load.

Two things differ from the plan:

- **`quranFontPrimary` in `tokens.json` is unchanged.** It styles Arabic names today, so each app references the reader font directly, the way it references the surah-name font.
- **No debug screens.** The reader itself was captured on all five platforms, including 2:282 at the largest text size. No capture shows a missing glyph, a clipped mark or a fallback font. Nobody has compared the captures with a printed Madinah Mushaf, so the gate below is still open.

**Gate, open:** a reader fluent in Quranic Arabic compares the hard cases with the print on all five platforms. The hard cases are 2:282 for length, 2:2 for open tanween, 19:1, the sajdah ayah 32:15, the markers for ayat 1, 99 and 286, a mid-word madd, a dagger alef and a shadda with kasra. If a platform misdraws a mark, repeat steps 1 and 3 with the fallback pair and accept its round sukun.

### 4. Add the shared guard

Done on 25 December 2026. The gate passed.

- `QuranLibrary.readerText(track)` returns the basmalah row and the surah's verses, display and plain, only when the track's text is verified, and nothing otherwise. No app can show text under an incompatible recording.
- It takes the track the app already loaded for playback, so it never touches the network and hands over one surah at a time.
- One shared test covers the guard. Both interop smoke suites round-trip all 286 rows of Al-Baqarah, on macOS, Windows and Linux.
- The focus uses `recitedAyahAt`, the ayah whose recitation started last, beside the lens's `ayahAt`. One shared test covers an intro, a gap, a repeated ayah and the ending.
- Only the provider's own riwayah id vouches for the text. A riwayah guessed from a recording's name shows in the catalog and gets no text.
- The reader binds each ayah marker to its last word. The publisher's text does that with a no-break space in every ayah but 2:286, and the bundled text stays verbatim.

### 5. Build the macOS reader

Built on 25 December 2026. The owner's acceptance is open.

The reader is a side panel in the queue's slot, with a reader button and a text menu in the toolbar. Checked in the running app, in an isolated profile, in light, dark and Arabic: following, the fading switch, browsing by mouse wheel and Return to Recitation, 2:282 at the largest and smallest sizes, At-Tawbah, a gap between two ayat, a new surah, a recording without timing and a Warsh recording.

### 6. Port to iOS, Android, Windows and Linux

Built on 25 December 2026 on the same branch as macOS, not one pull request per platform, because the four ports ran side by side. Each was run in the real app. The [parity log](../verification/parity.md#read-along-reader-2026-12-25) holds the evidence.

| Platform | Where the reader lives | Notes |
|---|---|---|
| iOS | A panel in the Now Playing stage, from a button beside the queue button. Also on iPad, where lines stop at 600 points. | Simulator only. |
| Android | The same, in Compose, with the same line limit on tablets. | Emulator only. Blur needs Android 12. |
| Windows | A pane in the queue's slot, with its button in the title bar and the text menu in the pane's own header. | Fades without blur. |
| Linux | A pane in the queue's sidebar, with its button in the window's header and the text menu in the pane's own. | Works in the Flatpak. |

Known limits:

- **Phones after a relaunch.** A restored, paused session has no text until Play is pressed, because the text arrives with the track.
- **Long surahs on Windows and Linux.** Every ayah is a live row. Al-Baqarah takes about half a second to lay out when it opens or the text size changes.
- **Tab to the link under the text, on Windows and Linux.** Reaching Report a Mistake with Tab scrolls to the end of the text, which counts as browsing and shows Return to Recitation.
- **A resize while the reader is hidden, on Linux.** After the window narrows until the panel hides, the next open can show the wrong ayah with every row faded. Opening it again is correct.
- **Android has no screen for notices.** The font's notice ships in the app's assets beside the others.

### 7. Check parity and close

Partly done on 25 December 2026.

- [x] Review all five with 2:282 at the largest text size and the opening of At-Tawbah, in English and Arabic. Desktops in light and dark. The phone stage is always dark.
- [x] Add the credits line.
- [x] Update the [product definition](../PRODUCT.md), the roadmap and the [parity evidence](../verification/parity.md). The timing decision already records the owner's choice.
- [ ] Compare with a printed Madinah Mushaf (the gate of step 3).
- [ ] Listen to each platform's screen reader read a row. The labels were read from each accessibility tree, not heard.
- [ ] Run on a physical iPhone and a physical Android phone, and on a small phone.
- [ ] Check Reduce Motion and Reduce Transparency at runtime on each platform.

## Deferred

Display, credit and reporting are the whole feature. Everything below waits until the plain reader proves useful.

| Deferred item | Why it waits | What brings it back |
|---|---|---|
| Fixed-page Mushaf (layout tables, per-page fonts, images, kashida justification) | 46–198 MiB of fonts or a custom renderer; no platform justifier stretches letters | Demand from memorisers; DigitalKhatt's OFL fonts leaving 0.1.0 |
| Tajweed colours | Sub-word colour runs break shaping; annotations are tied to one exact text edition | A verified annotation set for the shipped text and a colouring method proven on all five stacks |
| Word-level highlighting | Already excluded for good; public word timings fail on 21–29 ayat per recitation | Nothing |
| IndoPak script | Its font bars distribution without written notice and its text uses Private Use code points | Written permission, or a mature OFL IndoPak font with matching text |
| Non-Hafs texts | Ayah totals and boundaries differ; verified text exists for eight riwayat only | Timing data numbered in each riwayah's own verse division |
| Search, copy and share | Need the plain-spelling text as a key, a citation format and a choice of which encoding leaves the app | The reader proving useful |
| Translations and tafsir | Separate licences and layout | The reader proving useful |
| Continuous paragraph flow and selection across ayat | Ties the highlight to text layout and needs custom hit-testing | A design that needs running text |

The word-timing defect count and the IndoPak font terms come from a QUL issue and the font file itself ([QUL #726](https://github.com/TarteelAI/quranic-universal-library/issues/726)) ([IndoPak font](https://verses.quran.foundation/fonts/quran/hafs/nastaleeq/indopak/indopak-nastaleeq-waqf-lazim-v4.2.1.ttf)).

A display survey of 13 September 2026 covered the page-exact approaches in more detail. It is folded into this file, and its pointers for the deferred work are kept here:

- **Layout tables.** QUL publishes 12 layouts with one row per printed line: `page_number, line_number, line_type, is_centered, first_word_id, last_word_id, surah_number`, about 9,046 rows for the 604-page Madinah Mushaf ([QUL: Mushaf layout](https://qul.tarteel.ai/docs/mushaf-layout)).
- **Per-page fonts.** QCF V1 follows the 1405H print, V2 the 1421/1423H print and V4 the 1441H print with tajweed colours built in as COLRv1 glyphs, packed into 47 files. All are Hafs only.
- **Vector pages.** [quranpedia/quran-svg](https://github.com/quranpedia/quran-svg) covers Hafs, Warsh, Qalun, Duri and Shu'bah with about 31,000 ayah polygons under CC BY 4.0, at ayah level only. [MushafDatabase](https://github.com/mushafdatabase/MushafDatabase-Ligature-Based-SVG) addresses words and marks for the 1441H print.
- **Justified text.** [DigitalKhatt](https://github.com/DigitalKhatt) stretches letters to fit Mushaf lines with a fork of HarfBuzz, which stock HarfBuzz and CoreText cannot do.
- **Tajweed colours.** Apps use pre-coloured page images, the QCF V4 colour fonts, or tajweed-tagged Unicode parsed into coloured spans. No general-purpose Unicode tajweed colour font exists ([quran-api #12](https://github.com/fawazahmed0/quran-api/issues/12)).
- **Closed-source apps.** Muslim Pro and Quran Majeed use Unicode text in one font as their main view. Ayat by King Saud University uses KFGQPC page images with Tanzil text beside them.

## Reflowing Unicode text costs 1.6 MB, while exact Mushaf pages cost 46–198 MiB or a custom renderer

Shipping apps put the Quran on screen in five ways. They differ by two orders of magnitude in asset size and by years of engineering effort, and only one of them reflows and resizes like ordinary text.

| Approach | Asset cost | Reflows and resizes | Copy, search and screen readers | Who ships it |
|---|---|---|---|---|
| Page or line images with a bounds database | 17.7–124.9 MB zipped per classic Madani width set, plus about 2 MB of bounds | No | Need a parallel Unicode text | Quran for Android, Quran for iOS |
| Per-page glyph fonts (QCF V1, V2, V4) | 46–93 MiB as WOFF2 or 90–198 MiB as TTF, per edition | Only by dropping the print line breaks | Need a parallel Unicode text | Quran.com web, Quran Companion, quran-desktop |
| Layout table, custom justified fonts and a canvas renderer | Small assets, large engineering | Within limits | Rebuilt by the app | Tarteel |
| Vector pages | 26 MB for the whole Mushaf | No | Need a parallel Unicode text | quran-engine |
| Unicode text with one Quran font | About 1.35 MB of text plus a 137–332 KB font | Yes | Native when the code points are standard | Text views of the Quran.com apps, mushaf-text |

The image and font sizes were measured from the public files on 24 December 2026 ([image sets](https://files.quran.app/hafs/madani/zips/images_1260.zip)) ([QCF font sets](https://github.com/quran/quran.com-frontend-next/tree/HEAD/public/fonts/quran/hafs)) ([Quran.com Uthmani text](https://api.quran.com/api/v4/quran/verses/uthmani)) ([Amiri 1.003](https://github.com/aliftype/amiri/releases/tag/1.003)). The remaining rows come from the projects' own descriptions ([Tarteel](https://tarteel.ai/blog/from-page-to-screen-rethinking-quran-rendering-for-the-digital-age/)) ([quran-engine](https://github.com/quran-ws/quran-engine)).

The leading apps pay the higher costs for one thing: exact reproduction of a printed Mushaf page. The two official Quran.com mobile apps have never drawn the Mushaf from text. Their maintainer confirmed in October 2025 that **"the apps are using images today"** ([quran_android #3405](https://github.com/quran/quran_android/issues/3405)), and the iOS app's 2.6.0 release of 28 July 2026 added the newer Madinah prints as per-line images, not as text ([quran-ios releases](https://github.com/quran/quran-ios/releases)). Quran.com's website uses 604 fonts per edition in which each glyph is a whole word ([QUL](https://qul.tarteel.ai/docs/glyph-based)). The stored "text" reuses about 190 presentation-form code points for different words on every page, so it means nothing without the right page font ([Quran.com `code_v1`](https://api.quran.com/api/v4/quran/verses/code_v1)). Tarteel replaced both with layout tables, custom fonts that stretch letters, and a Skia canvas. Its own account lists a six-month effort, a patched and rebuilt Skia, a Metal texture crash on ayah 2:282 and human proofreading of every page ([Tarteel](https://tarteel.ai/blog/from-page-to-screen-rethinking-quran-rendering-for-the-digital-age/)).

The case for those approaches deserves a fair hearing. Memorisers rely on a stable page, the Madinah layout has "no verse ever split across a page turn", and one team that tried text concluded that "serious Quran apps do not render the page as text" after "Android and iOS disagreed about the same string" ([Nedaa](https://nedaa.app/docs/building-a-quran-app/?utm_source=nedaa.dev&utm_medium=redirect)). Tarteel rejected plain text for the same reason: matching print layouts "requires distorting spacing or font size" ([Tarteel](https://tarteel.ai/blog/from-page-to-screen-rethinking-quran-rendering-for-the-digital-age/)). Every one of these objections concerns page-exact layout. None concerns a verse list that follows audio, which is the reader Tilawa plans.

The same apps also show what Tilawa needs, because each keeps a plain Unicode text beside its Mushaf. Quran for Android reads `quran.ar.uthmani.v2.db` for search, sharing and its translation view ([DatabaseHandler.kt](https://github.com/quran/quran_android/blob/main/app/src/main/java/com/quran/labs/androidquran/database/DatabaseHandler.kt)). Quran for iOS bundles the KFGQPC Hafs font for its text views ([QuranResources.swift](https://github.com/quran/quran-ios/blob/main/Domain/QuranResources/Sources/QuranResources.swift)). Quran.com shows Unicode `text_qpc_hafs` until each page font loads ([GlyphWord.tsx](https://github.com/quran/quran.com-frontend-next/blob/production/src/components/dls/QuranWord/GlyphWord.tsx)). Tarteel keeps a resizable "Quran Text" layout next to its fixed "Book" page, whose font size cannot change ([Tarteel help](https://support.tarteel.ai/en/articles/12414375-layout-options)). Quran Foundation's guidance draws the same line: **"Quickest setup: QPC Hafs (Unicode), no per-page font loading"**, with per-page fonts reserved for "dedicated Quran apps that can handle dynamic font loading" ([Quran Foundation font guide](https://api-docs.quran.foundation/docs/tutorials/fonts/font-rendering/)).

Page fidelity also carries costs that never end. Adding one newer Madinah print to Quran for Android took from October 2015 to July 2019 ([quran_android #575](https://github.com/quran/quran_android/issues/575)). Quran.com users call copying glyph text "difficult and, in many cases, impossible" ([Quran.com feedback](https://feedback.quran.com/feature-requests/p/please-bring-back-previousqurancom)). The accessibility issues of both mobile apps have stayed open since 2017 and 2020 ([quran-ios #131](https://github.com/quran/quran-ios/issues/131)) ([quran_android #1311](https://github.com/quran/quran_android/issues/1311)). One gap matters for Tilawa: the research found no open-source GTK4/libadwaita or WinUI Quran reader with an inspectable text pipeline, so two of the five targets have no precedent to copy.

## Two publishers verify the text, and the main API forbids bundling it

Almost every digital Quran text traces back to two primary publishers, Tanzil and the King Fahd Complex. The other sources are distribution channels or repackagings, and the largest API now rules itself out for an offline app.

| Source | What it offers | Terms | Fit for a bundled offline reader |
|---|---|---|---|
| Tanzil 1.1 (12 February 2021) | Six Hafs text types, downloadable without an account | CC BY 3.0 plus a verbatim-only notice, credit and a link to tanzil.net | Good |
| KFGQPC developer datasets | Verified Unicode text for eight riwayat, each with its own font and MD5/SHA-1 values | Free copying, distribution and commercial use; no modification, sale or misattribution of the font | Good, pending a check of the live terms |
| QUL (Tarteel) | 547 resources including 30 script exports, 26 fonts and 12 Mushaf layouts, as JSON or SQLite | Set per resource; a free developer account is needed to download | Good as a download channel |
| Quran Foundation API | OAuth2 content APIs that replace `api.quran.com` | No storage beyond one week, a sync every 7 days, no build-time bundle | Ruled out |
| Repackagers (fawazahmed0, risan, quranacademy) | Copies of Tanzil or KFGQPC text, some modified | Upstream terms still apply | Cross-checks only |

Tanzil's licence is the clearest of the set. It grants permission "to copy and distribute verbatim copies of this text, but CHANGING IT IS NOT ALLOWED", and requires that the source be clearly indicated with a link to tanzil.net and that the notice travel with the text ([Tanzil text licence](https://tanzil.net/docs/text_license)). One loose end remains: Tanzil's FAQ says its resources are available "for non-commercial purposes", while the licence allows use "in any website or application" ([Tanzil FAQ](https://tanzil.net/docs/faq)). Tanzil covers the Hafs narration only.

The King Fahd Complex is the only primary publisher of verified text beyond Hafs. Its developer platform lists Hafs, Shu'bah, Warsh, Qalun, Duri, Susi, Bazzi and Qunbul, each encoded for its own font, and a separate Hafs set for smart devices that "is used to display the Qur'anic text at the level of verses only" ([KFGQPC developer platform, archived](http://web.archive.org/web/20250907020432/https://qurancomplex.gov.sa/en/techquran/dev/)). The Hafs records also carry `aya_text_emlaey`, an ordinary-spelling text "used for search purpose". The font's usage clause makes it "available for copying, distribution and usage free of charge in the personal, commercial and all individual fields", bars anyone from reprogramming, modifying or selling it, and requires that it not be attributed to another party ([KFGQPC Hafs font page, archived](https://web.archive.org/web/20240915185236/https://fonts.qurancomplex.gov.sa/wp02/en/%d8%ad%d9%81%d8%b5/)). Three uncertainties follow. The Complex's sites did not answer from the research network on 24 December 2026, so these terms come from archived copies. No licence text specific to the datasets was found beside the font clause. Version labels are inconsistent across the Complex's own pages, so the package name, checksum and download date are the only reliable identifiers.

QUL is a catalogue, not a licensor. Its downloads "need a free account", which is a one-time developer step and not something a Tilawa user ever sees ([QUL resource 312](https://qul.tarteel.ai/resources/quran-script/312)). Licence labels vary by resource: the KFGQPC Hafs script carries "KFGQPC font licence", and a maintainer said on 21 December 2026 that most resources are CC BY 4.0 ([QUL issue 1239](https://github.com/TarteelAI/quranic-universal-library/issues/1239)).

The Quran Foundation API does not fit a privacy-first app without a backend. Its unauthenticated endpoints were deprecated on 1 December 2026 in favour of OAuth2 client credentials whose secret must stay on a server ([migration guide](https://api-docs.quran.foundation/docs/quickstart/migration/)). The Developer Terms updated on 20 November 2026 forbid caching content "longer than 1 week", make Content Sync "the only permitted path" to an offline copy with a sync "at least every 7 days", and state that this allowance "does not itself authorize distributing a prepackaged database or build-time bundle" ([Developer Terms](https://api-docs.quran.foundation/legal/developer-terms/)).

Two facts about the texts themselves shape the design. First, **verse numbering changes with the riwayah**. The KFGQPC datasets hold 6,236 ayat for Hafs and Shu'bah, 6,214 for Warsh and Qalun, 6,217 for Duri and Susi, and 6,220 for Bazzi and Qunbul. Fifty of 114 surahs differ between Hafs and Warsh, and equal totals do not mean equal boundaries ([KFGQPC data mirror](https://github.com/thetruetruth/quran-data-kfgqpc)). A Hafs text cannot sit under a Warsh recording, and Hafs-numbered timings cannot drive a Warsh text. Second, every source revises its text. Tanzil 1.1 changed words in 12:39 and 12:41 "to match the Medina Mushaf" thirteen years after 1.0 ([Tanzil updates](https://tanzil.net/updates/)), and a KFGQPC update removed stray spaces "in 43 places" ([KFGQPC developer platform, archived](http://web.archive.org/web/20250907020432/https://qurancomplex.gov.sa/en/techquran/dev/)). Pinning an exact file by hash, which Tilawa's `check_content.py` already does, is the right control. Unicode normalisation must never touch the text: NFC rewrites 5,722 of 6,236 KFGQPC Hafs ayah strings ([KFGQPC Hafs v18 JSON](https://github.com/thetruetruth/quran-data-kfgqpc/blob/main/hafs/data/hafsData_v18.json)), and Unicode's own mark-ordering algorithm "is not intended or expected to be applied to stored text" ([UAX #53](https://www.unicode.org/reports/tr53/)).

## Each text is encoded for one font, so the pair is the real decision

The published texts disagree on which code points carry the signs that make Uthmani script distinctive. Tanzil and Quran.com's `text_uthmani` write sukun as U+0652 and the silent-letter ring as U+06DF. The KFGQPC text writes sukun as U+06E1 and reuses U+0652 for the silent-letter ring, 3,988 times. For open tanween the KFGQPC text repurposes U+0657, U+065E and U+0656, whose Unicode names are inverted damma, fatha with two dots and subscript alef, 2,901, 1,807 and 1,935 times ([Quran.com `text_qpc_hafs`](https://api.quran.com/api/v4/verses/by_chapter/2?fields=text_qpc_hafs&per_page=300)). Unicode added proper open-tanween characters at U+08F0–U+08F2 in 2012 ([Arabic Extended-A](https://en.wikipedia.org/wiki/Arabic_Extended-A)), but neither publisher's measured text uses them. The measurements used the Complex's 2022 Hafs release, and whether its 2023 dataset changed these code points was not verified, which is one more reason to take text and font from the same package. The KFGQPC text also ends every verse with a no-break space and Arabic-Indic digits, which its font turns into the ornate ayah marker.

Shaping every pairing across the whole Quran with HarfBuzz 15 shows what a mismatch looks like. Tanzil-style text in the KFGQPC font draws each U+06DF as a 13-contour ornament that takes its own space on the line, and every sukun as the closed "silent" ring ([UthmanicHafs Ver18](https://verses.quran.foundation/fonts/quran/hafs/uthmanic_hafs/UthmanicHafs1Ver18.ttf)). KFGQPC text in Amiri Quran leaves 1,807 glyphs missing. Tanzil-style text in Amiri Quran, Scheherazade New or Noto Naskh has no missing glyph, yet sukun and the silent-letter ring come out as near-identical circles and open tanween is not distinguished ([Scheherazade New 4.500](https://github.com/silnrsi/font-scheherazade/releases/tag/v4.500)). The popular AlQuran.cloud `quran-uthmani` edition carries Tanzil's optional sequential-tanween encoding, which only the me_quran font ligates and every other font shows as stray small meems ([Tanzil: me_quran](https://tanzil.net/docs/me_quran_font)). Tanzil offers me_quran for personal and non-commercial use only. KFGQPC's Uthman Taha Naskh, despite its name, has no glyph for alef wasla or any Quranic annotation mark ([qpc-fonts](https://github.com/mustafa0x/qpc-fonts)).

Developers hit this constantly. A Flutter package author warns that "a sukun is `U+06E1` here and `U+0652` there" and that tajweed offsets built on Tanzil text slide "onto the wrong letters" over KFGQPC text ([mushaf_text](https://pub.dev/packages/mushaf_text)). A developer who paired the Hafs font with the wrong Quran.com field got no field-to-font answer from the Quran for Android maintainers ([quran_android #3387](https://github.com/quran/quran_android/issues/3387)). Arabic Wikipedia rated its own mismatch high priority in 2022 because it changed how words read ([Wikimedia T301871](https://phabricator.wikimedia.org/T301871)).

Four pairings render without missing glyphs or nearly so, and they trade authority, open licences and the Madinah look against each other.

| Pairing | Missing glyphs, whole Quran | Madinah-style sukun and open tanween | Licences | Main risk |
|---|---|---|---|---|
| KFGQPC Hafs text + KFGQPC Uthmanic Hafs font (242 KB) | 0 | Yes | Free to use, copy and distribute; no modification or sale; not open source | Re-purposed code points, so copy, search and screen readers need a second plain text |
| Tanzil-style text + Amiri Quran (137 KB) or Scheherazade New (332 KB) | 0 | No | CC BY 3.0 verbatim; SIL OFL | Looks unlike the Madinah print |
| Community Unicode-standard text (quranacademy, nuqayah) + Amiri Quran or Scheherazade New | 0 | Yes | SIL OFL fonts; the text alters Tanzil's | An unreviewed derivative of a text whose licence forbids changes |
| Tanzil-style text + DigitalKhatt New Madina 0.1.0 | 2 | Sukun yes, open tanween no | CC BY 3.0 verbatim; SIL OFL | A font released on 25 November 2026 with open review items |

The rows rest on measured coverage and each project's stated terms ([Amiri 1.003](https://github.com/aliftype/amiri/releases/tag/1.003)) ([quranacademy/quran-text](https://github.com/quranacademy/quran-text)) ([DigitalKhatt fonts 0.1.0](https://github.com/DigitalKhatt/typesetting/blob/HEAD/releases/fonts-v0.1.0.md)).

Tilawa's current bundle sits in the second row. A check of the worktree for this report found that `Tilawa/shared/src/commonMain/resources/quran_text.json` (114 surahs, 6,236 ayat, 1,730,314 bytes) matches Quran.com's `text_uthmani` on every sign counted: U+0652 ×37,148, U+06DF ×3,988, U+0653 ×5,376, U+0640 ×6,736, U+06ED ×99 and U+06E2 ×510, with no U+06E1, no U+08F0–U+08F2 and no ayah numbers ([Quran.com Uthmani text](https://api.quran.com/api/v4/quran/verses/uthmani)). Its manifest in `LocalQuranTextSource.kt` reads "exact upstream resource not recorded". That is enough for counting ayat and validating timing. It is not enough for display, where the community expects a named, verified source.

Judged on coverage and licence alone, the third row wins, and the font measurements behind this report ranked it first. This report ranks it lower, for one reason: the text is a community rewrite of Tanzil, no review by a Mushaf authority was found, and Tanzil's licence forbids changing its text. Provenance outweighs licence openness for this content, because users and regulators treat any deviation as an error in the Quran itself. That leaves the KFGQPC pair as the only option that combines a primary publisher, a font built for that exact encoding, and the Madinah print's signs without per-platform OpenType feature settings. Its two costs are real. The font licence is free but not open: Wikimedia declined the font in 2023 on those grounds, and a licence database catalogues it as "Proprietary Free" ([ScanCode LicenseDB](https://scancode-licensedb.aboutcode.org/kfgqpc-uthmanic-script-hafs.html)). Tilawa must therefore ship the original TTF untouched, with no subsetting or format conversion, and take it from the Complex's own package, since Quran Foundation ties bundling of its CDN copy to an active developer account ([Quran Foundation font terms](https://api-docs.quran.foundation/legal/mushaf-fonts-and-images/)). The non-standard code points mean the display string must not be what a screen reader speaks or what search matches, which is what the dataset's `aya_text_emlaey` column is for.

## Whole-ayah rows with a background highlight avoid the bugs others report

### One virtualised row per ayah fits every toolkit

A lazy list with one row per ayah is the shape all five toolkits support directly. The highlight becomes a row background, only two rows change when it moves, and scrolling uses each platform's scroll-to-item call. SwiftUI's `ScrollPosition` is available at Tilawa's minimum OS versions and reports `isPositionedByUser`, which is the signal for pausing follow-scroll ([Apple: ScrollPosition](https://developer.apple.com/documentation/swiftui/scrollposition)). GTK offers `gtk_list_view_scroll_to` since 4.12 ([GTK: ListView.scroll_to](https://docs.gtk.org/gtk4/method.ListView.scroll_to.html)). WinUI's `TextBlock` "provides better text rendering performance than RichTextBlock" for one paragraph per row ([Microsoft: TextBlock](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.textblock?view=windows-app-sdk-2.0)). The largest surah is 286 rows, which is small for any virtualised list.

Three platform behaviours fail silently and need explicit handling. Each platform finds a bundled font by a different key, and a wrong key falls back without an error: on Apple platforms, "if SwiftUI can't retrieve and apply your font, it renders the text view with the default system font instead" ([Apple: custom fonts](https://developer.apple.com/documentation/swiftui/applying-custom-fonts-to-text)). Compose's downloadable fonts work only through Google's provider, so bundling is the only private option ([Android: fonts](https://developer.android.com/develop/ui/compose/text/fonts)). On Linux, `pango_font_map_add_font_file` registers a file directly from Pango 1.56 ([Pango](https://docs.gtk.org/Pango/method.FontMap.add_font_file.html)). Right-to-left layout must be forced on the reader, because WinUI's `FlowDirection` "is not set automatically based on the user's selected display language" ([Microsoft: FlowDirection](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.frameworkelement.flowdirection?view=windows-app-sdk-2.0)). Line height must stay loose and scale with font size. SIL states it "cannot make the line spacing tighter without experiencing 'clipping'" of stacked marks ([SIL](https://software.sil.org/scheherazade/faq/)), Quran Foundation's examples use a line height of 2 to 2.5 ([font guide](https://api-docs.quran.foundation/docs/tutorials/fonts/font-rendering/)), and Android 15 turned on a mode in which "the vertical metrics in the font are completely ignored" ([Simon Cozens](https://simoncozens.github.io/android-clipping/)).

Timing practice is settled, and Quran for Android's playback service is the reference. It stores one start time per ayah with a slot for the basmalah and an end sentinel, ignores boundary changes within 150 ms, and schedules its next check for the next boundary divided by playback speed instead of polling ([AudioService.kt](https://github.com/quran/quran_android/blob/main/app/src/main/java/com/quran/labs/androidquran/service/AudioService.kt)). Sources disagree on the basmalah. MP3Quran's timing returns an explicit ayah 0 ([MP3Quran timing](https://mp3quran.net/api/v3/ayat_timing?surah=2&read=5)), while Quran.com's API folds the basmalah into verse 1 ([Quran.com audio API](https://api.qurancdn.com/api/qdc/audio/reciters/7/audio_files?chapter=2&segments=true)). The explicit ayah 0 matches Tilawa's rule that basmalah time must not highlight ayah 1. Public timing data needs validation before use: one QUL recitation has an ayah ending 53.9 seconds past the end of its audio file and 26 overlapping ayah boundaries ([QUL #791](https://github.com/TarteelAI/quranic-universal-library/issues/791)).

### Developers report mid-word styling and inherited defaults as the traps

The strongest agreement among developers is that styling part of an Arabic word breaks shaping. Flutter's engine "cannot take the preceding and following spans into account" ([flutter #73108](https://github.com/flutter/flutter/issues/73108)). A Compose developer found that "any mid-word `SpanStyle` color boundary breaks HarfBuzz script shaping for Arabic" and retreated to a WebView ([dev.to](https://dev.to/iredox10/solving-complex-arabic-script-tajweed-rendering-in-jetpack-compose-a-technical-deep-dive-3hc0)). Another team rejected WebViews at 20–50 MB of memory per verse and repainted clipped glyph boxes instead ([Codeiva](https://www.codeiva.com/updates/how-we-fixed-arabic-diacritic-rendering-in-a-flutter-quran-app-without-webview)). Tarteel patched Skia for the same class of bug. A whole-ayah background never puts a style boundary inside a word, so Tilawa's verse-level scope avoids the problem that consumed these teams. It is also what users prefer: Quran.com's font author conceded that a highlighted background "looks much better" than recolouring words ([Quran.com feedback](https://feedback.quran.com/feature-requests/p/highlighting-defeats-the-purpose-of-tajweed-coloring)).

The second lesson is to suspect inherited defaults before the font. A missing lam-alef ligature with the KFGQPC Hafs font on Flutter traced to Material 3's default letter spacing of 0.25 ([flutter #192891](https://github.com/flutter/flutter/issues/192891)). Evidence for Tilawa's desktop stacks is thin. No WinUI 3 report specific to Quran fonts was found, the GTK reports date from 2012 to 2019, and Unicode notes that the Windows text engine inserts "a dotted circle in combinations of certain Quranic marks" ([UAX #53](https://www.unicode.org/reports/tr53/)). All shaping measurements in this research came from HarfBuzz, which covers Android and Linux. CoreText and DirectWrite remain untested.

### Users and regulators expect a named source and read rendering bugs as text errors

Users report rendering defects as mistakes in the Quran. Tarteel answers such reports by asking for a screenshot and a photo of the same passage in a printed Mushaf ([Tarteel support](https://support.tarteel.ai/en/articles/12414515-there-is-a-tashkeel-translation-word-mistake-in-the-mushaf)). Muslim Pro tells users to compare with Tanzil and attributes device-only errors to the device's Arabic rendering ([Muslim Pro help](https://support.muslimpro.com/hc/en-us/articles/200189359-There-are-some-mistakes-in-the-original-text-and-or-the-translations-of-the-Quran)). Malaysia goes further: its Home Ministry said in February 2024 that Quran apps need certification under the Printing of Quran Text Act and that only one held it ([Malay Mail](https://www.malaymail.com/news/malaysia/2024/02/27/home-ministry-monitoring-local-quran-apps-in-market-says-only-one-approved-by-jakim-and-certified/120287)). Whether that affects Tilawa's distribution is a legal question this research cannot answer. The clearest etiquette complaint is advertising beside the text ([iPhoneIslam](https://iphoneislam.com/en/2026/01/when-the-holy-quran-becomes-a-commodity-in-app-stores/162954)), which an ad-free app already avoids.

Feature requests cluster around a few themes. Other qira'at are the most-voted reader request on Quran.com at 71 votes ([Quran.com feedback](https://feedback.quran.com/feature-requests?sort=top)). The tajweed-colour request on Quran for Android ran from 2014 to 2023 with 87 comments ([quran_android #439](https://github.com/quran/quran_android/issues/439)). Requests for IndoPak script and for larger Arabic text recur on the iOS tracker, the latter open since 2017 ([quran-ios issues](https://github.com/quran/quran-ios/issues?q=is%3Aissue+accessibility+OR+voiceover+OR+indopak+OR+font+OR+tajweed+sort%3Acomments-desc)). Users also attach to a print: a 2022 request asked Quran.com to restore its previous font, and the same complaint returned in 2026 ([quran.com-frontend-next #1319](https://github.com/quran/quran.com-frontend-next/issues/1319)). On accessibility, the best precedent is a small VoiceOver-first app that gives every ayah quick actions and offers the text without tashkeel for Braille displays ([Mus'haf — Accessible Quran](https://apps.apple.com/us/app/mushaf-accessible-quran/id6783968502)). No source documents how any screen reader pronounces fully vocalised Quran text, so that needs a test by ear on each platform. These findings come from issue trackers, feedback boards and support pages. Reddit could not be read at all, and no store-review analysis was retrievable.

## ITQAN developers reach the same pair and report where it breaks

This section was added on 25 December 2026 from ten of about twenty relevant threads on the [ITQAN community forum](https://community.itqan.dev). The posts are individual developers' experience, not an ITQAN position.

The forum's working advice matches the pairing rule. A member answering a request for a trusted text and a Hafs font says that a font of a given release needs the Quran data tied to it, because the data differs from one font to another ([ITQAN d/771](https://community.itqan.dev/d/771)). Members describe the King Fahd Complex as the most reliable source for the text and its fonts ([ITQAN d/491](https://community.itqan.dev/d/491)) and recommend it or Tanzil over third-party APIs ([ITQAN d/300](https://community.itqan.dev/d/300)).

The reports also show where the pair can fail. A developer who tried the available fonts on phones found that only the KFGQPC Hafs font worked well, with small defects in mid-word madd and the dagger alef that he fixed by editing the font ([ITQAN d/11](https://community.itqan.dev/d/11)). The font's terms rule that fix out for Tilawa, so both cases belong in the rendering check. On iOS a React Native developer saw glyphs of page fonts misplaced, another member traced missing marks in his screenshots to a line that did not take its full height, and he solved the problem in SwiftUI, where he could control the font's properties ([ITQAN d/80](https://community.itqan.dev/d/80)).

For an exact Mushaf page the forum prefers per-page fonts with a layout table, vector pages or images, and describes Unicode text as easy and searchable but not identical to the print ([ITQAN d/246](https://community.itqan.dev/d/246)). The same thread notes that elderly and non-Arab readers want resizable text while memorisers want the page, which supports deferring page layouts.

The Complex's site has been unreachable outside Saudi Arabia since about June 2026, and members report that VPNs and Saudi-hosted cloud servers fail as well ([ITQAN d/491](https://community.itqan.dev/d/491)). ITQAN mirrors the Complex's resources on its own [content platform](https://cms.itqan.dev/publisher/7). A [community archive](https://github.com/quran-ws/kfgqpc-resources) keeps each file's original URL, metadata and checksums, and a member reports its Uthmanic Hafs record as `UthmanicHafs_v2-0.zip` with an MD5 that matches the Complex's published value ([ITQAN d/772](https://community.itqan.dev/d/772)). This research confirmed that the archive exists but did not open that record, and did not check how version 2.0 relates to the 2022 release measured above. The live terms therefore cannot be read from outside the Kingdom, and the terms inside the package are the ones to rely on.

Three practices recur. Members pin a text by hash, publish how it was serialised and never normalise it, and one thread's count of 6,736 tatweels in Quran.com's `text_uthmani` equals the count found in Tilawa's bundle ([ITQAN d/1162](https://community.itqan.dev/d/1162)). They keep a plain-spelling text beside the display text for search and screen readers. They take timing from the same recording, since a matching reciter name is not enough, and test a short surah including the basmalah and the ends of ayat before going further ([ITQAN d/968](https://community.itqan.dev/d/968)).

## Conclusion

The research reorders the decision. The natural first question is which font to bundle, but the font follows from the text, and no option offers authority, an open licence and the Madinah print's signs together. The open-licensed fonts draw those signs correctly only over a community text that no authority has reviewed. The reviewed texts come either with a restricted font or, in standard fonts, without those signs. Choosing the KFGQPC pair accepts a non-open font to keep the other two properties. Two developments would reopen that choice: an authority-reviewed text on the standard Unicode code points, or DigitalKhatt's month-old OFL fonts maturing with a text they fully cover.

Tilawa's earlier scope cuts turn out to be what makes native text workable on five toolkits. With word-level sync excluded, no style boundary ever falls inside a word. With copy and search deferred, the KFGQPC text's re-purposed code points never leave the app. The most urgent finding is also the least glamorous one: the text already in the repository has no recorded publisher, and settling its provenance is the first task whether or not a reader ever ships.
