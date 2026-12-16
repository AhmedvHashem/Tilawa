import Shared
@testable import Tilawa
import XCTest

@MainActor
final class UserLibraryTests: XCTestCase {
    private var tempDir: URL!
    private var previousStateDir: String?

    override func setUp() async throws {
        tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("tilawa-userlib-tests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
        LibraryWriteQueue.flush()
        previousStateDir = getenv("TILAWA_STATE_DIR").map { String(cString: $0) }
        setenv("TILAWA_STATE_DIR", tempDir.path, 1)
    }

    override func tearDown() async throws {
        LibraryWriteQueue.flush()
        if let previousStateDir {
            setenv("TILAWA_STATE_DIR", previousStateDir, 1)
        } else {
            unsetenv("TILAWA_STATE_DIR")
        }
        try? FileManager.default.removeItem(at: tempDir)
    }

    func testFavoritesCannotBeRenamedOrDeletedAndCollectionCRUDAndReorderPersist() throws {
        let library = api.QuranLibrary()
        let userLibrary = UserLibrary(library: library)
        let favoritesId = userLibrary.favorites.id

        // Favorites immutability
        userLibrary.rename(favoritesId, to: "Other Name")
        userLibrary.delete(favoritesId)
        XCTAssertEqual(userLibrary.favorites.id, favoritesId)
        XCTAssertEqual(userLibrary.favorites.name, "Favorites")

        // Create, rename, reorder, delete user collections
        let first = try XCTUnwrap(userLibrary.create(named: "Night"))
        let second = try XCTUnwrap(userLibrary.create(named: "Morning"))
        XCTAssertEqual(userLibrary.userCollections.map(\.name), ["Night", "Morning"])

        userLibrary.rename(first.id, to: "Tahajjud")
        XCTAssertEqual(userLibrary.collection(first.id)?.name, "Tahajjud")

        userLibrary.move(second.id, toIndex: 0)
        XCTAssertEqual(userLibrary.userCollections.map(\.id), [second.id, first.id])

        // Add and move items
        let rec1 = Fixture.item(1).recording
        let rec2 = Fixture.item(2).recording
        userLibrary.add(rec1, to: favoritesId)
        userLibrary.add(rec2, to: favoritesId)
        XCTAssertEqual(userLibrary.favorites.items.map(\.recording.chapterId), [1, 2])

        userLibrary.moveItem(in: favoritesId, from: 0, to: 1)
        XCTAssertEqual(userLibrary.favorites.items.map(\.recording.chapterId), [2, 1])

        // Delete user collection
        userLibrary.delete(first.id)
        XCTAssertNil(userLibrary.collection(first.id))
        XCTAssertEqual(userLibrary.userCollections.map(\.id), [second.id])

        // Reload from disk to confirm durable persistence
        LibraryWriteQueue.flush()
        let reloaded = UserLibrary(library: api.QuranLibrary())
        XCTAssertEqual(reloaded.userCollections.map(\.id), [second.id])
        XCTAssertEqual(reloaded.favorites.items.map(\.recording.chapterId), [2, 1])
    }

    func testDepartedFavoriteReciterCanBeRemovedByFavoriteEntry() {
        let library = api.QuranLibrary()
        let userLibrary = UserLibrary(library: library)

        userLibrary.toggleFavorite(Fixture.basit)
        userLibrary.toggleFavorite(Fixture.husary)
        XCTAssertTrue(userLibrary.isFavorite(Fixture.basit))
        XCTAssertEqual(userLibrary.favorites.reciters.count, 2)

        // Remove using FavoriteReciter snapshot directly (works even if reciter left the catalog).
        let basitEntry = userLibrary.favorites.reciters.first { $0.reciterId == Fixture.basit.id }
        XCTAssertNotNil(basitEntry)
        if let basitEntry {
            userLibrary.removeFavoriteReciter(basitEntry)
        }
        XCTAssertFalse(userLibrary.isFavorite(Fixture.basit))
        XCTAssertEqual(userLibrary.favorites.reciters.map(\.reciterId), [Fixture.husary.id])

        LibraryWriteQueue.flush()
        let reloaded = UserLibrary(library: api.QuranLibrary())
        XCTAssertEqual(reloaded.favorites.reciters.map(\.reciterId), [Fixture.husary.id])
    }
}
