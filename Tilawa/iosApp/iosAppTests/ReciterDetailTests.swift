import Shared
@testable import Tilawa
import XCTest

@MainActor
final class ReciterDetailTests: XCTestCase {
    func testMissingRecordingNeverOpensTheDefaultOrAnotherProvider() {
        let editions = [
            Fixture.edition(53, of: Fixture.basit, style: "Murattal"),
            Fixture.edition(51, of: Fixture.basit, style: "Mujawwad"),
        ]
        XCTAssertEqual(ReciterDetailView.selectedEdition(in: editions, selection: nil)?.id, 53)
        let link = CatalogKey(provider: Fixture.basit.provider, id: 51)
        XCTAssertEqual(ReciterDetailView.selectedEdition(in: editions, selection: link)?.id, 51)
        XCTAssertNil(ReciterDetailView.selectedEdition(in: [editions[0]], selection: link))
        let other = CatalogKey(provider: Fixture.namesake.provider, id: 51)
        XCTAssertNil(ReciterDetailView.selectedEdition(in: editions, selection: other))
    }

    func testRecordingTabNumbersDuplicateStylesAndGroupsByRiwayah() {
        let ed1 = Fixture.edition(53, of: Fixture.basit, style: "Murattal")
        let ed2 = Fixture.edition(54, of: Fixture.basit, style: "Murattal")
        let ed3 = Fixture.edition(51, of: Fixture.basit, style: "Mujawwad")
        let tabs = RecordingTab.tabs([ed1, ed2, ed3])
        XCTAssertEqual(tabs.count, 1)
        XCTAssertEqual(tabs[0].editions.count, 3)

        let names = RecordingTab.names(tabs[0].editions)
        XCTAssertEqual(names.count, 3)
        XCTAssertEqual(names[0], "Murattal")
        XCTAssertTrue(names[1].hasPrefix("Murattal "))
        XCTAssertEqual(names[2], "Mujawwad")
    }
}
