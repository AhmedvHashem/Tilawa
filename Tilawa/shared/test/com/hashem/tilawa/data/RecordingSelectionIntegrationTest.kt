package com.hashem.tilawa.data

import com.hashem.tilawa.api.quranRequest
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.RecitationEdition
import kotlinx.coroutines.test.runTest
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class RecordingSelectionIntegrationTest {
    private fun List<RecitationEdition>.ids() = map { it.id }

    private fun EditionsResult.matchingIds(riwayah: String?, style: String?, syncOnly: Boolean) =
        matchingEditionIndices(riwayah, style, syncOnly).map { editions[it].id }

    // An MP3Quran-shaped catalog served through the production mapping. Abdul Basit (51) lists
    // Mujawwad first; reciter 7 has no Ḥafṣ Murattal and only two surahs of his timed Mujawwad.
    private fun moshaf(id: Int, name: String, riwayah: Int, surahs: IntRange = 1..114) =
        """{"id":$id,"name":"$name","rewaya_id":$riwayah,"server":"https://audio/$id/","surah_list":"${surahs.joinToString(",")}"}"""

    private val reciters = """[
        {"id":51,"name":"Abdul Basit Abdul Samad","moshaf":[
            ${moshaf(51, "Rewayat Hafs A'n Assem - Almusshaf Al Mojawwad", 1)},
            ${moshaf(270, "Rewayat Warsh A'n Nafi' - Murattal", 2)},
            ${moshaf(53, "Rewayat Hafs A'n Assem - Murattal", 1)}]},
        {"id":7,"name":"Second Reciter","moshaf":[
            ${moshaf(701, "Rewayat Hafs A'n Assem - Almusshaf Al Mojawwad", 1, 1..2)},
            ${moshaf(702, "Rewayat Warsh A'n Nafi' - Murattal", 2)}]}]"""

    private fun catalog(reciters: String = this.reciters) = createRepository(listOf(
        MockRoute("/reciters", "language=eng", """{"reciters":$reciters}"""),
        MockRoute("/reciters", "language=ar", """{"reciters":[]}"""),
        MockRoute("/riwayat", "language=eng", """{"riwayat":[{"id":1,"name":"Rewayat Hafs A'n Assem"},{"id":2,"name":"Rewayat Warsh A'n Nafi'"}]}"""),
        MockRoute("/riwayat", "language=ar", """{"riwayat":[{"id":1,"name":"حفص عن عاصم"},{"id":2,"name":"ورش عن نافع"}]}"""),
        MockRoute("/ayat_timing/reads", responseJson = """[{"id":53,"folder_url":"https://audio/53/"},{"id":701,"folder_url":"https://audio/701/"}]"""),
    ))

    @Test
    fun abdulBasitDefaultAndFilteredSelection() = runTest {
        val repo = catalog()
        val all = EditionsResult(repo.allEditions(), null)
        assertEquals(listOf(53, 51, 270, 702, 701), all.editions.ids())

        // Unfiltered: Ḥafṣ Murattal (53) for Abdul Basit; the most complete (702) for reciter 7.
        assertEquals(listOf(53, 702), all.matchingIds(null, null, false))
        assertEquals(listOf(51, 701), all.matchingIds(null, "Mujawwad", false))
        assertEquals(listOf(270, 702), all.matchingIds("2", null, false))
        assertEquals(listOf(53, 701), all.matchingIds(null, null, true))
        // Every filter must match one edition: Abdul Basit's Mujawwad (51) is untimed and his Warsh (270) is Murattal.
        assertEquals(listOf(701), all.matchingIds(null, "Mujawwad", true))
        assertEquals(emptyList(), all.matchingIds("2", "Mujawwad", false))

        // One reciter's editions take the same order.
        val abdulBasit = EditionsResult(repo.editions(51), null)
        assertEquals(listOf(53, 51, 270), abdulBasit.editions.ids())
        assertEquals(listOf(0), abdulBasit.matchingEditionIndices(null, null, false))
    }

    @Test
    fun filtersUseIdsAndCanonicalStylesNotLabels() = runTest {
        val all = EditionsResult(catalog().allEditions(), null)
        val mujawwad = all.editions.single { it.id == 51 }
        assertEquals("Mujawwad", mujawwad.style)
        assertEquals("مجود", mujawwad.arabicStyle)
        assertEquals(emptyList(), all.matchingIds(null, "مجود", false))
        assertEquals(emptyList(), all.matchingIds("Warsh ʿan Nāfiʿ", null, false))
        assertEquals(emptyList(), all.matchingIds("ورش عن نافع", null, false))
    }

    @Test
    fun explicitRecordingIsHonoredOrUnavailable() = runTest {
        val repo = catalog()
        // A saved link to Mujawwad plays 51 even though 53 is the default and no filter is involved.
        assertEquals(51, quranRequest { repo.playbackStream(2, 51) }.first?.identity?.editionId)
        val missing = quranRequest { repo.playbackStream(1, 52) }
        assertNull(missing.first)
        assertEquals(QuranErrorCode.EDITION_NOT_FOUND, missing.second?.code)
        // A partial recording never substitutes another for a surah it lacks.
        assertEquals(QuranErrorCode.SURAH_UNAVAILABLE, quranRequest { repo.playbackStream(3, 701) }.second?.code)
    }

    @Test
    fun emptyCatalogSelectsNothing() = runTest {
        val repo = catalog(reciters = "[]")
        assertEquals(emptyList(), EditionsResult(repo.allEditions(), null).matchingEditionIndices(null, null, false))
        assertEquals(emptyList(), EditionsResult(repo.editions(51), null).matchingEditionIndices(null, null, false))
    }
}
