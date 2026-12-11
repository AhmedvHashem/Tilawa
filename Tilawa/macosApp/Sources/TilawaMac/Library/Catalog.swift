import Shared
import SwiftUI

struct CatalogKey: Hashable {
    let provider: String
    let id: Int32
}

/// One surah in one edition, ready to play.
struct QueueItem: Equatable {
    let reciter: Reciter
    let edition: RecitationEdition
    let chapter: Chapter

    var recording: SurahRecording {
        edition.recording(chapterId: chapter.id, reciterName: reciter.name, reciterArabicName: reciter.arabicName)
    }
}

extension QueueItem {
    /// The surah's audio file, which its length is read from.
    var audioURL: URL? { URL(string: edition.audioUrl(chapterId: chapter.id)) }
}

/// The reciter catalog, loaded once for the whole app: every screen and the
/// library destinations resolve reciters, editions and surahs through it.
@MainActor
final class Catalog: ObservableObject {
    @Published private(set) var reciters: [Reciter] = []
    @Published private(set) var chapters: [Chapter] = []
    @Published private(set) var isLoading = false
    @Published private(set) var failure: String?

    private(set) var editionsByReciter: [CatalogKey: [RecitationEdition]] = [:]
    /// The riwayah filter's chips, by short name, and the rest for its More menu, by full name.
    private(set) var riwayahOptions: [(id: Int32, name: String)] = []
    private(set) var moreRiwayahOptions: [(id: Int32, name: String)] = []
    /// The canonical style, filtered on, and its name in the interface language.
    private(set) var styleOptions: [(style: String, name: String)] = []
    private(set) var moreStyleOptions: [(style: String, name: String)] = []
    private var recitersById: [CatalogKey: Reciter] = [:]
    private var editionsById: [CatalogKey: RecitationEdition] = [:]
    private var stylesByReciter: [CatalogKey: String] = [:]
    private var hasSyncByReciter: [CatalogKey: Bool] = [:]
    private var preferredEditionByReciter: [CatalogKey: RecitationEdition] = [:]
    private var queueByEdition: [CatalogKey: [QueueItem]] = [:]
    private let library: QuranLibrary

    private static let styleOrder = ["Murattal", "Mujawwad", "Muʿallim", "مرتل", "مجود", "معلم"]

    init(library: QuranLibrary) { self.library = library }

    var isLoaded: Bool { !reciters.isEmpty }

    func load() async {
        guard !isLoaded, !isLoading else { return }
        isLoading = true
        failure = nil
        defer { isLoading = false }
        do {
            async let loadedChapters = loadChaptersIfNeeded()
            async let recitersResult = library.reciters()
            async let editionsResult = library.allEditions()

            let (resolvedChapters, reciters, editions) = try await (loadedChapters, recitersResult, editionsResult)
            if chapters.isEmpty { chapters = resolvedChapters }
            if let failure = reciters.failure { return fail(failure) }
            if let failure = editions.failure { return fail(failure) }

            let grouped = Dictionary(grouping: editions.editions) { CatalogKey(provider: $0.provider, id: $0.reciterId) }
            editionsByReciter = grouped.mapValues(RecordingOrder.sorted)
            editionsById = Dictionary(
                editions.editions.map { (CatalogKey(provider: $0.provider, id: $0.id), $0) },
                uniquingKeysWith: { first, _ in first }
            )
            recitersById = Dictionary(
                reciters.reciters.map { (CatalogKey(provider: $0.provider, id: $0.id), $0) },
                uniquingKeysWith: { first, _ in first }
            )
            queueByEdition = [:]
            rebuildDerivedCaches(from: grouped)
            // The shared core picks the choices, so every app offers the same ones.
            riwayahOptions = editions.filterRiwayat.compactMap { riwayah in
                riwayah.id.map { (id: $0.int32Value, name: riwayah.shortName) }
            }
            moreRiwayahOptions = editions.moreRiwayat.compactMap { riwayah in
                riwayah.id.map { (id: $0.int32Value, name: riwayah.displayName) }
            }
            let styleName = { (style: String) in
                (style: style, name: editions.editions.first { $0.style == style }?.displayStyle ?? style)
            }
            styleOptions = editions.filterStyles.map(styleName)
            moreStyleOptions = editions.moreStyles.map(styleName)
            self.reciters = reciters.reciters
        } catch {
            Diagnostics.log.error("Catalog failed to load: \(error.localizedDescription)")
            failure = error.localizedDescription
        }
    }

