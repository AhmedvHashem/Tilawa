import Combine
import Shared
import SwiftUI

typealias Chapter = com.hashem.tilawa.domain.model.Chapter
typealias EditionsResult = com.hashem.tilawa.domain.model.EditionsResult
typealias RecitationEdition = com.hashem.tilawa.domain.model.RecitationEdition
typealias Reciter = com.hashem.tilawa.domain.model.Reciter
typealias Riwayah = com.hashem.tilawa.domain.model.Riwayah
typealias SurahRecording = com.hashem.tilawa.domain.model.SurahRecording

struct CatalogKey: Hashable {
    let provider: String
    let id: Int32
}

/// The reciter catalog, loaded once for the whole app: every screen and the
/// library destinations resolve reciters, editions and surahs through it.
@MainActor
final class Catalog: ObservableObject {
    nonisolated static let rules = api.ListeningRules()

    @Published private(set) var reciters: [Reciter] = []
    @Published private(set) var featuredReciters: [Reciter] = []
    @Published private(set) var chapters: [Chapter] = []
    @Published private(set) var isLoading = false
    @Published private(set) var failure: String?

    private(set) var editionsByReciter: [CatalogKey: [RecitationEdition]] = [:]
    /// The core's result and the editions read from it once: its filter answers index into this snapshot.
    private var editionsResult: EditionsResult?
    private var allEditions: [RecitationEdition] = []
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
    private var queueByEdition: [CatalogKey: [QueueItem]] = [:]
    private var reciterSearchKeys: [CatalogKey: (name: String, arabic: String)] = [:]
    private var chapterSearchKeys: [Int32: (name: String, translated: String, arabic: String)] = [:]
    private var editionSearchKeys: [CatalogKey: (arabicStyle: String, arabicRiwayah: String)] = [:]
    private var snapshotKeyCache: [String: String] = [:]
    private let library: api.QuranLibrary
    /// The listener's imported recordings, which favorites, collections, history and the queue hold
    /// beside the catalog's own.
    weak var imports: Imports? {
        // A rename, a deletion or a lost file redraws every row that names the import.
        didSet {
            importsChanged = imports.map { imports in
                imports.$recordings.dropFirst().map { _ in }.merge(with: imports.$missing.dropFirst().map { _ in })
                    .sink { [weak self] in self?.importsRevision += 1 }
            }
        }
    }
    /// Counts the changes to imports, for a view that keeps what it worked out from them.
    @Published private(set) var importsRevision = 0
    private var importsChanged: AnyCancellable?

    private static let styleOrder = ["Murattal", "Mujawwad", "Muʿallim", "مرتل", "مجود", "معلم"]

    init(library: api.QuranLibrary) { self.library = library }

    @Published private(set) var isLoaded = false

