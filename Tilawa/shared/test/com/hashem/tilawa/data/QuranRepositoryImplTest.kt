package com.hashem.tilawa.data

import com.hashem.tilawa.api.quranRequest
import com.hashem.tilawa.data.local.LocalQuranTextSource
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.RecordingIdentity
import com.hashem.tilawa.domain.model.RevelationPlace
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranException
import com.hashem.tilawa.domain.model.TextAvailability
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.domain.model.verseNumberAt
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.CancellationException
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue
import kotlin.test.assertFailsWith

class QuranRepositoryImplTest {

    @Test
    fun `native result preserves failure code retryability and cancellation without leaking provider details`() = runTest {
        val (empty, noFailure) = quranRequest { emptyList<Reciter>() }
        assertEquals(emptyList(), empty)
        assertNull(noFailure)
        val (value, failure) = quranRequest<Reciter> {
            throw QuranException(QuranErrorCode.NETWORK, true, "https://provider/internal")
        }
        assertNull(value)
        assertEquals(QuranErrorCode.NETWORK, failure?.code)
        assertEquals(true, failure?.retryable)
        assertFalse(failure!!.message.contains("provider"))
        assertFailsWith<CancellationException> { quranRequest { throw CancellationException("cancelled") } }
    }

    private fun verifiedTextSource() = LocalQuranTextSource(
        manifest = LocalQuranTextSource.CONTENT_MANIFEST.copy(isVerified = true),
    )

    private fun unverifiedTextSource() = LocalQuranTextSource(
        manifest = LocalQuranTextSource.CONTENT_MANIFEST.copy(isVerified = false),
    )

