import Shared
@testable import Tilawa
import XCTest

@MainActor
final class RecitersViewModelTests: XCTestCase {
    private let basit = Fixture.basit
    private let namesake = Fixture.namesake
    private let husary = Fixture.husary

    func testUnfilteredListsEveryReciterWithoutAskingTheCore() {
        let catalog = FakeCatalog(reciters: [basit, namesake, husary])
        let model = RecitersViewModel()

        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit, namesake, husary])
        XCTAssertFalse(model.isFiltering)
        XCTAssertNil(model.filteredEdition(of: basit))
        XCTAssertTrue(catalog.requests.isEmpty)
    }

    func testFilterAsksCoreOncePerChangeAndKeysByProviderAndReciter() {
        let mujawwad = Fixture.edition(51, of: basit, style: "Mujawwad")
        let catalog = FakeCatalog(reciters: [basit, namesake, husary], matching: [Fixture.key(basit): mujawwad])
        let model = RecitersViewModel()
        model.riwayahId = 1
        model.style = "Mujawwad"

        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit])
        XCTAssertEqual(model.filteredEdition(of: basit)?.id, 51)
        XCTAssertNil(model.filteredEdition(of: namesake))

        XCTAssertEqual(model.reciters(in: catalog, query: "husary", isActive: true), [])
        XCTAssertEqual(model.reciters(in: catalog, query: "basit", isActive: true), [basit])
        XCTAssertEqual(model.reciters(in: catalog, query: "عبدالباسط", isActive: true), [basit])
        XCTAssertEqual(catalog.requests, [FakeCatalog.Request(riwayahId: 1, style: "Mujawwad", syncOnly: false)])

        model.syncOnly = true
        _ = model.reciters(in: catalog, query: "basit", isActive: true)
        XCTAssertEqual(catalog.requests.last, FakeCatalog.Request(riwayahId: 1, style: "Mujawwad", syncOnly: true))
        XCTAssertEqual(catalog.requests.count, 2)
    }

    func testClearFiltersRestoresAllReciters() {
        let catalog = FakeCatalog(reciters: [basit, husary])
        let model = RecitersViewModel()
        model.syncOnly = true
        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [])

        model.clearFilters()
        XCTAssertFalse(model.isFiltering)
        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit, husary])
        XCTAssertNil(model.filteredEdition(of: basit))
    }

    func testRouterOpenRecordingSetsLinkAndBackKeepsFilters() {
        let filtered = Fixture.edition(51, of: basit, style: "Mujawwad")
        let model = RecitersViewModel()
        model.style = "Mujawwad"
        let router = AppRouter()
        router.tab = .reciters
        router.openRecording(filtered, of: basit)

        XCTAssertEqual(router.recordingLink?.editionId, 51)
        XCTAssertEqual(router.recordingLink?.provider, basit.provider)
        router.recitersPath.removeAll()
        XCTAssertEqual(model.style, "Mujawwad")
    }

    func testEmptyCatalogNoResultsAndOfflineRetryRecovery() async {
        var shouldFail = true
        let edition = Fixture.edition(53, of: basit, style: "Murattal")
        let catalog = Catalog(
            library: api.QuranLibrary(),
            chaptersProvider: { [Fixture.chapter(1)] },
            recitersProvider: {
                if shouldFail {
                    return com.hashem.tilawa.domain.model.RecitersResult(
                        reciters: [],
                        failure: QuranFailure(code: .NETWORK, retryable: true, message: "Offline")
                    )
                }
                return com.hashem.tilawa.domain.model.RecitersResult(reciters: [self.basit], failure: nil)
            },
            editionsProvider: {
                EditionsResult(editions: [edition], failure: nil, filterRiwayat: [], moreRiwayat: [], filterStyles: [], moreStyles: [])
            }
        )

        // Offline error surfaces localized failure without loaded reciters.
        await catalog.load()
        XCTAssertFalse(catalog.isLoaded)
        XCTAssertNotNil(catalog.failure)

        // Retry recovers cleanly into loaded content.
        shouldFail = false
        await catalog.load()
        XCTAssertTrue(catalog.isLoaded)
        XCTAssertNil(catalog.failure)

        let model = RecitersViewModel()
        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit])
        XCTAssertEqual(model.reciters(in: catalog, query: "nonexistent-reciter", isActive: true), [])

        // Empty loaded catalog yields empty reciter list cleanly.
        let emptyCatalog = FakeCatalog(reciters: [])
        XCTAssertEqual(model.reciters(in: emptyCatalog, query: "", isActive: true), [])
    }

    func testSupersededCatalogLoadIgnoresStaleResponse() async {
        let basit = self.basit
        let husary = self.husary
        let basitEdition = Fixture.edition(53, of: basit, style: "Murattal")
        let husaryEdition = Fixture.edition(118, of: husary, style: "Murattal")
        var callCount = 0
        let catalog = Catalog(
            library: api.QuranLibrary(),
            chaptersProvider: { [Fixture.chapter(1)] },
            recitersProvider: {
                callCount += 1
                let currentCall = callCount
                if currentCall == 1 {
                    try await Task.sleep(for: .milliseconds(150))
                    return com.hashem.tilawa.domain.model.RecitersResult(reciters: [basit], failure: nil)
                }
                return com.hashem.tilawa.domain.model.RecitersResult(reciters: [husary], failure: nil)
            },
            editionsProvider: {
                EditionsResult(
                    editions: [basitEdition, husaryEdition],
                    failure: nil,
                    filterRiwayat: [],
                    moreRiwayat: [],
                    filterStyles: [],
                    moreStyles: []
                )
            }
        )

        let first = Task { await catalog.load() }
        try? await Task.sleep(for: .milliseconds(20))
        // Supersede the slow first load without waiting for it to unwind; stale response must be ignored.
        await catalog.load(forceRetry: true)
        await first.value

        XCTAssertTrue(catalog.isLoaded)
        XCTAssertEqual(catalog.reciters, [husary])
    }
}

@MainActor
private final class FakeCatalog: ReciterCatalog {
    struct Request: Equatable {
        let riwayahId: Int32?
        let style: String?
        let syncOnly: Bool
    }

    let isLoaded = true
    let reciters: [Reciter]
    private let matching: [CatalogKey: RecitationEdition]
    private(set) var requests: [Request] = []

    init(reciters: [Reciter], matching: [CatalogKey: RecitationEdition] = [:]) {
        self.reciters = reciters
        self.matching = matching
    }

    func searchKey(for query: String) -> String {
        Catalog.rules.searchKey(value: query)
    }

    func matches(_ reciter: Reciter, queryKey: String) -> Bool {
        if queryKey.isEmpty { return true }
        return Catalog.rules.searchKey(value: reciter.name).contains(queryKey) ||
            Catalog.rules.searchKey(value: reciter.arabicName).contains(queryKey)
    }

    func matchingEditions(riwayahId: Int32?, style: String?, syncOnly: Bool) -> [CatalogKey: RecitationEdition] {
        requests.append(Request(riwayahId: riwayahId, style: style, syncOnly: syncOnly))
        return matching
    }
}
