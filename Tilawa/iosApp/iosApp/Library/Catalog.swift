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

/// The reciter catalog, loaded once for the whole app.
@MainActor
final class Catalog: ObservableObject {
    nonisolated static let rules = api.ListeningRules()

    @Published private(set) var reciters: [Reciter] = []
    @Published private(set) var featuredReciters: [Reciter] = []
    @Published private(set) var chapters: [Chapter] = []
    @Published private(set) var isLoading = false
    @Published private(set) var failure: String?
    @Published private(set) var isLoaded = false

    private(set) var editionsByReciter: [CatalogKey: [RecitationEdition]] = [:]
    private var editionsResult: EditionsResult?
    private var allEditions: [RecitationEdition] = []
    private(set) var riwayahOptions: [(id: Int32, name: String)] = []
    private(set) var moreRiwayahOptions: [(id: Int32, name: String)] = []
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
    private var loadGeneration = 0
    private let library: api.QuranLibrary
    private let chaptersProvider: (() async throws -> [Chapter])?
    private let recitersProvider: (() async throws -> com.hashem.tilawa.domain.model.RecitersResult)?
    private let editionsProvider: (() async throws -> EditionsResult)?

    private static let styleOrder = ["Murattal", "Mujawwad", "Muʿallim", "مرتل", "مجود", "معلم"]

    init(
        library: api.QuranLibrary,
        chaptersProvider: (() async throws -> [Chapter])? = nil,
        recitersProvider: (() async throws -> com.hashem.tilawa.domain.model.RecitersResult)? = nil,
        editionsProvider: (() async throws -> EditionsResult)? = nil
    ) {
        self.library = library
        self.chaptersProvider = chaptersProvider
        self.recitersProvider = recitersProvider
        self.editionsProvider = editionsProvider
    }

    func load(forceRetry: Bool = false) async {
        guard !isLoaded else { return }
        if isLoading && !forceRetry { return }
        loadGeneration += 1
        let generation = loadGeneration
        isLoading = true
        failure = nil
        defer {
            if loadGeneration == generation {
                isLoading = false
            }
        }
        do {
            async let loadedChapters = loadChaptersIfNeeded()
            async let recitersResult = loadReciters()
            async let editionsResult = loadEditions()

            // Bundled with the app, so saved surahs are named and listed while the network is still slow or gone.
            let resolvedChapters = try await loadedChapters
            guard !Task.isCancelled, loadGeneration == generation else { return }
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
            guard !Task.isCancelled, loadGeneration == generation else { return }
            if let failure = reciters.failure { return fail(failure) }
            if let failure = editions.failure { return fail(failure) }

            let editionList = editions.editions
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

            riwayahOptions = editions.filterRiwayat.compactMap { riwayah in
                riwayah.id.map { (id: $0, name: riwayah.displayName) }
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
        } catch is CancellationError {
            return
        } catch {
            guard loadGeneration == generation else { return }
            Diagnostics.log.error("Catalog failed to load")
            failure = String(localized: "Couldn’t reach the catalog")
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
        guard chapters.isEmpty else { return chapters }
        if let chaptersProvider { return try await chaptersProvider() }
        return try await library.chapters()
    }

    private func loadReciters() async throws -> com.hashem.tilawa.domain.model.RecitersResult {
        if let recitersProvider { return try await recitersProvider() }
        return try await library.reciters()
    }

    private func loadEditions() async throws -> EditionsResult {
        if let editionsProvider { return try await editionsProvider() }
        return try await library.allEditions()
    }

    private func fail(_ failure: QuranFailure) {
        Diagnostics.log.error("Catalog failed: \(String(describing: failure.code), privacy: .public)")
        self.failure = failure.localizedMessage
    }

    func editions(of reciter: Reciter) -> [RecitationEdition] {
        editionsByReciter[CatalogKey(provider: reciter.provider, id: reciter.id)] ?? []
    }

    func matchingEditions(riwayahId: Int32?, style: String?, syncOnly: Bool) -> [CatalogKey: RecitationEdition] {
        guard let editionsResult else { return [:] }
        let indices = editionsResult.matchingEditionIndices(
            selectedRiwayah: riwayahId.map(String.init),
            selectedStyle: style,
            syncOnly: syncOnly
        )
        return Self.keyedByReciter(indices, in: allEditions)
    }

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

    func reciterName(of recording: SurahRecording) -> String {
        reciter(of: recording)?.displayName ?? recording.displayReciterName
    }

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

    func preferredEdition(of reciter: Reciter) -> RecitationEdition? {
        guard let first = editions(of: reciter).first, first.availableSurahCount > 0 else { return nil }
        return first
    }

    func chapters(in edition: RecitationEdition) -> [Chapter] {
        chapters.filter { edition.hasSurah($0.id) }
    }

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

    func item(for key: TrackKey) -> QueueItem? {
        guard let edition = editionsById[CatalogKey(provider: key.provider, id: key.editionId)],
              edition.hasSurah(key.chapterId),
              let reciter = reciter(of: edition),
              let chapter = chapter(key.chapterId) else { return nil }
        return QueueItem(reciter: reciter, edition: edition, chapter: chapter)
    }

    func item(for recording: SurahRecording) -> QueueItem? {
        guard let edition = edition(of: recording),
              edition.hasSurah(recording.chapterId),
              let reciter = reciter(of: edition),
              let chapter = chapter(recording.chapterId) else { return nil }
        return QueueItem(reciter: reciter, edition: edition, chapter: chapter)
    }
}

extension RecitationEdition {
    var riwayahShortName: String { riwayah.shortName }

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

extension Reciter {
    var displayName: String { Interface.isArabic ? arabicName : name }
}

extension Chapter {
    var displayName: String { Interface.isArabic ? arabicName : name }
    var secondaryName: String? { Interface.isArabic ? nil : arabicName }
    var spokenName: String { secondaryName.map { "\(displayName), \($0)" } ?? displayName }
}

extension RecitationEdition {
    var displayStyle: String { Interface.isArabic ? arabicStyle : style }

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
    var displayReciterName: String { Interface.isArabic ? reciterArabicName ?? reciterName : reciterName }
    var displayStyle: String { Interface.isArabic ? arabicStyle ?? style : style }
    var riwayahShortName: String { shortRiwayah(Interface.isArabic ? arabicRiwayah ?? riwayah : riwayah) }
    /// "Reciter, riwayah · style": what tells a surah's row from the same surah in another recording, said aloud.
    var spokenRecording: String { "\(displayReciterName), \(riwayahShortName) · \(displayStyle)" }
}

private func shortRiwayah(_ name: String) -> String {
    var slice = name[...]
    for separator in [" ʿan ", " A'n ", " عن "] {
        if let idx = slice.range(of: separator)?.lowerBound { slice = slice[..<idx] }
    }
    return String(slice)
}