    private func rebuildDerivedCaches(from grouped: [CatalogKey: [RecitationEdition]]) {
        var styles: [CatalogKey: String] = [:]
        var syncFlags: [CatalogKey: Bool] = [:]
        var preferred: [CatalogKey: RecitationEdition] = [:]

        for (key, list) in grouped {
            var seenStyles = Set<String>()
            let uniqueStyles = list.map(\.displayStyle).filter { seenStyles.insert($0).inserted }
            styles[key] = uniqueStyles
                .sorted { (Self.styleOrder.firstIndex(of: $0) ?? .max) < (Self.styleOrder.firstIndex(of: $1) ?? .max) }
                .prefix(3)
                .joined(separator: " · ")
            syncFlags[key] = list.contains(where: \.hasTiming)
            preferred[key] = RecordingOrder.sorted(list).first
        }

        stylesByReciter = styles
        hasSyncByReciter = syncFlags
        preferredEditionByReciter = preferred
    }

    private func loadChaptersIfNeeded() async throws -> [Chapter] {
        chapters.isEmpty ? try await library.chapters() : chapters
    }

    private func fail(_ failure: QuranFailure) {
        Diagnostics.log.error("Catalog failed: \(String(describing: failure.code), privacy: .public)")
        self.failure = failure.message
    }

    /// A reciter's recordings in Tilawa's order (`RecordingOrder`).
    func editions(of reciter: Reciter) -> [RecitationEdition] {
        editionsByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? []
    }

    func styles(of reciter: Reciter) -> String {
        stylesByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? ""
    }

    func hasSync(of reciter: Reciter) -> Bool {
        hasSyncByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? false
    }

    /// The catalog's current name for a saved recording's reciter, else the saved snapshot.
    func reciterName(of recording: SurahRecording) -> String {
        reciter(of: recording)?.displayName ?? recording.displayReciterName
    }

    /// The catalog's short riwayah for a saved recording, else the saved snapshot's.
    func riwayahShortName(of recording: SurahRecording) -> String {
        edition(of: recording)?.riwayahShortName ?? recording.riwayahShortName
    }

    func reciter(of recording: SurahRecording) -> Reciter? {
        recitersById[CatalogKey(provider: recording.provider, id: recording.reciterId)]
    }

    func reciter(of edition: RecitationEdition) -> Reciter? {
        recitersById[CatalogKey(provider: edition.provider, id: edition.reciterId)]
    }

    func reciter(of favorite: FavoriteReciter) -> Reciter? {
        recitersById[CatalogKey(provider: favorite.provider, id: favorite.reciterId)]
    }

    func edition(of recording: SurahRecording) -> RecitationEdition? {
        editionsById[CatalogKey(provider: recording.provider, id: recording.editionId)]
    }

    func chapter(_ id: Int32) -> Chapter? {
        chapters.indices.contains(Int(id) - 1) ? chapters[Int(id) - 1] : nil
    }

