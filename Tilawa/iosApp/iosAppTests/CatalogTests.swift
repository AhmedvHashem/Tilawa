import Shared
@testable import Tilawa
import XCTest

@MainActor
final class CatalogTests: XCTestCase {
    func testEmptyRecordingHasNoDefaultButStillMatchesItsStyle() {
        let empty = Fixture.edition(51, of: Fixture.basit, style: "Mujawwad", surahs: [])
        let result = EditionsResult(editions: [empty], failure: nil, filterRiwayat: [], moreRiwayat: [], filterStyles: [], moreStyles: [])
        XCTAssertTrue(result.matchingEditionIndices(selectedRiwayah: nil, selectedStyle: nil, syncOnly: false).isEmpty)
        XCTAssertEqual(result.matchingEditionIndices(selectedRiwayah: nil, selectedStyle: "Mujawwad", syncOnly: false), [0])
    }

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
        let basit = Fixture.key(Fixture.basit)
        let namesake = Fixture.key(Fixture.namesake)

        XCTAssertEqual(chosen(), [basit: 53, namesake: 51])
        XCTAssertEqual(chosen(riwayah: "1", style: "Mujawwad"), [basit: 51, namesake: 51])
        XCTAssertEqual(chosen(syncOnly: true), [:])
    }

    func testSurahBitmaskCoversAll114ChaptersIncludingWordBoundary() {
        let edition = Fixture.edition(53, of: Fixture.basit, style: "Murattal", surahs: [1, 64, 65, 114])
        XCTAssertTrue(edition.hasSurah(1))
        XCTAssertTrue(edition.hasSurah(64))
        XCTAssertTrue(edition.hasSurah(65))
        XCTAssertTrue(edition.hasSurah(114))
        XCTAssertFalse(edition.hasSurah(2))
        XCTAssertFalse(edition.hasSurah(63))
        XCTAssertFalse(edition.hasSurah(0))
        XCTAssertFalse(edition.hasSurah(115))
        XCTAssertEqual(edition.availableSurahCount, 4)
    }

    func testArabicSearchNormalizationMatchesWithAndWithoutSpacesAndDiacritics() {
        let key1 = Catalog.rules.searchKey(value: "عَبْدُ البَاسِط")
        let key2 = Catalog.rules.searchKey(value: "عبدالباسط")
        XCTAssertTrue(Catalog.rules.matches(value: "عبد الباسط عبد الصمد", query: "عبدالباسط"))
        XCTAssertTrue(key1.contains(Catalog.rules.searchKey(value: "عبد")) && !key2.isEmpty)
    }

    func testLoadCancellationDoesNotRecordFailure() async {
        let catalog = Catalog(
            library: api.QuranLibrary(),
            chaptersProvider: { throw CancellationError() },
            recitersProvider: { throw CancellationError() },
            editionsProvider: { throw CancellationError() }
        )

        await catalog.load()

        XCTAssertFalse(catalog.isLoaded)
        XCTAssertFalse(catalog.isLoading)
        XCTAssertNil(catalog.failure, "CancellationError must not be surfaced as a catalog failure")
    }
}
