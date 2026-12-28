package com.hashem.tilawa.playback

import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.SurahRecording
import java.util.UUID

/** One surah in one edition, ready to queue or play. */
data class QueueItem(
    val reciter: Reciter,
    val edition: RecitationEdition,
    val chapter: Chapter,
    /** Plays the copy kept on this device whichever version the catalog lists now: a Downloads row. */
    val playsSavedCopy: Boolean = false,
) {
    val recording: SurahRecording
        get() = edition.recording(
            chapterId = chapter.id,
            reciterName = reciter.name,
            reciterArabicName = reciter.arabicName,
        )

    val audioUrl: String
        get() = edition.audioUrl(chapter.id)

    companion object {
        /** A saved surah whose recording left the catalog, under the names it was saved with. */
        fun saved(recording: SurahRecording, chapter: Chapter, revision: String, hasTiming: Boolean) = QueueItem(
            reciter = Reciter(
                id = recording.reciterId,
                name = recording.reciterName,
                arabicName = recording.reciterArabicName ?: recording.reciterName,
                provider = recording.provider,
            ),
            edition = RecitationEdition(
                id = recording.editionId,
                reciterId = recording.reciterId,
                riwayah = Riwayah(id = null, name = recording.riwayah, arabicName = recording.arabicRiwayah ?: recording.riwayah),
                style = recording.style,
                serverBaseUrl = "",
                availableSurahs = setOf(chapter.id),
                hasTiming = hasTiming,
                provider = recording.provider,
                revision = revision,
                arabicStyle = recording.arabicStyle ?: recording.style,
            ),
            chapter = chapter,
            playsSavedCopy = true,
        )
    }
}

/** One occurrence in the play queue; stable ID allows duplicate surahs to move independently. */
data class QueueEntry(
    val id: String = UUID.randomUUID().toString(),
    val item: QueueItem,
)

/** One āyah interval in milliseconds, used by the āyah lens. */
data class AyahSpan(
    val ayah: Int,
    val startMs: Long,
    val endMs: Long,
)