    func load() async {
        guard !isLoaded, !isLoading else { return }
        isLoading = true
        failure = nil
        defer { isLoading = false }
        do {
            async let loadedChapters = loadChaptersIfNeeded()
            async let recitersResult = library.reciters()
            async let editionsResult = library.allEditions()

            // Bundled with the app, so saved surahs are named and listed while the network is still slow or gone.
            let resolvedChapters = try await loadedChapters
            if chapters.isEmpty { chapters = resolvedChapters }
            if chapterSearchKeys.isEmpty {
                var chKeys: [Int32: (name: String, translated: String, arabic: String)] = [:]
                chKeys.reserveCapacity(chapters.count)
                for chapter in chapters {
                    chKeys[chapter.id] = (
                        name: Self.rules.searchKey(value: chapter.name),
                        translated: Self.rules.searchKey(value: chapter.translatedName),
                        arabic: Self.rules.searchKey(value: chapter.arabicName)
                    )
                }
                chapterSearchKeys = chKeys
            }
            let (reciters, editions) = try await (recitersResult, editionsResult)
            if let failure = reciters.failure { return fail(failure) }
            if let failure = editions.failure { return fail(failure) }

            let editionList = editions.editions
            // The core returns each reciter's recordings in Tilawa's order, and grouping keeps it.
            let grouped = Dictionary(grouping: editionList) { CatalogKey(provider: $0.provider, id: $0.reciterId) }
            editionsByReciter = grouped
            editionsById = Dictionary(
                editionList.map { (CatalogKey(provider: $0.provider, id: $0.id), $0) },
                uniquingKeysWith: { first, _ in first }
            )
            recitersById = Dictionary(
                reciters.reciters.map { (CatalogKey(provider: $0.provider, id: $0.id), $0) },
                uniquingKeysWith: { first, _ in first }
            )
            var rKeys: [CatalogKey: (name: String, arabic: String)] = [:]
            rKeys.reserveCapacity(reciters.reciters.count)
            for reciter in reciters.reciters {
                rKeys[CatalogKey(provider: reciter.provider, id: reciter.id)] = (
                    name: Self.rules.searchKey(value: reciter.name),
                    arabic: Self.rules.searchKey(value: reciter.arabicName)
                )
            }
            reciterSearchKeys = rKeys

            var eKeys: [CatalogKey: (arabicStyle: String, arabicRiwayah: String)] = [:]
            eKeys.reserveCapacity(editionList.count)
            for edition in editionList {
                eKeys[CatalogKey(provider: edition.provider, id: edition.id)] = (
                    arabicStyle: Self.rules.searchKey(value: edition.arabicStyle),
                    arabicRiwayah: Self.rules.searchKey(value: edition.riwayah.arabicName)
                )
            }
            editionSearchKeys = eKeys

            queueByEdition = [:]
            rebuildDerivedCaches(from: grouped)
            // The shared core picks the choices, so every app offers the same ones.
            riwayahOptions = editions.filterRiwayat.compactMap { riwayah in
                riwayah.id.map { (id: $0, name: riwayah.shortName) }
            }
            moreRiwayahOptions = editions.moreRiwayat.compactMap { riwayah in
                riwayah.id.map { (id: $0, name: riwayah.displayName) }
            }
            let styleName = { (style: String) in
                (style: style, name: editionList.first { $0.style == style }?.displayStyle ?? style)
            }
            styleOptions = editions.filterStyles.map(styleName)
            moreStyleOptions = editions.moreStyles.map(styleName)
            featuredReciters = reciters.reciters.filter { reciter in
                editionsByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)]?.contains(where: \.isFeatured) == true
            }
            self.editionsResult = editions
            allEditions = editionList
            self.reciters = reciters.reciters
            isLoaded = true
        } catch {
            Diagnostics.log.error("Catalog failed to load: \(error.localizedDescription)")
            failure = error.localizedDescription
        }
    }

    private func rebuildDerivedCaches(from grouped: [CatalogKey: [RecitationEdition]]) {
        var styles: [CatalogKey: String] = [:]
        var syncFlags: [CatalogKey: Bool] = [:]

        for (key, list) in grouped {
            var seenStyles = Set<String>()
            let uniqueStyles = list.map(\.displayStyle).filter { seenStyles.insert($0).inserted }
            styles[key] = uniqueStyles
                .sorted { (Self.styleOrder.firstIndex(of: $0) ?? .max) < (Self.styleOrder.firstIndex(of: $1) ?? .max) }
                .prefix(3)
                .joined(separator: " · ")
            syncFlags[key] = list.contains(where: \.hasTiming)
        }

        stylesByReciter = styles
        hasSyncByReciter = syncFlags
    }

    private func loadChaptersIfNeeded() async throws -> [Chapter] {
        chapters.isEmpty ? try await library.chapters() : chapters
    }

    private func fail(_ failure: QuranFailure) {
        Diagnostics.log.error("Catalog failed: \(String(describing: failure.code), privacy: .public)")
        self.failure = failure.message
    }

    /// The core puts the default first when at least one recording has playable surahs.
    func editions(of reciter: Reciter) -> [RecitationEdition] {
        editionsByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? []
    }

    /// The recording each reciter's card opens under these filters, by provider and reciter: their first
    /// in Tilawa's order that matches all of them. One core call answers for the whole grid.
    func matchingEditions(riwayahId: Int32?, style: String?, syncOnly: Bool) -> [CatalogKey: RecitationEdition] {
        guard let editionsResult else { return [:] }
        let indices = editionsResult.matchingEditionIndices(
            selectedRiwayah: riwayahId.map(String.init), selectedStyle: style, syncOnly: syncOnly
        )
        return Self.keyedByReciter(indices, in: allEditions)
    }

    /// The editions at the core's indices into `editions`, by provider and reciter.
    static func keyedByReciter(_ indices: [Int32], in editions: [RecitationEdition]) -> [CatalogKey: RecitationEdition] {
        var result: [CatalogKey: RecitationEdition] = [:]
        result.reserveCapacity(indices.count)
        for index in indices.map(Int.init) where editions.indices.contains(index) {
            let edition = editions[index]
            result[CatalogKey(provider: edition.provider, id: edition.reciterId)] = edition
        }
        return result
    }

    func styles(of reciter: Reciter) -> String {
        stylesByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? ""
    }

    func hasSync(of reciter: Reciter) -> Bool {
        hasSyncByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? false
    }

    /// The catalog's current name for a saved recording's reciter, else the saved snapshot.
    func reciterName(of recording: SurahRecording) -> String {
        if let id = recording.importId {
            return imports?.recording(id)?.reciter ?? String(localized: "Imported recording")
        }
        return reciter(of: recording)?.displayName ?? recording.displayReciterName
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

    /// The surah a saved recording names. An import has none: its title stands where the name goes.
    func chapter(of recording: SurahRecording) -> Chapter? {
        if let id = recording.importId { return imports?.recording(id).map { QueueItem($0).chapter } }
        return chapter(recording.chapterId)
    }

    /// The edition a reciter's shortcuts play: the one their page opens on.
    func preferredEdition(of reciter: Reciter) -> RecitationEdition? {
        guard let first = editions(of: reciter).first, first.availableSurahCount > 0 else { return nil }
        return first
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

    func searchKey(for query: String) -> String {
        Self.rules.searchKey(value: query)
    }

    private func cachedSearchKey(_ value: String) -> String {
        if let cached = snapshotKeyCache[value] { return cached }
        let key = Self.rules.searchKey(value: value)
        if snapshotKeyCache.count < 1024 { snapshotKeyCache[value] = key }
        return key
    }

    func matches(_ reciter: Reciter, queryKey: String) -> Bool {
        if queryKey.isEmpty { return true }
        if let keys = reciterSearchKeys[CatalogKey(provider: reciter.provider, id: reciter.id)] {
            return keys.name.contains(queryKey) || keys.arabic.contains(queryKey)
        }
        return cachedSearchKey(reciter.name).contains(queryKey) || cachedSearchKey(reciter.arabicName).contains(queryKey)
    }

    func matches(_ favorite: FavoriteReciter, queryKey: String) -> Bool {
        if queryKey.isEmpty { return true }
        if let reciter = reciter(of: favorite) {
            return matches(reciter, queryKey: queryKey)
        }
        return cachedSearchKey(favorite.name).contains(queryKey) ||
            (favorite.arabicName.map { cachedSearchKey($0).contains(queryKey) } ?? false)
    }

    func matches(_ chapter: Chapter, queryKey: String, queryNumber: Int32?) -> Bool {
        if queryKey.isEmpty { return true }
        if let queryNumber, queryNumber == chapter.id { return true }
        if let keys = chapterSearchKeys[chapter.id] {
            return keys.name.contains(queryKey) || keys.translated.contains(queryKey) || keys.arabic.contains(queryKey)
        }
        return cachedSearchKey(chapter.name).contains(queryKey) ||
            cachedSearchKey(chapter.translatedName).contains(queryKey) ||
            cachedSearchKey(chapter.arabicName).contains(queryKey)
    }

    func matches(_ recording: SurahRecording, queryKey: String, queryNumber: Int32?) -> Bool {
        if queryKey.isEmpty { return true }
        if let id = recording.importId {
            guard let imported = imports?.recording(id) else { return false }
            return cachedSearchKey(imported.title).contains(queryKey)
                || imported.reciter.map { cachedSearchKey($0).contains(queryKey) } == true
        }
        if let chapter = chapter(recording.chapterId), matches(chapter, queryKey: queryKey, queryNumber: queryNumber) {
            return true
        }
        let reciter = reciter(of: recording)
        if let reciter, matches(reciter, queryKey: queryKey) {
            return true
        }
        let edition = edition(of: recording)
        if let edition, let edKeys = editionSearchKeys[CatalogKey(provider: edition.provider, id: edition.id)] {
            if edKeys.arabicStyle.contains(queryKey) || edKeys.arabicRiwayah.contains(queryKey) {
                return true
            }
        }
        if reciter?.name != recording.reciterName, cachedSearchKey(recording.reciterName).contains(queryKey) {
            return true
        }
        if let reciterArabic = recording.reciterArabicName,
           reciter?.arabicName != reciterArabic,
           cachedSearchKey(reciterArabic).contains(queryKey) {
            return true
        }
        if cachedSearchKey(recording.style).contains(queryKey) {
            return true
        }
        if let arabicStyle = recording.arabicStyle,
           edition?.arabicStyle != arabicStyle,
           cachedSearchKey(arabicStyle).contains(queryKey) {
            return true
        }
        if cachedSearchKey(recording.riwayah).contains(queryKey) {
            return true
        }
        if let arabicRiwayah = recording.arabicRiwayah,
           edition?.riwayah.arabicName != arabicRiwayah,
           cachedSearchKey(arabicRiwayah).contains(queryKey) {
            return true
        }
        return false
    }

    func matches(_ recording: SurahRecording, query: String) -> Bool {
        if query.isEmpty { return true }
        let queryKey = searchKey(for: query)
        return matches(recording, queryKey: queryKey, queryNumber: Int32(queryKey))
    }

    /// A saved recording, or nil when it has left the catalog.
    func item(for recording: SurahRecording) -> QueueItem? { item(for: TrackKey(recording)) }

    func item(for key: TrackKey) -> QueueItem? {
        if let id = key.importId { return imports?.item(id) }
        guard let edition = editionsById[CatalogKey(provider: key.provider, id: key.editionId)],
              edition.hasSurah(key.chapterId),
              let reciter = reciter(of: edition),
              let chapter = chapter(key.chapterId) else { return nil }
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

// Quran content names in the interface language. Reciter names show in the
// interface language alone (the calligraphic artwork carries the Arabic);
// surah names keep the Arabic beside them outside the Arabic interface.

extension Reciter {
    var displayName: String { Interface.isArabic ? arabicName : name }
}

extension Chapter {
    var displayName: String { Interface.isArabic ? arabicName : name }
    /// An import's title stands alone: it has no second name to show beside it.
    var secondaryName: String? { Interface.isArabic || id == 0 ? nil : arabicName }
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
    /// "Reciter, riwayah · style": what tells a surah's row from the same surah in another recording, said aloud.
    var spokenRecording: String { "\(displayReciterName), \(riwayahShortName) · \(displayStyle)" }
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
