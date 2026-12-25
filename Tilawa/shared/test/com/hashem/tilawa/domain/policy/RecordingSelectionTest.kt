package com.hashem.tilawa.domain.policy

import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Riwayah
import kotlin.test.Test
import kotlin.test.assertEquals

class RecordingSelectionTest {
    private val hafs = Riwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم")
    private val warsh = Riwayah(2, "Warsh ʿan Nāfiʿ", "ورش عن نافع")
    private val qalun = Riwayah(5, "Qālūn ʿan Nāfiʿ", "قالون عن نافع")
    private val unspecified = Riwayah(null, "Unspecified", "غير محددة")

    private fun edition(
        id: Int, riwayah: Riwayah, style: String, surahs: Int = 114, timed: Boolean = false,
        reciter: Int = 1, provider: String = DEFAULT_PROVIDER,
    ) = RecitationEdition(id, reciter, riwayah, style, "https://audio/$provider/$id/", (1..surahs).toSet(), timed, provider = provider)

    private fun List<RecitationEdition>.ids() = map { it.id }

    @Test
    fun emptyRecordingsRemainAddressableButNeverDefault() {
        val empty = edition(1, hafs, "Murattal", surahs = 0, timed = true)
        val alternative = edition(2, warsh, "Murattal")
        val partial = edition(3, hafs, "Murattal", surahs = 1)
        assertEquals(listOf(2, 1), inRecordingOrder(listOf(empty, alternative)).ids())
        assertEquals(listOf(3, 1, 2), inRecordingOrder(listOf(empty, alternative, partial)).ids())
        val order = inRecordingOrder(listOf(edition(2, warsh, "Murattal", surahs = 0), empty))
        assertEquals(listOf(1, 2), order.ids())
        val result = EditionsResult(order, null)
        assertEquals(emptyList(), result.matchingEditionIndices(null, null, false))
        assertEquals(listOf(0), result.matchingEditionIndices(null, null, true))
        assertEquals(listOf(1), result.matchingEditionIndices("2", null, false))
    }

    @Test
    fun withoutHafsMurattalTheMostCompleteLeads() {
        val order = inRecordingOrder(listOf(
            edition(23, unspecified, "Murattal"), edition(21, warsh, "Murattal"),
            edition(20, hafs, "Mujawwad", surahs = 50), edition(22, qalun, "Murattal"),
        ))
        // Three tie on 114 surahs; Qālūn comes first in the readers' order, and the rest keep theirs.
        assertEquals(listOf(22, 20, 21, 23), order.ids())
    }

    @Test
    fun tiesGoToTimingThenSurahsThenId() {
        val order = inRecordingOrder(listOf(
            edition(9, hafs, "Murattal"), edition(6, hafs, "Murattal", surahs = 5, timed = true),
            edition(8, hafs, "Murattal", surahs = 10, timed = true), edition(7, hafs, "Murattal", surahs = 10, timed = true),
        ))
        assertEquals(listOf(7, 8, 6, 9), order.ids())
    }

    @Test
    fun riwayatFollowTheReadersThenStyles() {
        val order = inRecordingOrder(listOf(
            edition(1, unspecified, "Murattal"), edition(2, hafs, "Other"), edition(3, hafs, "Muʿallim"),
            edition(4, warsh, "Murattal"), edition(5, hafs, "Mujawwad"), edition(6, qalun, "Murattal"),
            edition(7, hafs, "Murattal"),
        ))
        assertEquals(listOf(7, 5, 3, 2, 6, 4, 1), order.ids())
    }

    @Test
    fun eachProviderAndReciterIsRankedApart() {
        val other = "example.org"
        val order = inRecordingOrder(listOf(
            edition(1, warsh, "Murattal"), edition(1, hafs, "Murattal", provider = other),
            edition(2, hafs, "Murattal"), edition(2, warsh, "Murattal", provider = other),
            edition(3, hafs, "Murattal", reciter = 2),
        ))
        assertEquals(
            listOf(DEFAULT_PROVIDER to 2, DEFAULT_PROVIDER to 1, other to 1, other to 2, DEFAULT_PROVIDER to 3),
            order.map { it.provider to it.id },
        )
        val result = EditionsResult(order, null)
        assertEquals(listOf(0, 2, 4), result.matchingEditionIndices(null, null, false))
        assertEquals(listOf(1, 3), result.matchingEditionIndices("2", null, false))
    }
}
