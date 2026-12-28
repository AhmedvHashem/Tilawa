package com.hashem.tilawa.domain.model

import com.hashem.tilawa.domain.policy.coverage
import com.hashem.tilawa.domain.policy.matchesEdition
import kotlinx.serialization.Serializable
import kotlinx.serialization.Transient
import kotlin.concurrent.Volatile

const val DEFAULT_PROVIDER = "mp3quran.net"

internal fun defaultRecordingRevision(provider: String, editionId: Int, serverBaseUrl: String): String =
    "$provider:$editionId:${serverBaseUrl.trimEnd('/')}"

/** A human reciter (e.g. Mishary Rashid Alafasy). */
@Serializable
data class Reciter(
    val id: Int,
    val name: String,
    val arabicName: String,
    val provider: String = DEFAULT_PROVIDER,
) {
    @Transient
    @Volatile
    private var cachedArtworkName: String? = null

    val artworkName: String
        get() = cachedArtworkName ?: reciterArtworkName(provider, id, arabicName, name).also {
            cachedArtworkName = it
        }
}

private val featuredArtworkNames = mapOf(
    123 to "العفاسي", 54 to "السديس", 31 to "الشريم", 118 to "الحصري", 112 to "المنشاوي",
    51 to "عبد الباسط", 30 to "الغامدي", 74 to "الحذيفي", 102 to "المعيقلي", 92 to "الدوسري",
)

internal fun reciterArtworkName(provider: String, id: Int, arabic: String?, name: String): String {
    if (provider == DEFAULT_PROVIDER) featuredArtworkNames[id]?.let { return it }
    val full = arabic?.trim()?.takeIf { it.isNotEmpty() } ?: name.trim()
    val words = full.split(' ').filter { it.isNotEmpty() }
    val last = words.lastOrNull() ?: return full
    if (!last.startsWith("ال") || last.length <= 2) return full
    // Keep compound names intact: never strip "عبد" off a theophoric name like "عبد الله",
    // and keep "آل" attached to clan surnames like "آل الشيخ".
    return when (val prev = words.getOrNull(words.lastIndex - 1)) {
        "عبد" -> full
        "آل" -> "$prev $last"
        else -> last
    }
}

/** A canonical narration method (e.g. Hafs A'n Assem, Warsh A'n Nafi'). */
@Serializable
data class Riwayah(
    val id: Int?,
    val name: String,
    val arabicName: String = name,
)

/** A specific recording edition by a reciter in a riwayah and style. */
@Serializable
data class RecitationEdition(
    val id: Int,
    val reciterId: Int,
    val riwayah: Riwayah,
    val style: String,
    val serverBaseUrl: String,
    val availableSurahs: Set<Int>,
    val hasTiming: Boolean,
    val isFeatured: Boolean = false,
    val provider: String = DEFAULT_PROVIDER,
    val revision: String = defaultRecordingRevision(provider, id, serverBaseUrl),
    val arabicStyle: String = style,
    /** What sets this recording apart from another in the same style, such as `Tawassuṭ`; usually null. */
    val variant: String? = null,
    val arabicVariant: String? = variant,
) {
    @Transient
    @Volatile
    private var cachedSurahMasks: LongArray? = null

    /** Bitmask of available surahs 1..64 (bit `id - 1`) for compact FFI transfer. */
    val availableSurahsLow: Long get() = surahMasks()[0]

    /** Bitmask of available surahs 65..114 (bit `id - 65`) for compact FFI transfer. */
    val availableSurahsHigh: Long get() = surahMasks()[1]

    private fun surahMasks(): LongArray {
        cachedSurahMasks?.let { return it }
        var low = 0L
        var high = 0L
        for (chapterId in availableSurahs) {
            if (chapterId in 1..64) {
                low = low or (1L shl (chapterId - 1))
            } else if (chapterId in 65..114) {
                high = high or (1L shl (chapterId - 65))
            }
        }
        return longArrayOf(low, high).also { cachedSurahMasks = it }
    }

    /** The continuous audio file of one surah in this edition. */
    fun audioUrl(chapterId: Int): String = surahAudioUrl(serverBaseUrl, chapterId)

    /** Builds a provider- and revision-scoped snapshot for history and collections. */
    fun recording(chapterId: Int, reciterName: String, reciterArabicName: String): SurahRecording = SurahRecording(
        editionId = id,
        chapterId = chapterId,
        reciterId = reciterId,
        reciterName = reciterName,
        style = style,
        riwayah = riwayah.name,
        provider = provider,
        revision = revision,
        reciterArabicName = reciterArabicName,
        arabicStyle = arabicStyle,
        arabicRiwayah = riwayah.arabicName,
    )
}

/** One surah's file in an edition's server folder, for example `…/002.mp3`. */
internal fun surahAudioUrl(baseUrl: String, chapterId: Int): String =
    "$baseUrl${chapterId.toString().padStart(3, '0')}.mp3"

