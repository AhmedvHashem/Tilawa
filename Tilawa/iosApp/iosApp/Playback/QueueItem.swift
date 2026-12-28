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
