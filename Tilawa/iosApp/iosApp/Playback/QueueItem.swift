import Foundation
import Shared

/// One surah in one edition, ready to queue and play.
struct QueueItem: Equatable {
    let reciter: Reciter
    let edition: RecitationEdition
    let chapter: Chapter
    /// Plays the file Downloads lists, whichever version the catalog names now.
    var playsSavedCopy = false

    var recording: SurahRecording {
        edition.recording(chapterId: chapter.id, reciterName: reciter.name, reciterArabicName: reciter.arabicName)
    }

    var audioURL: URL? {
        // A saved copy's length is read from its file, which needs no connection.
        if playsSavedCopy { return Downloads.relativePath(for: self).flatMap(Downloads.fileURL) }
        return URL(string: edition.audioUrl(chapterId: chapter.id))
    }
}

extension QueueItem {
    /// A saved surah under the names it was saved with, which Downloads lists and plays without the catalog.
    init(saved recording: SurahRecording, chapter: Chapter, revision: String, hasTiming: Bool) {
        self.init(
            reciter: Reciter(
                id: recording.reciterId, name: recording.reciterName,
                arabicName: recording.reciterArabicName ?? recording.reciterName, provider: recording.provider
            ),
            edition: RecitationEdition(
                id: recording.editionId, reciterId: recording.reciterId,
                riwayah: Riwayah(id: nil, name: recording.riwayah, arabicName: recording.arabicRiwayah ?? recording.riwayah),
                style: recording.style, serverBaseUrl: "", availableSurahs: [chapter.id], hasTiming: hasTiming,
                isFeatured: false, provider: recording.provider, revision: revision,
                arabicStyle: recording.arabicStyle ?? recording.style, variant: nil, arabicVariant: nil
            ),
            chapter: chapter,
            playsSavedCopy: true
        )
    }
}
