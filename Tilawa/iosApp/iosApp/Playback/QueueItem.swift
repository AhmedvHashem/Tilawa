import Foundation
import Shared

/// One surah in one edition, ready to queue and play.
struct QueueItem: Equatable {
    let reciter: Reciter
    let edition: RecitationEdition
    let chapter: Chapter

    var recording: SurahRecording {
        edition.recording(chapterId: chapter.id, reciterName: reciter.name, reciterArabicName: reciter.arabicName)
    }

    var audioURL: URL? {
        URL(string: edition.audioUrl(chapterId: chapter.id))
    }
}
