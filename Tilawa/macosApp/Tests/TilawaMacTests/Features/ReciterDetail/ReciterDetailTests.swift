import Shared
@testable import TilawaMac
import XCTest

@MainActor
final class ReciterDetailTests: XCTestCase {
    func testMissingRecordingNeverOpensTheDefaultOrAnotherProvider() {
        let editions = [Fixture.edition(53, of: Fixture.basit, style: "Murattal"),
                        Fixture.edition(51, of: Fixture.basit, style: "Mujawwad")]
        XCTAssertEqual(ReciterDetailView.selectedEdition(in: editions, selection: nil)?.id, 53)
        let link = CatalogKey(provider: Fixture.basit.provider, id: 51)
        XCTAssertEqual(ReciterDetailView.selectedEdition(in: editions, selection: link)?.id, 51)
        XCTAssertNil(ReciterDetailView.selectedEdition(in: [editions[0]], selection: link))
        let other = CatalogKey(provider: Fixture.namesake.provider, id: 51)
        XCTAssertNil(ReciterDetailView.selectedEdition(in: editions, selection: other))
    }
}
