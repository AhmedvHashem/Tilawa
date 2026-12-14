import Shared
@testable import TilawaMac
import XCTest

@MainActor
final class CatalogTests: XCTestCase {
    func testEmptyRecordingHasNoDefaultButStillMatchesItsStyle() {
        let empty = Fixture.edition(51, of: Fixture.basit, style: "Mujawwad", surahs: [])
        let result = EditionsResult(editions: [empty], failure: nil, filterRiwayat: [], moreRiwayat: [], filterStyles: [], moreStyles: [])
        XCTAssertTrue(result.matchingEditionIndices(selectedRiwayah: nil, selectedStyle: nil, syncOnly: false).isEmpty)
        XCTAssertEqual(result.matchingEditionIndices(selectedRiwayah: nil, selectedStyle: "Mujawwad", syncOnly: false), [0])
    }

    /// The core's answer through the real binding: Abdul Basit opens on his Ḥafṣ
    /// Murattal (53) unfiltered and on his Mujawwad (51) under that filter, and a
    /// reciter with the same id at another provider keeps its own recording.
    func testMatchingEditionsKeysTheCoresChoiceByProviderAndReciter() {
        let editions = [
            Fixture.edition(53, of: Fixture.basit, style: "Murattal"),
            Fixture.edition(51, of: Fixture.basit, style: "Mujawwad"),
            Fixture.edition(51, of: Fixture.namesake, style: "Mujawwad"),
        ]
        let result = EditionsResult(editions: editions, failure: nil, filterRiwayat: [], moreRiwayat: [], filterStyles: [], moreStyles: [])
        func chosen(riwayah: String? = nil, style: String? = nil, syncOnly: Bool = false) -> [CatalogKey: Int32] {
            let indices = result.matchingEditionIndices(selectedRiwayah: riwayah, selectedStyle: style, syncOnly: syncOnly)
            return Catalog.keyedByReciter(indices, in: editions).mapValues(\.id)
        }
        let basit = Fixture.key(Fixture.basit), namesake = Fixture.key(Fixture.namesake)

        XCTAssertEqual(chosen(), [basit: 53, namesake: 51])
        XCTAssertEqual(chosen(riwayah: "1", style: "Mujawwad"), [basit: 51, namesake: 51])
        XCTAssertEqual(chosen(syncOnly: true), [:])
    }
}