    /// The edition a reciter's shortcuts play: the one their page opens on.
    func preferredEdition(of reciter: Reciter) -> RecitationEdition? {
        preferredEditionByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)]
    }

    /// The edition's surahs in muṣḥaf order. Unavailable surahs are never listed.
    func chapters(in edition: RecitationEdition) -> [Chapter] {
        chapters.filter { edition.hasSurah($0.id) }
    }

    /// Every available surah of an edition, as a queue.
    func queue(_ edition: RecitationEdition) -> [QueueItem] {
        let key = CatalogKey(provider: edition.provider, id: edition.id)
        if let cached = queueByEdition[key] { return cached }
        guard let reciter = reciter(of: edition) else { return [] }
        let items = chapters(in: edition).map { QueueItem(reciter: reciter, edition: edition, chapter: $0) }
        queueByEdition[key] = items
        return items
    }

    /// A saved recording, or nil when it has left the catalog.
    func item(for recording: SurahRecording) -> QueueItem? {
        guard let edition = edition(of: recording),
              edition.hasSurah(recording.chapterId),
              let reciter = reciter(of: edition),
              let chapter = chapter(recording.chapterId) else { return nil }
        return QueueItem(reciter: reciter, edition: edition, chapter: chapter)
    }
}

extension RecitationEdition {
    /// The short riwayah name, for chips and narrow columns.
    var riwayahShortName: String { riwayah.shortName }

    /// Bitmask test over `availableSurahsLow`/`availableSurahsHigh` to avoid bridging Kotlin `Set<Int>`.
    func hasSurah(_ chapterId: Int32) -> Bool {
        guard chapterId >= 1, chapterId <= 114 else { return false }
        let bit = Int(chapterId - 1)
        if bit < 64 {
            return (UInt64(bitPattern: availableSurahsLow) & (UInt64(1) << bit)) != 0
        }
        return (UInt64(bitPattern: availableSurahsHigh) & (UInt64(1) << (bit - 64))) != 0
    }

    var availableSurahCount: Int {
        UInt64(bitPattern: availableSurahsLow).nonzeroBitCount +
            UInt64(bitPattern: availableSurahsHigh).nonzeroBitCount
    }
}

// Quran content names in the interface language. An Arabic interface shows
// the Arabic name alone; any other shows its own name with the Arabic after it.

extension Reciter {
    var displayName: String { Interface.isArabic ? arabicName : name }
    /// The Arabic name beside the name, or nil in the Arabic interface.
    var secondaryName: String? { Interface.isArabic ? nil : arabicName }
    var spokenName: String { secondaryName.map { "\(displayName), \($0)" } ?? displayName }
}

extension Chapter {
    var displayName: String { Interface.isArabic ? arabicName : name }
    var secondaryName: String? { Interface.isArabic ? nil : arabicName }
    var spokenName: String { secondaryName.map { "\(displayName), \($0)" } ?? displayName }
}

extension RecitationEdition {
    var displayStyle: String { Interface.isArabic ? arabicStyle : style }
    /// The style and what sets this recording apart, as `Mujawwad · Tawassuṭ`.
    var recordingName: String {
        let detail = Interface.isArabic ? arabicVariant : variant
        let name = detail.map { "\(displayStyle) · \($0)" } ?? displayStyle
        return Interface.isArabic ? name.arabicIndicDigits : name
    }
}

extension Riwayah {
    var displayName: String { Interface.isArabic ? arabicName : name }
    var shortName: String { shortRiwayah(displayName) }
}

extension FavoriteReciter {
    var displayName: String { Interface.isArabic ? arabicName ?? name : name }
}

extension SurahRecording {
    /// The saved names, for a recording no longer in the catalog. Documents
    /// written before the Arabic interface hold English names only.
    var displayReciterName: String { Interface.isArabic ? reciterArabicName ?? reciterName : reciterName }
    var displayStyle: String { Interface.isArabic ? arabicStyle ?? style : style }
    var riwayahShortName: String { shortRiwayah(Interface.isArabic ? arabicRiwayah ?? riwayah : riwayah) }
}

/// `Ḥafṣ` from `Ḥafṣ ʿan ʿĀṣim` and `حفص` from `حفص عن عاصم`; also reads names
/// saved before the formal spelling (`Hafs A'n Assem`).
private func shortRiwayah(_ name: String) -> String {
    var slice = name[...]
    for separator in [" ʿan ", " A'n ", " عن "] {
        if let idx = slice.range(of: separator)?.lowerBound { slice = slice[..<idx] }
    }
    return String(slice)
}
