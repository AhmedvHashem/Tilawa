package com.hashem.tilawa.api

import com.hashem.tilawa.data.LibraryStore
import com.hashem.tilawa.data.QuranRepositoryImpl
import com.hashem.tilawa.data.defaultDownloadStore
import com.hashem.tilawa.data.emptyRecord
import com.hashem.tilawa.data.local.FileDocument
import com.hashem.tilawa.data.local.LocalQuranTextSource
import com.hashem.tilawa.data.local.recordUncaughtCrashes
import com.hashem.tilawa.data.remote.Mp3QuranApi
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.ContentManifest
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.domain.model.ImportedRecording
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.domain.model.recitedVerseNumberAt
import com.hashem.tilawa.domain.model.verseNumberAt
import com.hashem.tilawa.domain.policy.nextAyahStartMs
import com.hashem.tilawa.domain.policy.previousAyahStartMs
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.RIWAYAH_CHIPS
import com.hashem.tilawa.domain.model.STYLE_CHIPS
import com.hashem.tilawa.domain.model.rankedRiwayat
import com.hashem.tilawa.domain.model.rankedStyles
import com.hashem.tilawa.domain.model.SurahResult
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.QuranException
import com.hashem.tilawa.domain.model.QuranErrorCode
import kotlin.coroutines.cancellation.CancellationException

/** The single shared composition root exposed to every native application. */
class QuranLibrary {
    init {
        recordUncaughtCrashes()
    }

    private val localTextSource = LocalQuranTextSource()
    private val downloadStore by lazy { defaultDownloadStore() }
    private val libraryStore = LibraryStore()
    private val repository by lazy {
        QuranRepositoryImpl(
            Mp3QuranApi(Mp3QuranApi.defaultClient()) { FileDocument("catalog-$it.json") },
            localTextSource,
            downloadStore,
        )
    }

    fun contentManifest(): ContentManifest = localTextSource.manifest

    @Throws(Exception::class, CancellationException::class)
    suspend fun reciters(): RecitersResult {
        val (value, failure) = quranRequest { repository.reciters() }
        return RecitersResult(value.orEmpty(), failure)
    }

    @Throws(Exception::class, CancellationException::class)
    suspend fun editions(reciterId: Int): EditionsResult {
        val (value, failure) = quranRequest { repository.editions(reciterId) }
        return EditionsResult(value.orEmpty(), failure)
    }

    /** Every edition in the catalog, for browsing and filtering reciters by riwayah, style and timing, with the filter's choices. */
    @Throws(Exception::class, CancellationException::class)
    suspend fun allEditions(): EditionsResult {
        val (value, failure) = quranRequest { repository.allEditions() }
        val editions = value.orEmpty()
        val riwayat = rankedRiwayat(editions)
        val styles = rankedStyles(editions)
        return EditionsResult(
            editions, failure,
            filterRiwayat = riwayat.take(RIWAYAH_CHIPS), moreRiwayat = riwayat.drop(RIWAYAH_CHIPS),
            filterStyles = styles.take(STYLE_CHIPS), moreStyles = styles.drop(STYLE_CHIPS),
        )
    }

    suspend fun chapters(): List<Chapter> = repository.chapters()

    suspend fun verses(chapterId: Int): List<Verse> = repository.verses(chapterId)

    /**
     * The playing track's text for the reader, one surah at a time. Null unless the track is a compatible Hafs
     * recording, so no app can show this text under another riwayah. Highlight it with [ayahAt].
     */
    fun readerText(track: PlaybackTrack): ReaderText? = repository.readerText(track)

    /** Resolves the playable stream immediately without waiting on remote timing requests. */
    @Throws(Exception::class, CancellationException::class)
    suspend fun surahStream(chapterId: Int, editionId: Int): SurahResult {
        val (value, failure) = quranRequest { repository.playbackStream(chapterId, editionId) }
        return SurahResult(value, failure)
    }

    /** Fetches and validates ayah timing asynchronously; returns an empty list when untimed or degraded. */
    @Throws(Exception::class, CancellationException::class)
    suspend fun surahTiming(chapterId: Int, editionId: Int): List<VerseTiming> =
        quranRequest { repository.timing(chapterId, editionId) }.first.orEmpty()

