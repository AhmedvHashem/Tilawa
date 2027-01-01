import Shared
@testable import Tilawa
import XCTest

final class DownloadsTests: XCTestCase {
    func testASavedPathIsBuiltFromIdsAndStaysUnderTheRoot() throws {
        let path = try XCTUnwrap(Downloads.relativePath(for: Fixture.item(2)))
        // The edition's revision is hashed, so nothing the provider names reaches the file system.
        XCTAssertNotNil(path.range(of: #"^audio/v1/mp3quran\.net/53/[0-9a-f]{64}/002\.mp3$"#, options: .regularExpression))
        XCTAssertEqual(Downloads.fileURL(path)?.path, Downloads.root.path + "/" + path)
        XCTAssertNil(Downloads.fileURL("../outside.mp3"))
        XCTAssertNil(Downloads.fileURL("audio/../../outside.mp3"))
    }

    /// A saved surah lists and plays under the names it was saved with, so it outlives the catalog's own.
    func testASavedSurahKeepsItsNamesAndItsVersion() throws {
        let listed = Fixture.item(2)
        let saved = QueueItem(saved: listed.recording, chapter: listed.chapter, revision: "earlier", hasTiming: true)
        XCTAssertTrue(saved.recording.sameTrack(other: listed.recording))
        XCTAssertEqual(saved.reciter.name, listed.reciter.name)
        XCTAssertTrue(saved.playsSavedCopy)
        XCTAssertNotEqual(Downloads.relativePath(for: saved), Downloads.relativePath(for: listed), "Its file is its own version's")
    }

    func testThePlayerOpensAStreamOrTheSavedFile() {
        XCTAssertEqual(Downloads.playbackURL("https://example.invalid/53/002.mp3")?.scheme, "https")
        XCTAssertEqual(Downloads.playbackURL("audio/v1/mp3quran.net/53/ab/002.mp3")?.isFileURL, true)
        XCTAssertNil(Downloads.playbackURL("../../etc/hosts"))
    }

    /// The system holds a task to the terms of its request, whatever Settings says afterwards.
    func testATaskIsAskedForAgainWhenItsTermsNoLongerFit() {
        XCTAssertTrue(Downloads.mustAskAgain(metered: true, allowed: false, isHeld: false), "Turning mobile data off stops it")
        XCTAssertTrue(Downloads.mustAskAgain(metered: false, allowed: true, isHeld: true), "Allowing it frees one that waits")
        XCTAssertFalse(Downloads.mustAskAgain(metered: false, allowed: true, isHeld: false), "One running on Wi-Fi keeps its bytes")
        XCTAssertFalse(Downloads.mustAskAgain(metered: false, allowed: false, isHeld: true))
        XCTAssertFalse(Downloads.mustAskAgain(metered: true, allowed: true, isHeld: true))
    }

    /// A background task outlives the app, and its description is all that says which surah it carries.
    func testATaskNamesItsSurah() {
        let key = TrackKey(provider: "import:6f1c", editionId: 53, chapterId: 114)
        XCTAssertEqual(Downloads.key(Downloads.describe(key)), key)
        for text in [nil, "", "mp3quran.net|53", "mp3quran.net|x|2", "a|1|2|3"] {
            XCTAssertNil(Downloads.key(text), text ?? "nil")
        }
    }
}
