package com.hashem.tilawa.domain.model

import kotlinx.serialization.Serializable
import kotlinx.serialization.Transient
import kotlin.concurrent.Volatile

/**
 * One surah in one recording edition: what history and collections hold.
 * The names are a snapshot, so an item stays readable when its edition
 * leaves the catalog or the catalog cannot be reached.
 */
@Serializable
data class SurahRecording(
    val editionId: Int,
    val chapterId: Int,
    val reciterId: Int,
    val reciterName: String,
    val style: String,
    val riwayah: String,
    val provider: String = DEFAULT_PROVIDER,
    val revision: String? = null,
    /** Arabic snapshots; null in documents written before the Arabic interface. */
    val reciterArabicName: String? = null,
    val arabicStyle: String? = null,
    val arabicRiwayah: String? = null,
) {
    /** Matches the same surah in the same provider edition across master revisions. */
    fun sameTrack(other: SurahRecording): Boolean =
        provider == other.provider && editionId == other.editionId && chapterId == other.chapterId

    /** The imported file this names, or null for a surah of a catalog recording. */
    val importId: String?
        get() = provider.takeIf { it.startsWith(IMPORT_PROVIDER) }?.removePrefix(IMPORT_PROVIDER)
}

/**
 * An import's reference carries its id in the provider, as `import:<id>`, with no edition or surah.
 * Everything that tells recordings apart by provider, edition and surah then tells imports apart too.
 */
const val IMPORT_PROVIDER = "import:"

/**
 * A recording the listener imported: one audio file under a local id, with the names they gave it.
 * It has no reciter identity, riwayah, surah or timing, and nothing infers them from the title.
 */
@Serializable
data class ImportedRecording(
    val id: String,
    /** The source video, which a second link to the same video is recognised by. */
    val sourceVideoId: String,
    /** The file's name inside the imports folder. */
    val fileName: String,
    val title: String,
    val reciter: String? = null,
    val durationMs: Long,
    val byteCount: Long,
    val checksumSha256: String,
    val importedAtMs: Long,
) {
    /** What Favorites, collections, history and the queue hold. The names are a snapshot; lists show the live ones. */
    val recording: SurahRecording
        get() = SurahRecording(
            editionId = 0,
            chapterId = 0,
            reciterId = 0,
            reciterName = reciter.orEmpty(),
            style = title,
            riwayah = "",
            provider = IMPORT_PROVIDER + id,
        )
}

/** The last place the user reached in one recording of one surah. */
@Serializable
data class ListeningSession(
    val recording: SurahRecording,
    val positionMs: Long,
    val durationMs: Long,
    /** The ayah at [positionMs], only for a timed recording. */
    val ayah: Int? = null,
    /** The furthest point reached, as a fraction of the surah. */
    val heardFraction: Double,
    val lastPlayedAtMs: Long,
) {
    /**
     * Safe seek offset for [currentRevision]. Restarts from 0 when the surah was
     * heard to completion or when the edition's audio master revision changed.
     */
    fun resumePositionMs(currentRevision: String): Long {
        if (durationMs <= 0 || positionMs >= durationMs - 2_000) return 0L
        val savedRevision = recording.revision
        if (!savedRevision.isNullOrBlank() && savedRevision != currentRevision) return 0L
        return positionMs.coerceAtLeast(0L)
    }
}

/** The queue the player held and the surah it was on, so a relaunch restores that queue. */
@Serializable
data class SavedQueue(
    val recordings: List<SurahRecording>,
    val index: Int,
)

@Serializable
data class CollectionItem(
    val recording: SurahRecording,
    val addedAtMs: Long,
)

/** A reciter kept in Favorites. The name is a snapshot, like a recording's. */
@Serializable
data class FavoriteReciter(
    val reciterId: Int,
    val name: String,
    val addedAtMs: Long,
    val provider: String = DEFAULT_PROVIDER,
    /** Null in documents written before the Arabic interface. */
    val arabicName: String? = null,
) {
    @Transient
    @Volatile
    private var cachedArtworkName: String? = null

    val artworkName: String
        get() = cachedArtworkName ?: reciterArtworkName(provider, reciterId, arabicName, name).also {
            cachedArtworkName = it
        }
}

@Serializable
data class RecitationCollection(
    val id: String,
    val name: String,
    val items: List<CollectionItem>,
    val updatedAtMs: Long,
    /** Only Favorites keeps reciters. */
    val reciters: List<FavoriteReciter> = emptyList(),
) {
    /** Favorites is pinned: it cannot be renamed, moved or deleted. */
    val isFavorites: Boolean get() = id == FAVORITES_ID

    companion object {
        const val FAVORITES_ID = "favorites"
    }
}