    @Throws(Exception::class, CancellationException::class)
    suspend fun surah(chapterId: Int, editionId: Int): SurahResult {
        val (value, failure) = quranRequest { repository.playbackTrack(chapterId, editionId) }
        return SurahResult(value, failure)
    }

    fun verseAt(positionMs: Long, timing: List<VerseTiming>): Int? =
        verseNumberAt(positionMs, timing)

    /*
     * Āyah position and navigation for the playing surah, from timing it already loaded, so no timing
     * list crosses the bridge on each clock tick. Each returns null while the surah has no timing.
     */

    /** The āyah at [positionMs]; null in a gap, before āyah 1 or after the last. */
    fun ayahAt(editionId: Int, chapterId: Int, positionMs: Long): Int? =
        repository.cachedTiming(editionId, chapterId)?.let { verseNumberAt(positionMs, it) }

    /**
     * The āyah whose recitation started last at [positionMs], for the reader. Unlike [ayahAt] it lasts through
     * the silence after an āyah and after the last; null only before āyah 1.
     */
    fun recitedAyahAt(editionId: Int, chapterId: Int, positionMs: Long): Int? =
        repository.cachedTiming(editionId, chapterId)?.let { recitedVerseNumberAt(positionMs, it) }

    /** Where Next Āyah seeks. Null after the last āyah, so playback stays in this surah. */
    fun nextAyahStartMs(editionId: Int, chapterId: Int, positionMs: Long): Long? =
        repository.cachedTiming(editionId, chapterId)?.let { nextAyahStartMs(positionMs, it) }

    /** Where Previous Āyah seeks: the previous āyah's start, or 0 from the first. */
    fun previousAyahStartMs(editionId: Int, chapterId: Int, positionMs: Long): Long? =
        repository.cachedTiming(editionId, chapterId)?.let { previousAyahStartMs(positionMs, it) }

    /**
     * The saved copy of a surah, whichever version the catalog lists now, without a request. Null when
     * none is saved. Downloads plays through this; the catalog's own rows play [surahStream], which
     * uses a saved copy only while it is the version the catalog lists.
     */
    @Throws(Exception::class, CancellationException::class)
    suspend fun savedSurah(chapterId: Int, editionId: Int): PlaybackTrack? = repository.savedTrack(chapterId, editionId)

    /** The provider's own file for a surah with its timing, never a saved copy: what a download transfers. */
    @Throws(Exception::class, CancellationException::class)
    suspend fun remoteSurah(chapterId: Int, editionId: Int): SurahResult {
        val (value, failure) = quranRequest { repository.remoteTrack(chapterId, editionId) }
        return SurahResult(value, failure)
    }

    fun download(provider: String, editionId: Int, chapterId: Int): DownloadRecord =
        downloadStore.record(editionId, chapterId, provider)

    /** Enumerate persisted records before any catalog request, including interrupted transfers. */
    fun downloads(): List<DownloadRecord> = downloadStore.all()

    fun beginDownload(provider: String, editionId: Int, chapterId: Int) {
        downloadStore.set(emptyRecord(editionId, chapterId, provider).copy(status = DownloadStatus.DOWNLOADING))
    }

    fun completeDownload(
        chapterId: Int,
        track: PlaybackTrack,
        localPath: String,
        checksumSha256: String,
        byteCount: Long,
        recording: SurahRecording,
    ) {
        require(track.chapterId == chapterId) { "The downloaded chapter does not match the playback track" }
        require(localPath.isNotBlank()) { "A downloaded file path is required" }
        require(checksumSha256.matches(Regex("[0-9a-fA-F]{64}"))) { "A SHA-256 checksum is required" }
        require(byteCount > 0) { "A downloaded file must not be empty" }
        downloadStore.set(
            DownloadRecord(
                editionId = track.identity.editionId,
                chapterId = chapterId,
                status = DownloadStatus.DOWNLOADED,
                localPath = localPath,
                checksumSha256 = checksumSha256.lowercase(),
                byteCount = byteCount,
                identity = track.identity,
                textEditionId = localTextSource.manifest.textEditionId.takeIf {
                    track.verses.isNotEmpty()
                },
                timing = track.timing,
                provider = track.identity.provider,
                recording = recording,
            )
        )
    }

