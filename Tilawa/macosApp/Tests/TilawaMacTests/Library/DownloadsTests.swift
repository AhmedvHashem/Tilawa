import XCTest
@testable import TilawaMac

final class DownloadsTests: XCTestCase {
    func testASavedPathIsBuiltFromIdsAndStaysUnderTheRoot() throws {
        let path = try XCTUnwrap(Downloads.relativePath(for: Fixture.item(2)))
        // The edition's revision is hashed, so nothing the provider names reaches the file system.
        XCTAssertNotNil(path.range(of: #"^audio/v1/mp3quran\.net/53/[0-9a-f]{64}/002\.mp3$"#, options: .regularExpression))
        XCTAssertEqual(Downloads.fileURL(path)?.path, Downloads.root.path + "/" + path)
        XCTAssertNil(Downloads.fileURL("../outside.mp3"))
        XCTAssertNil(Downloads.fileURL("audio/../../outside.mp3"))
    }

    func testThePlayerOpensAStreamOrTheSavedFile() {
        XCTAssertEqual(Downloads.playbackURL("https://example.invalid/53/002.mp3")?.scheme, "https")
        XCTAssertEqual(Downloads.playbackURL("audio/v1/mp3quran.net/53/ab/002.mp3")?.isFileURL, true)
        XCTAssertNil(Downloads.playbackURL("../../etc/hosts"))
    }

    func testOnlyAResponseThatContinuesThePartIsAppendedToIt() {
        XCTAssertEqual(Downloads.resumption(status: 206, contentRange: "bytes 100-999/1000", have: 100), .append(total: 1000))
        XCTAssertEqual(Downloads.resumption(status: 200, contentRange: nil, have: 100), .whole, "The server sent the file from its start")
        // A range for another offset, or one that stops short, never extends the part.
        XCTAssertEqual(Downloads.resumption(status: 206, contentRange: "bytes 0-999/1000", have: 100), .restart)
        XCTAssertEqual(Downloads.resumption(status: 206, contentRange: "bytes 100-899/1000", have: 100), .restart)
        XCTAssertEqual(Downloads.resumption(status: 206, contentRange: nil, have: 100), .restart)
        XCTAssertEqual(Downloads.resumption(status: 416, contentRange: nil, have: 100), .restart)
        XCTAssertEqual(Downloads.resumption(status: 206, contentRange: "bytes 0-999/1000", have: 0), .reject, "Nothing asked for a range")
        XCTAssertEqual(Downloads.resumption(status: 404, contentRange: nil, have: 0), .reject)
        XCTAssertEqual(
            Downloads.resumption(status: 206, contentRange: "bytes 100-999/1000", have: 100, expected: 2000), .restart, "A file that changed length"
        )

        // A server that can't answer for now is left alone and asked again, a minute later at most.
        func busy(_ status: Int, _ wait: String? = nil) -> TimeInterval? {
            Downloads.busy(HTTPURLResponse(
                url: URL(string: "https://example.invalid/002.mp3")!, statusCode: status, httpVersion: nil,
                headerFields: wait.map { ["Retry-After": $0] }
            )!)
        }
        XCTAssertEqual(busy(503), 0)
        XCTAssertEqual(busy(429, "20"), 20)
        XCTAssertEqual(busy(429, "3600"), 60)
        XCTAssertNil(busy(200))
        XCTAssertNil(busy(404))
    }
}

final class ImportsTests: XCTestCase {
    func testOnlyOneYouTubeVideoOverHTTPSIsALink() {
        // Share parameters are dropped: only the video's id is kept.
        XCTAssertEqual(Imports.link("https://www.youtube.com/watch?v=BaW_jenozKc&t=10s&si=abc"), .video("BaW_jenozKc"))
        XCTAssertEqual(Imports.link(" https://youtu.be/BaW_jenozKc?si=x "), .video("BaW_jenozKc"))
        XCTAssertEqual(Imports.link("https://m.youtube.com/shorts/BaW_jenozKc"), .video("BaW_jenozKc"))
        XCTAssertEqual(Imports.link("https://www.youtube.com/watch?v=BaW_jenozKc&list=PL123"), .video("BaW_jenozKc"))
        XCTAssertEqual(Imports.link("https://www.youtube.com/playlist?list=PL123"), .playlist)
        for text in [
            "http://www.youtube.com/watch?v=BaW_jenozKc", "https://youtube.com.example.invalid/watch?v=BaW_jenozKc",
            "https://user@youtube.com/watch?v=BaW_jenozKc", "https://www.youtube.com:8443/watch?v=BaW_jenozKc",
            "https://www.youtube.com/watch?v=--exec=rm", "https://www.youtube.com/watch?v=BaW_jenozKc;x",
            "https://youtu.be/BaW_jenoz%20", "file:///etc/hosts", "BaW_jenozKc", "https://example.invalid/watch?v=BaW_jenozKc", "",
        ] {
            XCTAssertEqual(Imports.link(text), .invalid, text)
        }
    }

    func testTheHelpersWordsNeverReachTheListener() {
        let message = Imports.explain("ERROR: [youtube] BaW_jenozKc: Private video. Sign in if you've been granted access")
        XCTAssertFalse(message.contains("BaW_jenozKc"))
        XCTAssertNotEqual(message, Imports.explain("ERROR: [youtube] BaW_jenozKc: Requested format is not available"))
        XCTAssertNotEqual(message, Imports.explain("ERROR: unable to download webpage: timed out"))
        XCTAssertFalse(Imports.explain("something /Users/name/secret new").contains("secret"))
        // The helper's own wording for a video that is gone, as it printed it on 2026-12-27.
        XCTAssertNotEqual(
            Imports.explain("ERROR: [youtube] aaaaaaaaaaa: This video is unavailable"), Imports.explain("something new")
        )
    }
}
