import Foundation
import Shared

typealias ImportedRecording = com.hashem.tilawa.domain.model.ImportedRecording

/// One surah in one edition, ready to play. An imported recording rides the
/// same queue: see `init(_:)`.
struct QueueItem: Equatable {
    let reciter: Reciter
    let edition: RecitationEdition
    let chapter: Chapter
    /// The imported file this plays. The three above then carry only its title and reciter.
    var imported: ImportedRecording? = nil
    /// Plays the saved file whichever version the catalog lists now, as Downloads does.
    var playsSavedCopy = false

    var recording: SurahRecording {
        imported?.recording
            ?? edition.recording(chapterId: chapter.id, reciterName: reciter.name, reciterArabicName: reciter.arabicName)
    }
}

extension QueueItem {
    /// An imported recording as the queue, the rows and the bar read one: its title where a surah's
    /// name goes and its reciter where a reciter's goes. It has no surah number, edition or timing,
    /// and none is guessed from its title.
    init(_ imported: ImportedRecording) {
        let name = imported.reciter ?? String(localized: "Imported recording")
        let provider = imported.recording.provider
        self.init(
            reciter: Reciter(id: 0, name: name, arabicName: name, provider: provider),
            edition: RecitationEdition(
                id: 0, reciterId: 0, riwayah: Riwayah(id: nil, name: "", arabicName: ""), style: "", serverBaseUrl: "",
                availableSurahs: [], hasTiming: false, isFeatured: false, provider: provider,
                revision: imported.checksumSha256, arabicStyle: "", variant: nil, arabicVariant: nil
            ),
            chapter: Chapter(
                id: 0, name: imported.title, translatedName: "", arabicName: imported.title, versesCount: 0,
                revelationPlace: .MAKKAH
            ),
            imported: imported
        )
    }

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

    /// The surah's audio file, which its length is read from.
    var audioURL: URL? {
        if let imported { return Imports.fileURL(imported) }
        if playsSavedCopy { return Downloads.relativePath(for: self).flatMap(Downloads.fileURL) }
        return URL(string: edition.audioUrl(chapterId: chapter.id))
    }
}
