import Shared
@testable import TilawaMac
import XCTest

@MainActor
final class RecitersViewModelTests: XCTestCase {
    private let basit = Fixture.basit, namesake = Fixture.namesake, husary = Fixture.husary

    func testOpenAndPlayUseTheSameRecordingAndBackKeepsFilters() {
        let preferred = Fixture.edition(53, of: basit, style: "Murattal")
        let filtered = Fixture.edition(51, of: basit, style: "Mujawwad")
        let catalog = FakeCatalog(reciters: [basit], matching: [Fixture.key(basit): filtered])
        let model = RecitersViewModel()
        model.style = "Mujawwad"
        _ = model.reciters(in: catalog, query: "basit", isActive: true)
        let router = AppRouter()
        router.destination = .reciters
        var played: [Int32] = []
        let actions = ReciterCardActions(
            reciter: basit, filtered: model.filteredEdition(of: basit), preferred: preferred,
            navigator: Navigator(router), play: { played.append($0.id) }
        )
        actions.open()
        XCTAssertEqual(router.recordingLink?.editionId, 51)
        XCTAssertEqual(router.recordingLink?.provider, basit.provider)
        router.popToRoot()
        XCTAssertEqual(model.style, "Mujawwad")
        actions.play?()
        XCTAssertEqual(played, [51])

        let home = ReciterCardActions(reciter: basit, filtered: nil, preferred: preferred,
                                      navigator: Navigator(router), play: { played.append($0.id) })
        home.open()
        XCTAssertNil(router.recordingLink)
        home.play?()
        XCTAssertEqual(played, [51, 53])
    }

    func testEmptyFilteredRecordingCanOpenButCannotPlayAnotherEdition() {
        let router = AppRouter()
        router.destination = .reciters
        let actions = ReciterCardActions(
            reciter: basit, filtered: Fixture.edition(51, of: basit, style: "Mujawwad", surahs: []),
            preferred: Fixture.edition(53, of: basit, style: "Murattal"),
            navigator: Navigator(router), play: { _ in XCTFail("An empty selection cannot play") }
        )
        actions.open()
        XCTAssertEqual(router.recordingLink?.editionId, 51)
        XCTAssertNil(actions.play)
    }

    func testUnfilteredListsEveryReciterWithoutAskingTheCore() {
        let catalog = FakeCatalog(reciters: [basit, namesake, husary])
        let model = RecitersViewModel()

        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit, namesake, husary])
        XCTAssertFalse(model.isFiltering)
        XCTAssertNil(model.filteredEdition(of: basit))
        XCTAssertTrue(catalog.requests.isEmpty)
    }

    func testFilterAsksTheCoreOncePerChangeAndKeysByProviderAndReciter() {
        let mujawwad = Fixture.edition(51, of: basit, style: "Mujawwad")
        let catalog = FakeCatalog(reciters: [basit, namesake, husary], matching: [Fixture.key(basit): mujawwad])
        let model = RecitersViewModel()
        model.riwayahId = 1
        model.style = "Mujawwad"

        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit])
        XCTAssertEqual(model.filteredEdition(of: basit)?.id, 51)
        XCTAssertNil(model.filteredEdition(of: namesake))
        // Typing narrows the same answer; only a filter change asks again.
        XCTAssertEqual(model.reciters(in: catalog, query: "husary", isActive: true), [])
        XCTAssertEqual(model.reciters(in: catalog, query: "basit", isActive: true), [basit])
        XCTAssertEqual(catalog.requests, [FakeCatalog.Request(riwayahId: 1, style: "Mujawwad", syncOnly: false)])

        model.syncOnly = true
        _ = model.reciters(in: catalog, query: "basit", isActive: true)
        XCTAssertEqual(catalog.requests.last, FakeCatalog.Request(riwayahId: 1, style: "Mujawwad", syncOnly: true))
        XCTAssertEqual(catalog.requests.count, 2)
    }

    func testHiddenScreenKeepsItsLastResult() {
        let catalog = FakeCatalog(reciters: [basit, husary])
        let model = RecitersViewModel()

        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit, husary])
        XCTAssertEqual(model.reciters(in: catalog, query: "husary", isActive: false), [basit, husary])
        XCTAssertEqual(model.reciters(in: catalog, query: "husary", isActive: true), [husary])
    }

    func testClearFiltersShowsEveryReciterAgain() {
        let catalog = FakeCatalog(reciters: [basit, husary])
        let model = RecitersViewModel()
        model.syncOnly = true
        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [])

        model.clearFilters()
        XCTAssertFalse(model.isFiltering)
        XCTAssertEqual(model.reciters(in: catalog, query: "", isActive: true), [basit, husary])
        XCTAssertNil(model.filteredEdition(of: basit))
    }
}

/// Matches names by plain lowercase search and answers filters from a fixed table.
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

    func searchKey(for query: String) -> String { query.lowercased() }

    func matches(_ reciter: Reciter, queryKey: String) -> Bool {
        queryKey.isEmpty || reciter.name.lowercased().contains(queryKey)
    }

    func matchingEditions(riwayahId: Int32?, style: String?, syncOnly: Bool) -> [CatalogKey: RecitationEdition] {
        requests.append(Request(riwayahId: riwayahId, style: style, syncOnly: syncOnly))
        return matching
    }
}