/** Stable identity for one provider recording revision. */
@Serializable
data class RecordingIdentity(
    val provider: String,
    val editionId: Int,
    val reciterId: Int,
    val riwayahId: Int?,
    val style: String,
    val revision: String,
)

/** Provenance and compatibility contract for the bundled Quran text. */
@Serializable
data class ContentManifest(
    val textEditionId: String,
    val displayName: String,
    val source: String,
    val revision: String,
    val checksumSha256: String,
    val license: String,
    val notices: String,
    val supportedRiwayahIds: Set<Int>,
    val isVerified: Boolean,
)

@Serializable
data class Chapter(
    val id: Int,
    val name: String,
    val translatedName: String,
    val arabicName: String,
    val versesCount: Int,
    val revelationPlace: RevelationPlace,
)

enum class RevelationPlace { MAKKAH, MADINAH }

/**
 * One ayah. [text] is the publisher's display text, drawn only with its matching Quran font; it ends with a
 * no-break space and the code point that font draws as the ayah marker. [plain] is the same ayah in plain
 * spelling, for screen readers and search.
 */
@Serializable
data class Verse(
    val number: Int,
    val text: String,
    val plain: String = "",
)

/** A surah's text for the reader. [basmalah] is the unnumbered opening row; null in surahs 1 and 9. */
data class ReaderText(
    val basmalah: String?,
    val verses: List<Verse>,
)

/** Ayah start and end timestamps in milliseconds inside a gapless surah audio track. */
@Serializable
data class VerseTiming(
    val verseNumber: Int,
    val startMs: Long,
    val endMs: Long,
)

enum class TextAvailability { VERIFIED, AUDIO_ONLY }

enum class DownloadStatus { NOT_DOWNLOADED, DOWNLOADING, DOWNLOADED, FAILED }

@Serializable
data class DownloadRecord(
    val editionId: Int,
    val chapterId: Int,
    val status: DownloadStatus,
    val localPath: String? = null,
    val checksumSha256: String? = null,
    val byteCount: Long? = null,
    val identity: RecordingIdentity? = null,
    val textEditionId: String? = null,
    val timing: List<VerseTiming>? = null,
    val failureMessage: String? = null,
    val provider: String = identity?.provider ?: DEFAULT_PROVIDER,
    /** The names the surah was saved under, so Downloads lists and plays it without the catalog. */
    val recording: SurahRecording? = null,
    /** Whether the surah was saved with its timing. A stored record keeps [timing] in a document of its own. */
    val hasTiming: Boolean = timing != null,
)

enum class QuranErrorCode { NETWORK, EDITION_NOT_FOUND, SURAH_UNAVAILABLE }

/** Expected failures cross every native bridge as values; cancellation still throws. */
data class QuranFailure(val code: QuranErrorCode, val retryable: Boolean, val message: String)

data class RecitersResult(val reciters: List<Reciter>, val failure: QuranFailure?)
data class EditionsResult(
    val editions: List<RecitationEdition>,
    val failure: QuranFailure?,
    /** From `allEditions()`: the reciter filter's riwayah chips, the four the most reciters record in. */
    val filterRiwayat: List<Riwayah> = emptyList(),
    /** From `allEditions()`: every other riwayah, for the filter's More menu, the most reciters first. */
    val moreRiwayat: List<Riwayah> = emptyList(),
    /** From `allEditions()`: the reciter filter's style chips, the three the most reciters record in. */
    val filterStyles: List<String> = emptyList(),
    /** From `allEditions()`: every other style, for the filter's More menu, the most reciters first. */
    val moreStyles: List<String> = emptyList(),
) {
    /**
     * For each reciter (by provider), the index in [editions] of its first recording in Tilawa's order
     * that matches every active filter; without filters, its playable default. A reciter with no match has no
     * index. [selectedRiwayah] is a riwayah id and [selectedStyle] a canonical style, never a label.
     */
    fun matchingEditionIndices(selectedRiwayah: String?, selectedStyle: String?, syncOnly: Boolean): List<Int> {
        val unfiltered = selectedRiwayah == null && selectedStyle == null && !syncOnly
        val matched = HashSet<Pair<String, Int>>()
        return editions.indices.filter { index ->
            val edition = editions[index]
            if (unfiltered && edition.coverage == 0) return@filter false
            matchesEdition(edition.riwayah.id?.toString() ?: "", edition.style, edition.hasTiming,
                selectedRiwayah, selectedStyle, syncOnly) && matched.add(edition.provider to edition.reciterId)
        }
    }
}
data class SurahResult(val track: PlaybackTrack?, val failure: QuranFailure?)

internal class QuranException(
    val code: QuranErrorCode,
    val retryable: Boolean,
    message: String,
) : Exception(message)

/** One playable surah: exactly one audio file, plus timing only when the edition has it. */
@Serializable
data class PlaybackTrack(
    val identity: RecordingIdentity,
    val chapterId: Int,
    val trackUrl: String,
    val verses: List<Verse>,
    val timing: List<VerseTiming>?,
    val textAvailability: TextAvailability,
)