    @Test
    fun `reciters pairs english and arabic names`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=eng",
                    responseJson = """
                        {
                          "reciters": [
                            { "id": 1, "name": "Ibrahim Al-Akdar", "moshaf": [] },
                            { "id": 3, "name": "Abdur-Rahman As-Sudais", "moshaf": [] }
                          ]
                        }
                    """,
                ),
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=ar",
                    responseJson = """
                        {
                          "reciters": [
                            { "id": 1, "name": "إبراهيم الأخضر", "moshaf": [] },
                            { "id": 3, "name": "عبد الرحمن السديس", "moshaf": [] }
                          ]
                        }
                    """,
                ),
            )
        )

        val reciters = repo.reciters()
        assertEquals(
            listOf(
                Reciter(1, "Ibrahim Al-Akdar", "إبراهيم الأخضر"),
                Reciter(3, "Abdur-Rahman As-Sudais", "عبد الرحمن السديس"),
            ),
            reciters,
        )
    }

    @Test
    fun `editions derives riwayah and style and resolves hasTiming`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=eng",
                    responseJson = """
                        {
                          "reciters": [
                            {
                              "id": 1,
                              "name": "Ibrahim Al-Akdar",
                              "moshaf": [
                                {
                                  "id": 101,
                                  "name": "Rewayat Hafs A'n Assem - Murattal",
                                  "rewaya_id": 1,
                                  "server": "https://server6.mp3quran.net/akdr/",
                                  "surah_list": "1,2,3"
                                },
                                {
                                  "id": 102,
                                  "name": "Warsh A'n Nafi' - Al-Musshaf Al-Moa'lim",
                                  "rewaya_id": 2,
                                  "server": "https://server6.mp3quran.net/akdr_warsh/",
                                  "surah_list": "1,114"
                                },
                                {
                                  "id": 103,
                                  "name": "Special Reading Unknown",
                                  "rewaya_id": 999,
                                  "server": "https://server6.mp3quran.net/special/",
                                  "surah_list": "1"
                                },
                                {
                                  "id": 104,
                                  "name": "حفص عن عاصم - بالتوسط - Almusshaf Al Mojawwad",
                                  "rewaya_id": 1,
                                  "server": "https://server6.mp3quran.net/akdr_mujawwad/",
                                  "surah_list": "1"
                                }
                              ]
                            }
                          ]
                        }
                    """,
                ),
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=ar",
                    responseJson = """
                        {
                          "reciters": [
                            {
                              "id": 1,
                              "name": "إبراهيم الأخضر",
                              "moshaf": [
                                { "id": 101, "name": "حفص عن عاصم - مرتل", "rewaya_id": 1, "server": "https://server6.mp3quran.net/akdr/" },
                                { "id": 102, "name": "ورش عن نافع - المصحف المعلم", "rewaya_id": 2, "server": "https://server6.mp3quran.net/akdr_warsh/" }
                              ]
                            }
                          ]
                        }
                    """,
                ),
                MockRoute(
                    pathSuffix = "/riwayat",
                    querySubstring = "language=ar",
                    responseJson = """{ "riwayat": [{ "id": 1, "name": "حفص  عن عاصم" }, { "id": 2, "name": "ورش عن نافع" }] }""",
                ),
                MockRoute(
                    pathSuffix = "/riwayat",
                    responseJson = """
                        {
                          "riwayat": [
                            { "id": 1, "name": "Rewayat Hafs A'n Assem" },
                            { "id": 2, "name": "Rewayat Warsh A'n Nafi'" }
                          ]
                        }
                    """,
                ),
                MockRoute(
                    pathSuffix = "/ayat_timing/reads",
                    responseJson = """
                        [
                          { "id": 101, "name": "Ibrahim Al-Akdar", "folder_url": "https://server6.mp3quran.net/akdr/" }
                        ]
                    """,
                ),
            )
        )

        val editions = repo.editions(1)
        // Tilawa's order: Ḥafṣ Murattal, Ḥafṣ Mujawwad, Warsh, then the unknown riwayah.
        assertEquals(listOf(101, 104, 102, 103), editions.map { it.id })

        val e1 = editions[0]
        assertEquals(101, e1.id)
        assertEquals("Ḥafṣ ʿan ʿĀṣim", e1.riwayah.name)
        assertEquals(1, e1.riwayah.id)
        assertEquals("Murattal", e1.style)
        assertEquals("حفص عن عاصم", e1.riwayah.arabicName)
        assertEquals("مرتل", e1.arabicStyle)
        assertEquals(setOf(1, 2, 3), e1.availableSurahs)
        assertTrue(e1.hasTiming)

        val e2 = editions[2]
        assertEquals(102, e2.id)
        assertEquals("Warsh ʿan Nāfiʿ", e2.riwayah.name)
        assertEquals(2, e2.riwayah.id)
        assertEquals("Al-Musshaf Al-Moa'lim", e2.style)
        assertEquals("معلم", e2.arabicStyle)
        assertFalse(e2.hasTiming)

        val e3 = editions[3]
        assertEquals(103, e3.id)
        assertEquals("Unspecified", e3.riwayah.name)
        assertEquals("غير محددة", e3.riwayah.arabicName)
        assertNull(e3.riwayah.id)
        assertEquals("Special Reading Unknown", e3.style)
        assertFalse(e3.hasTiming)

        // The English catalog names a few recordings in Arabic; the style is the English term after the last dash.
        val e4 = editions[1]
        assertEquals("Mujawwad", e4.style)
        assertEquals("مجود", e4.arabicStyle)
        assertEquals("Tawassuṭ", e4.variant)
        assertEquals("بالتوسط", e4.arabicVariant)
    }

    @Test
    fun `a muṣḥaf name with a variant note splits into style and note`() {
        val repo = createRepository(emptyList())
        val hafs = com.hashem.tilawa.domain.model.Riwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم")
        val duri = com.hashem.tilawa.domain.model.Riwayah(13, "Al-Dūrī ʿan Abī ʿAmr", "الدوري عن أبي عمرو")

        assertEquals("Mujawwad" to listOf("بالتوسط"), repo.splitVariant("حفص عن عاصم - بالتوسط - Almusshaf Al Mojawwad", hafs))
        assertEquals("Murattal" to null, repo.splitVariant("حفص عن عاصم - Murattal", hafs))
        assertEquals("Mujawwad" to listOf("بالجمع"), repo.splitVariant("برواية الدوري عن أبي عمرو - بالجمع- - Almusshaf Al Mojawwad", duri))
        assertEquals("Murattal" to listOf("التوسط"), repo.splitVariant("الدوري عن أبي عمرو -التوسط- - Murattal", duri))
        // Names without a canonical style stay whole, hyphens included.
        assertEquals("Recorded in 1387 AH (1967 CE)" to null, repo.splitVariant("Recorded in 1387 AH (1967 CE)", hafs))
        assertEquals("Al-Musshaf Al-Moa'lim" to null, repo.splitVariant("Al-Musshaf Al-Moa'lim", hafs))
        assertEquals("Unknown" to null, repo.splitVariant("حفص عن عاصم - Unknown", hafs))
    }

    @Test
    fun `playbackTrack returns track with timing when available`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=eng",
                    responseJson = """
                        {
                          "reciters": [
                            {
                              "id": 1,
                              "name": "Ibrahim Al-Akdar",
                              "moshaf": [
                                {
                                  "id": 101,
                                  "name": "Rewayat Hafs A'n Assem - Murattal",
                                  "rewaya_id": 1,
                                  "server": "https://server6.mp3quran.net/akdr/",
                                  "surah_list": "1"
                                }
                              ]
                            }
                          ]
                        }
                    """,
                ),
                MockRoute(
                    pathSuffix = "/reciters",
                    querySubstring = "language=ar",
                    responseJson = """{ "reciters": [] }""",
                ),
                MockRoute(
                    pathSuffix = "/riwayat",
                    responseJson = """{ "riwayat": [{ "id": 1, "name": "Rewayat Hafs A'n Assem" }] }""",
                ),
                MockRoute(
                    pathSuffix = "/ayat_timing/reads",
                    responseJson = """[ { "id": 101, "folder_url": "https://server6.mp3quran.net/akdr/" } ]""",
                ),
                MockRoute(
                    pathSuffix = "/ayat_timing",
                    responseJson = """
                        [
                          { "ayah": 0, "start_time": 0, "end_time": 3000 },
                          { "ayah": 1, "start_time": 3000, "end_time": 8000 },
                          { "ayah": 2, "start_time": 8000, "end_time": 14000 },
                          { "ayah": 3, "start_time": 14000, "end_time": 20000 },
                          { "ayah": 4, "start_time": 20000, "end_time": 26000 },
                          { "ayah": 5, "start_time": 26000, "end_time": 32000 },
                          { "ayah": 6, "start_time": 32000, "end_time": 38000 },
                          { "ayah": 7, "start_time": 38000, "end_time": 44000 }
                        ]
                    """,
                ),
            ),
            customTextSource = verifiedTextSource(),
        )

        val track = repo.playbackTrack(chapterId = 1, editionId = 101)
        assertEquals("https://server6.mp3quran.net/akdr/001.mp3", track.trackUrl)
        assertEquals(7, track.verses.size)
        assertEquals(
            listOf(
                VerseTiming(1, 3000, 8000),
                VerseTiming(2, 8000, 14000),
                VerseTiming(3, 14000, 20000),
                VerseTiming(4, 20000, 26000),
                VerseTiming(5, 26000, 32000),
                VerseTiming(6, 32000, 38000),
                VerseTiming(7, 38000, 44000),
            ),
            track.timing,
        )
    }

    @Test
    fun `playbackTrack prefers local path when chapter is downloaded`() = runTest {
        val downloadStore = InMemoryDownloadStore()
        downloadStore.set(
            DownloadRecord(
                editionId = 101,
                chapterId = 1,
                status = DownloadStatus.DOWNLOADED,
                localPath = "file:///local/cache/001.mp3",
                checksumSha256 = "a".repeat(64),
                byteCount = 42,
                identity = RecordingIdentity("mp3quran.net", 101, 1, 1, "Murattal", "revision-1"),
            )
        )

        val repo = createRepository(
            emptyList(),
            customDownloadStore = downloadStore,
        )

        val track = repo.playbackTrack(chapterId = 1, editionId = 101)
        assertEquals("file:///local/cache/001.mp3", track.trackUrl)
    }

    @Test
    fun `a saved earlier version never stands in for the recording the catalog lists now`() = runTest {
        val downloadStore = InMemoryDownloadStore()
        fun saved(revision: String) = DownloadRecord(
            editionId = 101,
            chapterId = 1,
            status = DownloadStatus.DOWNLOADED,
            localPath = "audio/001.mp3",
            checksumSha256 = "a".repeat(64),
            byteCount = 42,
            identity = RecordingIdentity("mp3quran.net", 101, 1, 1, "Murattal", revision),
        )
        downloadStore.set(saved("mp3quran.net:101:https://moved/"))
        val repo = createRepository(
            listOf(
                MockRoute(
                    "/reciters",
                    "language=eng",
                    """{ "reciters": [{ "id": 1, "name": "Reciter", "moshaf": [{ "id": 101, "name": "Hafs", "rewaya_id": 1, "server": "https://audio/", "surah_list": "1" }] }] }""",
                ),
                MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""),
                MockRoute("/riwayat", responseJson = """{ "riwayat": [{ "id": 1, "name": "Rewayat Hafs" }] }"""),
            ),
            customDownloadStore = downloadStore,
        )

        assertEquals("audio/001.mp3", repo.playbackStream(1, 101).trackUrl, "Until the catalog loads, the saved copy plays")
        repo.reciters()
        assertEquals("https://audio/001.mp3", repo.playbackStream(1, 101).trackUrl, "The listed version streams")
        assertEquals("audio/001.mp3", repo.savedTrack(1, 101)?.trackUrl, "Downloads still plays the earlier copy")
        assertEquals("https://audio/001.mp3", repo.remoteTrack(1, 101).trackUrl, "A transfer never starts from a saved copy")

        downloadStore.set(saved(repo.remoteTrack(1, 101).identity.revision))
        assertEquals("audio/001.mp3", repo.playbackStream(1, 101).trackUrl, "The listed version plays from its saved copy")
    }

    @Test
    fun `playbackTrack rejects a surah absent from the edition`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    "/reciters",
                    "language=eng",
                    """{ "reciters": [{ "id": 1, "name": "Reciter", "moshaf": [{ "id": 101, "name": "Hafs", "rewaya_id": 1, "server": "https://audio/", "surah_list": "1" }] }] }""",
                ),
                MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""),
            )
        )

        val failure = assertFailsWith<QuranException> { repo.playbackTrack(2, 101) }

        assertEquals(QuranErrorCode.SURAH_UNAVAILABLE, failure.code)
        assertFalse(failure.retryable)
    }

    @Test
    fun `unverified text returns an explicit audio-only track`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    "/reciters",
                    "language=eng",
                    """{ "reciters": [{ "id": 1, "name": "Reciter", "moshaf": [{ "id": 101, "name": "Hafs", "rewaya_id": 1, "server": "https://audio/", "surah_list": "1" }] }] }""",
                ),
                MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""),
                MockRoute("/riwayat", responseJson = """{ "riwayat": [{ "id": 1, "name": "Rewayat Hafs" }] }"""),
            ),
            customTextSource = unverifiedTextSource(),
        )

        val track = repo.playbackTrack(1, 101)

        assertEquals(TextAvailability.AUDIO_ONLY, track.textAvailability)
        assertTrue(track.verses.isEmpty())
        assertNull(track.timing)
    }

    @Test
    fun `failed catalog request is not cached and can retry`() = runTest {
        val english = MockRoute(
            "/reciters",
            "language=eng",
            """{ "reciters": [{ "id": 1, "name": "Reciter" }] }""",
            failuresRemaining = 1,
        )
        val repo = createRepository(
            listOf(english, MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""))
        )

        val failure = assertFailsWith<QuranException> { repo.reciters() }
        assertTrue(failure.retryable)
        assertEquals(listOf(Reciter(1, "Reciter", "Reciter")), repo.reciters())
        assertEquals(2, english.attempts)
    }

    @Test
    fun `catalog cancellation remains cancellation`() = runTest {
        val repo = createRepository(
            listOf(
                MockRoute(
                    "/reciters",
                    "language=eng",
                    "",
                    failure = CancellationException("cancelled"),
                ),
                MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""),
            )
        )

        assertFailsWith<CancellationException> { repo.reciters() }
    }
    private fun playbackRoutes(timedReads: MockRoute) = listOf(
        MockRoute("/reciters", "language=eng", """{"reciters":[{"id":1,"name":"Reciter","moshaf":[{"id":101,"name":"Hafs","rewaya_id":1,"server":"https://audio/","surah_list":"0,1,115,bad"}]}]}"""),
        MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
        MockRoute("/riwayat", responseJson = """{"riwayat":[{"id":1,"name":"Rewayat Hafs"}]}"""),
        timedReads,
        MockRoute("/ayat_timing", responseJson = "[]"),
    )

    @Test
    fun `a copy saved without its timing asks for it again and never takes another version's`() = runTest {
        val downloadStore = InMemoryDownloadStore()
        fun saved(revision: String) = DownloadRecord(
            101, 1, DownloadStatus.DOWNLOADED, "audio/001.mp3", "a".repeat(64), 42,
            RecordingIdentity("mp3quran.net", 101, 1, 1, "Murattal", revision),
        )
        val timings = (0..7).joinToString(",", "[", "]") { """{"ayah":$it,"start_time":${it * 1000},"end_time":${it * 1000 + 1000}}""" }
        val routes = playbackRoutes(MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://audio/"}]"""))
            .dropLast(1) + MockRoute("/ayat_timing", responseJson = timings)

        downloadStore.set(saved("mp3quran.net:101:https://moved/"))
        assertNull(createRepository(routes, customDownloadStore = downloadStore).timing(1, 101))
        downloadStore.set(saved("mp3quran.net:101:https://audio"))
        assertEquals(7, createRepository(routes, customDownloadStore = downloadStore).timing(1, 101)?.size)
    }

    @Test
    fun `timing discovery failure degrades and retries without blocking editions or audio`() = runTest {
        val reads = MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://audio/"}]""", failuresRemaining = 2)
        val repo = createRepository(playbackRoutes(reads))
        assertFalse(repo.editions(1).single().hasTiming)
        val track = repo.playbackTrack(1, 101)
        assertEquals("https://audio/001.mp3", track.trackUrl)
        assertNull(track.timing)
        assertTrue(repo.editions(1).single().hasTiming)
        assertEquals(3, reads.attempts)
    }

    @Test
    fun `timing requires matching recording folder and unavailable surahs are filtered`() = runTest {
        val routes = playbackRoutes(MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://different-recording/"}]"""))
        val repo = createRepository(routes)
        val edition = repo.editions(1).single()
        assertEquals(setOf(1), edition.availableSurahs)
        assertFalse(edition.hasTiming)
        assertNull(repo.playbackTrack(1, 101).timing)
        assertEquals(0, routes.last().attempts)
        assertFailsWith<QuranException> { repo.playbackTrack(115, 101) }
    }

    @Test
    fun `timing cancellation propagates and does not poison retry`() = runTest {
        val reads = MockRoute("/ayat_timing/reads", responseJson = "[]", failure = CancellationException("cancelled"))
        val repo = createRepository(playbackRoutes(reads))
        assertFailsWith<CancellationException> { repo.playbackTrack(1, 101) }
        reads.failure = null
        assertNull(repo.playbackTrack(1, 101).timing)
        assertEquals(2, reads.attempts)
    }

    @Test
    fun `incompatible riwayah has no text or timing even when the timing service supports it`() = runTest {
        val routes = playbackRoutes(MockRoute("/ayat_timing/reads", responseJson = "[]"))
        val incompatible = LocalQuranTextSource(manifest = LocalQuranTextSource.CONTENT_MANIFEST.copy(supportedRiwayahIds = setOf(2)))
        val track = createRepository(routes, customTextSource = incompatible).playbackTrack(1, 101)
        assertEquals(TextAvailability.AUDIO_ONLY, track.textAvailability)
        assertTrue(track.verses.isEmpty())
        assertNull(track.timing)
        assertEquals(0, routes[3].attempts)
    }

    @Test
    fun `reader text is handed out only for a recording the bundled text is verified for`() = runTest {
        fun routes() = listOf(
            MockRoute(
                "/reciters",
                "language=eng",
                """{ "reciters": [{ "id": 1, "name": "Reciter", "moshaf": [{ "id": 101, "name": "Hafs", "rewaya_id": 1, "server": "https://audio/", "surah_list": "1,2,9" }] }] }""",
            ),
            MockRoute("/reciters", "language=ar", """{ "reciters": [] }"""),
            MockRoute("/riwayat", responseJson = """{ "riwayat": [{ "id": 1, "name": "Rewayat Hafs" }] }"""),
        )
        val repo = createRepository(routes(), customTextSource = verifiedTextSource())

        val baqarah = assertNotNull(repo.readerText(repo.playbackStream(2, 101)))
        assertEquals(286, baqarah.verses.size)
        // The basmalah row is 1:1 without its marker; every ayah keeps its own marker and has plain spelling.
        assertEquals(repo.verses(1).first().text.dropLast(2), baqarah.basmalah)
        assertFalse(baqarah.basmalah!!.last().isWhitespace() || baqarah.basmalah!!.last() == '\u00A0')
        assertTrue(baqarah.verses.all { it.plain.isNotBlank() && it.text.last() == '\uFC00' + (it.number - 1) })
        // 2:286 alone has a plain space before its marker in the publisher's text; the reader's is bound like the rest.
        assertEquals(' ', repo.verses(2).last().text.dropLast(1).last())
        assertTrue(baqarah.verses.all { it.text.dropLast(1).last() == '\u00A0' })
        assertNull(assertNotNull(repo.readerText(repo.playbackStream(1, 101))).basmalah)
        assertNull(assertNotNull(repo.readerText(repo.playbackStream(9, 101))).basmalah)

        val unverified = createRepository(routes(), customTextSource = unverifiedTextSource())
        assertNull(unverified.readerText(unverified.playbackStream(2, 101)))
        val otherRiwayah = createRepository(
            routes(),
            customTextSource = LocalQuranTextSource(manifest = LocalQuranTextSource.CONTENT_MANIFEST.copy(supportedRiwayahIds = setOf(2))),
        )
        assertNull(otherRiwayah.readerText(otherRiwayah.playbackStream(2, 101)))

        // A riwayah guessed from the recording's name never vouches for the text: neither with no id from the
        // provider, nor with one the riwayah catalog does not list.
        for (id in listOf("", """"rewaya_id": 2, """)) {
            val guessed = createRepository(
                listOf(
                    MockRoute(
                        "/reciters",
                        "language=eng",
                        """{ "reciters": [{ "id": 1, "name": "Reciter", "moshaf": [{ "id": 101, "name": "Rewayat Hafs", $id"server": "https://audio/", "surah_list": "2" }] }] }""",
                    ),
                ) + routes().drop(1),
                customTextSource = verifiedTextSource(),
            )
            val track = guessed.playbackStream(2, 101)
            assertEquals(1, track.identity.riwayahId)
            assertNull(guessed.readerText(track))
        }
    }

    @Test
    fun `successful empty catalog is cached but cancelled catalog can retry`() = runTest {
        val english = MockRoute("/reciters", "language=eng", """{"reciters":[]}""", failure = CancellationException("cancelled"))
        val repo = createRepository(listOf(english, MockRoute("/reciters", "language=ar", """{"reciters":[]}""")))
        assertFailsWith<CancellationException> { repo.reciters() }
        english.failure = null
        assertTrue(repo.reciters().isEmpty())
        assertTrue(repo.reciters().isEmpty())
        assertEquals(2, english.attempts)
    }

    @Test
    fun `playbackStream resolves audio URL without waiting on timing endpoints and attaches cached timing later`() = runTest {
        val reads = MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://audio/"}]""")
        val segments = MockRoute(
            "/ayat_timing",
            responseJson = """
                [
                  { "ayah": 1, "start_time": 0, "end_time": 4000 },
                  { "ayah": 2, "start_time": 4000, "end_time": 9000 },
                  { "ayah": 3, "start_time": 9000, "end_time": 14000 },
                  { "ayah": 4, "start_time": 14000, "end_time": 19000 },
                  { "ayah": 5, "start_time": 19000, "end_time": 24000 },
                  { "ayah": 6, "start_time": 24000, "end_time": 29000 },
                  { "ayah": 7, "start_time": 29000, "end_time": 36000 }
                ]
            """,
        )
        val repo = createRepository(
            listOf(
                MockRoute("/reciters", "language=eng", """{"reciters":[{"id":1,"name":"Reciter","moshaf":[{"id":101,"name":"Hafs","rewaya_id":1,"server":"https://audio/","surah_list":"1"}]}]}"""),
                MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
                MockRoute("/riwayat", responseJson = """{"riwayat":[{"id":1,"name":"Rewayat Hafs"}]}"""),
                reads,
                segments,
            ),
            customTextSource = verifiedTextSource(),
        )

        val immediate = repo.playbackStream(chapterId = 1, editionId = 101)
        assertEquals("https://audio/001.mp3", immediate.trackUrl)
        assertNull(immediate.timing)
        assertEquals(0, reads.attempts)
        assertEquals(0, segments.attempts)

        val fetched = repo.timing(chapterId = 1, editionId = 101)
        assertEquals(7, fetched?.size)
        assertEquals(1, reads.attempts)
        assertEquals(1, segments.attempts)
        val cachedTiming = assertNotNull(repo.cachedTiming(editionId = 101, chapterId = 1))
        assertEquals(1, verseNumberAt(0, cachedTiming))
        assertEquals(2, verseNumberAt(4000, cachedTiming))
        assertEquals(7, verseNumberAt(35999, cachedTiming))
        assertNull(verseNumberAt(36000, cachedTiming))

        val cached = repo.playbackStream(chapterId = 1, editionId = 101)
        assertEquals(fetched, cached.timing)
        assertEquals(1, segments.attempts)
    }

    @Test
    fun `timing normalizes trailing unmapped segments without polygons while rejecting mapped extra verses`() = runTest {
        var timingJson = """
            [
              { "ayah": 0, "start_time": 0, "end_time": 2000 },
              { "ayah": 1, "start_time": 2000, "end_time": 6000, "polygon": "p1", "page": "001.svg" },
              { "ayah": 2, "start_time": 6000, "end_time": 10000, "polygon": "p2", "page": "001.svg" },
              { "ayah": 3, "start_time": 10000, "end_time": 14000, "polygon": "p3", "page": "001.svg" },
              { "ayah": 4, "start_time": 14000, "end_time": 18000, "polygon": "p4", "page": "001.svg" },
              { "ayah": 5, "start_time": 18000, "end_time": 22000, "polygon": "p5", "page": "001.svg" },
              { "ayah": 6, "start_time": 22000, "end_time": 26000, "polygon": "p6", "page": "001.svg" },
              { "ayah": 7, "start_time": 26000, "end_time": 32000, "polygon": "p7", "page": "001.svg" },
              { "ayah": 8, "start_time": 32000, "end_time": 35000 }
            ]
        """
        val unmappedRepo = createRepository(
            listOf(
                MockRoute("/reciters", "language=eng", """{"reciters":[{"id":1,"name":"Reciter","moshaf":[{"id":101,"name":"Hafs","rewaya_id":1,"server":"https://audio/","surah_list":"1"}]}]}"""),
                MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
                MockRoute("/riwayat", responseJson = """{"riwayat":[{"id":1,"name":"Rewayat Hafs"}]}"""),
                MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://audio/"}]"""),
                MockRoute("/ayat_timing", responseJson = timingJson),
            ),
            customTextSource = verifiedTextSource(),
        )
        val valid = unmappedRepo.timing(1, 101)
        assertEquals((1..7).toList(), valid?.map { it.verseNumber })

        timingJson = timingJson.replace("""{ "ayah": 8, "start_time": 32000, "end_time": 35000 }""", """{ "ayah": 8, "start_time": 32000, "end_time": 35000, "polygon": "p8", "page": "001.svg" }""")
        val mappedExtraRepo = createRepository(
            listOf(
                MockRoute("/reciters", "language=eng", """{"reciters":[{"id":1,"name":"Reciter","moshaf":[{"id":101,"name":"Hafs","rewaya_id":1,"server":"https://audio/","surah_list":"1"}]}]}"""),
                MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
                MockRoute("/riwayat", responseJson = """{"riwayat":[{"id":1,"name":"Rewayat Hafs"}]}"""),
                MockRoute("/ayat_timing/reads", responseJson = """[{"id":101,"folder_url":"https://audio/"}]"""),
                MockRoute("/ayat_timing", responseJson = timingJson),
            ),
            customTextSource = verifiedTextSource(),
        )
        assertNull(mappedExtraRepo.timing(1, 101))
    }

    @Test
    fun `excluded upstream edition 74 does not advertise verified timing`() = runTest {
        val segments = MockRoute("/ayat_timing", responseJson = "[]")
        val repo = createRepository(
            listOf(
                MockRoute("/reciters", "language=eng", """{"reciters":[{"id":74,"name":"Ali Al-Huthaify","moshaf":[{"id":74,"name":"Hafs - Murattal","rewaya_id":1,"server":"https://cdn.mp3quran.net/audio/ali-hudhaifi/r1/","surah_list":"1"}]}]}"""),
                MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
                MockRoute("/riwayat", responseJson = """{"riwayat":[{"id":1,"name":"Rewayat Hafs"}]}"""),
                MockRoute("/ayat_timing/reads", responseJson = """[{"id":74,"folder_url":"https://cdn.mp3quran.net/audio/ali-hudhaifi/r1/"}]"""),
                segments,
            ),
            customTextSource = verifiedTextSource(),
        )

        val edition = repo.editions(74).single()
        assertFalse(edition.hasTiming)
        assertNull(repo.timing(1, 74))
        assertEquals(0, segments.attempts)
    }

}