    fun failDownload(provider: String, editionId: Int, chapterId: Int, message: String) {
        downloadStore.set(
            emptyRecord(editionId, chapterId, provider).copy(
                status = DownloadStatus.FAILED,
                failureMessage = message.takeIf { it.isNotBlank() },
            )
        )
    }

    /** Call after the native transfer service confirms this record has no active transfer. */
    fun reconcileDownload(
        provider: String,
        editionId: Int,
        chapterId: Int,
        fileExists: Boolean,
        actualChecksumSha256: String?,
        actualByteCount: Long?,
    ): DownloadRecord = downloadStore.reconcile(
        editionId,
        chapterId,
        fileExists,
        actualChecksumSha256,
        actualByteCount,
        provider,
    )

    fun removeDownload(provider: String, editionId: Int, chapterId: Int) {
        downloadStore.remove(editionId, chapterId, provider)
    }

    // Imported recordings. Newest first; each is one file under a local id.

    fun imports(): List<ImportedRecording> = libraryStore.imports()

    fun addImport(recording: ImportedRecording) = libraryStore.addImport(recording)

    fun updateImport(id: String, title: String, reciter: String?): Boolean = libraryStore.updateImport(id, title, reciter)

    /** Also drops the import from history, every collection and the saved queue. The file is the app's to delete. */
    fun removeImport(id: String): Boolean = libraryStore.removeImport(id)

    // Listening history. Newest first; one session per provider, edition and surah.

    fun sessions(): List<ListeningSession> = libraryStore.sessions()

    fun recordSession(recording: SurahRecording, positionMs: Long, durationMs: Long, ayah: Int?, playedAtMs: Long) =
        libraryStore.recordSession(recording, positionMs, durationMs, ayah, playedAtMs)

    fun removeSession(recording: SurahRecording) = libraryStore.removeSession(recording)

    fun clearHistory() = libraryStore.clearHistory()

    // The play queue, saved so a relaunch restores it rather than the whole edition.

    /** Saves the queue and the surah it is on; an empty queue clears it. */
    fun saveQueue(recordings: List<SurahRecording>, index: Int) = libraryStore.saveQueue(recordings, index)

    /** The saved queue at [recording], the surah a relaunch restores; null to restore its edition. */
    fun restoredQueue(recording: SurahRecording): SavedQueue? = libraryStore.restoredQueue(recording)

    // Collections. Favorites always exists and always comes first.

    fun collections(): List<RecitationCollection> = libraryStore.collections()

    /** Returns null for a blank name. */
    fun createCollection(name: String, nowMs: Long): RecitationCollection? = libraryStore.createCollection(name, nowMs)

    /** False for Favorites, an unknown collection or a blank name. */
    fun renameCollection(id: String, name: String, nowMs: Long): Boolean = libraryStore.renameCollection(id, name, nowMs)

    /** False for Favorites or an unknown collection. Never touches audio files. */
    fun deleteCollection(id: String): Boolean = libraryStore.deleteCollection(id)

    fun moveCollection(id: String, toIndex: Int): Boolean = libraryStore.moveCollection(id, toIndex)

    fun addToCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean =
        libraryStore.addToCollection(id, recording, nowMs)

    fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean =
        libraryStore.removeFromCollection(id, recording, nowMs)

    fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long): Boolean =
        libraryStore.moveCollectionItem(id, fromIndex, toIndex, nowMs)

    /** Keeps a reciter in Favorites; read them from the Favorites collection's `reciters`. */
    fun addFavoriteReciter(provider: String, reciterId: Int, name: String, arabicName: String, nowMs: Long): Boolean =
        libraryStore.addFavoriteReciter(reciterId, name, nowMs, provider, arabicName)

    fun removeFavoriteReciter(provider: String, reciterId: Int, nowMs: Long): Boolean =
        libraryStore.removeFavoriteReciter(reciterId, nowMs, provider)
}

internal suspend fun <T> quranRequest(block: suspend () -> T): Pair<T?, QuranFailure?> = try {
    block() to null
} catch (failure: QuranException) {
    null to QuranFailure(
        failure.code, failure.retryable, when (failure.code) {
            QuranErrorCode.NETWORK -> "Could not connect. Please try again."
            QuranErrorCode.EDITION_NOT_FOUND -> "This recording is no longer available."
            QuranErrorCode.SURAH_UNAVAILABLE -> "This surah is unavailable in the selected recording."
        }
    )
}
