package com.hashem.tilawa.domain.model

import kotlin.test.Test
import kotlin.test.assertEquals

class ReciterFiltersTest {
    private val hafs = Riwayah(1, "Ḥafṣ ʿan ʿĀṣim")
    private val warsh = Riwayah(2, "Warsh ʿan Nāfiʿ")
    private val qalun = Riwayah(3, "Qālūn ʿan Nāfiʿ")
    private val unspecified = Riwayah(null, "Unspecified")

    private var nextId = 0
    private fun edition(reciter: Int, riwayah: Riwayah, style: String = "Murattal") =
        RecitationEdition(++nextId, reciter, riwayah, style, "https://example.com/$nextId/", emptySet(), hasTiming = false)

    @Test
    fun countsReciters_notEditions() {
        val editions = listOf(
            // One reciter with three Warsh editions still counts once.
            edition(1, warsh), edition(1, warsh, "Mujawwad"), edition(1, warsh, "Muʿallim"),
            edition(2, hafs), edition(3, hafs),
            edition(4, qalun, "Mujawwad"), edition(5, qalun, "Mujawwad"),
            edition(6, unspecified, "Murattal"),
        )
        // Ḥafṣ and Qālūn have two reciters each, Warsh one; ties go by id. No riwayah is never a choice.
        assertEquals(listOf(hafs, qalun, warsh), rankedRiwayat(editions))
        // Murattal: reciters 1, 2, 3, 6. Mujawwad: 1, 4, 5. Muʿallim: 1.
        assertEquals(listOf("Murattal", "Mujawwad", "Muʿallim"), rankedStyles(editions))
    }

    @Test
    fun keepsARiwayahOneReciterRecords() {
        val shuba = Riwayah(15, "Shuʿbah ʿan ʿĀṣim")
        val editions = listOf(edition(1, hafs), edition(2, hafs), edition(3, warsh), edition(3, shuba, "Other"))
        assertEquals(listOf(hafs, warsh, shuba), rankedRiwayat(editions))
        assertEquals(listOf("Murattal", "Other"), rankedStyles(editions))
    }
}
