package com.hashem.tilawa.domain.model

/*
 * The reciter filter's choices, decided once so every app offers the same ones: every riwayah and
 * style the catalog has, the most reciters first. Ties go by riwayah id and by style name. The first
 * few are chips, and the rest sit in the filter's More menu.
 */

internal const val RIWAYAH_CHIPS = 4
internal const val STYLE_CHIPS = 3

internal fun rankedRiwayat(editions: List<RecitationEdition>): List<Riwayah> =
    editions.filter { it.riwayah.id != null }
        .distinctBy { Triple(it.provider, it.reciterId, it.riwayah.id) }
        .groupBy { it.riwayah.id!! }
        .entries.sortedWith(compareByDescending<Map.Entry<Int, List<RecitationEdition>>> { it.value.size }.thenBy { it.key })
        .map { it.value.first().riwayah }

internal fun rankedStyles(editions: List<RecitationEdition>): List<String> =
    editions.distinctBy { Triple(it.provider, it.reciterId, it.style) }
        .groupingBy { it.style }.eachCount()
        .entries.sortedWith(compareByDescending<Map.Entry<String, Int>> { it.value }.thenBy { it.key })
        .map { it.key }
