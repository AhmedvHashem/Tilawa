package com.hashem.tilawa.domain

import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.domain.model.VerseTiming

/**
 * The domain's port onto the Quran catalogue. Implemented in `data`, so nothing
 * below this interface knows about HTTP, JSON, or external APIs.
 */
internal interface QuranRepository {
    suspend fun reciters(): List<Reciter>
    /** The reciter's recordings in Tilawa's order (`inRecordingOrder`); the first is the default. */
    suspend fun editions(reciterId: Int): List<RecitationEdition>
    /** Every reciter's recordings together, each reciter in Tilawa's order. */
    suspend fun allEditions(): List<RecitationEdition>
    suspend fun chapters(): List<Chapter>
    suspend fun verses(chapterId: Int): List<Verse>

    /** The track's text for the reader; null unless the bundled text is verified for its recording. */
    fun readerText(track: PlaybackTrack): ReaderText? = null
    suspend fun playbackStream(chapterId: Int, editionId: Int): PlaybackTrack
    suspend fun timing(chapterId: Int, editionId: Int): List<VerseTiming>?
    /** The validated timing a previous call cached, without a request. */
    fun cachedTiming(editionId: Int, chapterId: Int): List<VerseTiming>? = null
    /** The saved copy, whichever version the catalog lists now; null when none is saved. */
    suspend fun savedTrack(chapterId: Int, editionId: Int): PlaybackTrack? = null
    /** The provider's own file with its timing, never a saved copy. */
    suspend fun remoteTrack(chapterId: Int, editionId: Int): PlaybackTrack = playbackTrack(chapterId, editionId)
    suspend fun playbackTrack(chapterId: Int, editionId: Int): PlaybackTrack {
        val stream = playbackStream(chapterId, editionId)
        if (stream.timing != null) return stream
        return stream.copy(timing = timing(chapterId, editionId))
    }
}
