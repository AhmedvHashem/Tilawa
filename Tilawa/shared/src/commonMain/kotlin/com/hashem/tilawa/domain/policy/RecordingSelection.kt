package com.hashem.tilawa.domain.policy

import com.hashem.tilawa.domain.model.RecitationEdition

/*
 * Tilawa's recording order (PRODUCT.md, Reciter), decided once so every app agrees. Each reciter's
 * recordings start with playable Ḥafṣ ʿan ʿĀṣim · Murattal, else the most complete recording, which is the
 * default. The rest follow the classical order of the readers, then style, then Verse Sync, then
 * the most surahs, then the lowest id. Empty recordings stay visible but cannot be defaults.
 */

/** MP3Quran riwayah ids: Ḥafṣ, then Nāfiʿ, Ibn Kathīr, Abū ʿAmr, Ibn ʿĀmir, Shuʿbah, Ḥamzah, al-Kisāʾī, Abū Jaʿfar and Yaʿqūb. */
private val RIWAYAH_RANK = listOf(1, 5, 8, 2, 18, 10, 4, 6, 11, 13, 7, 19, 16, 15, 3, 12, 20, 9)
    .withIndex().associate { (index, id) -> id to index }
private val STYLE_RANK = listOf("Murattal", "Mujawwad", "Muʿallim").withIndex().associate { (index, style) -> style to index }

private val RecitationEdition.isHafsMurattal get() = riwayah.id == 1 && style == "Murattal"

/** Surahs 1–114 the edition has, from the same masks the apps read. */
internal val RecitationEdition.coverage get() = availableSurahsLow.countOneBits() + availableSurahsHigh.countOneBits()

private val RECORDING_ORDER = compareBy<RecitationEdition>(
    { if (it.isHafsMurattal) 0 else 1 },
    { RIWAYAH_RANK[it.riwayah.id] ?: RIWAYAH_RANK.size },
    { STYLE_RANK[it.style] ?: STYLE_RANK.size },
    { if (it.hasTiming) 0 else 1 },
    { -it.coverage },
    { it.id },
)

/** Every reciter's recordings together in Tilawa's order, reciters (by provider) where they first appear. */
internal fun inRecordingOrder(editions: List<RecitationEdition>): List<RecitationEdition> =
    editions.groupBy { it.provider to it.reciterId }.values.flatMap { recordings ->
        val sorted = recordings.sortedWith(RECORDING_ORDER)
        val preferred = sorted.firstOrNull { it.isHafsMurattal && it.coverage > 0 }
            ?: sorted.maxBy { it.coverage }
        if (preferred === sorted.first()) sorted else listOf(preferred) + (sorted - preferred)
    }

/** All active filters must match the same edition. [riwayah] and [selectedRiwayah] are riwayah ids. */
internal fun matchesEdition(
    riwayah: String, style: String, timed: Boolean,
    selectedRiwayah: String?, selectedStyle: String?, syncOnly: Boolean,
): Boolean =
    (selectedRiwayah == null || selectedRiwayah == riwayah) &&
        (selectedStyle == null || selectedStyle == style) && (!syncOnly || timed)
