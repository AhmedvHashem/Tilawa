import AVFoundation
import Shared
@testable import TilawaMac
import XCTest

private typealias PlaybackTrack = com.hashem.tilawa.domain.model.PlaybackTrack
private typealias RecordingIdentity = com.hashem.tilawa.domain.model.RecordingIdentity

/// NowPlaying takes its transport decisions from the core. Streams come from a
/// stub and the library lives in a temporary home, so nothing reaches the
/// network or the listener's own history.
@MainActor
final class NowPlayingTests: XCTestCase {
    private var home: URL!

    override func setUp() async throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("tilawa-tests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        setenv("CFFIXED_USER_HOME", home.path, 1)
        let support = NSSearchPathForDirectoriesInDomains(.applicationSupportDirectory, .userDomainMask, true).first ?? ""
        guard support.hasPrefix(home.path) else { throw XCTSkip("The library could not be kept apart from the user's own.") }
    }

    override func tearDown() async throws {
        LibraryWriteQueue.flush()
        unsetenv("CFFIXED_USER_HOME")
        try? FileManager.default.removeItem(at: home)
    }

    private func makeNowPlaying(stream: @escaping StreamSource) -> (NowPlaying, ListeningHistory) {
        let library = api.QuranLibrary()
        let history = ListeningHistory(library: library)
        return (NowPlaying(library: library, player: PlaybackController(), history: history, stream: stream), history)
    }

    func testPreviousGoesToThePreviousSurahOnlyInTheFirstThreeSeconds() {
        let (nowPlaying, _) = makeNowPlaying { _, _ in SurahResult(track: nil, failure: nil) }
        let clock = nowPlaying.player.clock
        nowPlaying.play([1, 2, 3].map(Fixture.item), startingAt: 2)

        clock.elapsed = 3.5
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 3, "Later, Previous restarts the surah")

        clock.elapsed = 3
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2)

        nowPlaying.play([1, 2, 3].map(Fixture.item))
        clock.elapsed = 1
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 1, "The first surah has none before it")
    }

    func testRepeatSurahPlaysTheSurahAgainWhenItEnds() {
        let (nowPlaying, _) = makeNowPlaying { _, _ in SurahResult(track: nil, failure: nil) }
        nowPlaying.play([1, 2, 3].map(Fixture.item))
        nowPlaying.repeatsSurah = true
        nowPlaying.player.onFinish?()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 1, "Repeat keeps the surah when it ends")

        nowPlaying.nextSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2, "Next still moves on")

        nowPlaying.repeatsSurah = false
        nowPlaying.player.onFinish?()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 3, "Without Repeat the end of a surah moves on")
    }

    func testOnlyMoreThanASecondOfAKnownLengthIsASession() async throws {
        let audio = try silence(seconds: 30)
        let (nowPlaying, history) = makeNowPlaying { chapterId, editionId in
            let identity = RecordingIdentity(provider: Fixture.basit.provider, editionId: editionId, reciterId: Fixture.basit.id,
                                             riwayahId: 1, style: "Murattal", revision: "1")
            return SurahResult(track: PlaybackTrack(identity: identity, chapterId: chapterId, trackUrl: audio.absoluteString,
                                                    verses: [], timing: nil, textAvailability: .AUDIO_ONLY), failure: nil)
        }
        nowPlaying.volume = 0
        let clock = nowPlaying.player.clock

        // Moving on before the length is known saves nothing.
        nowPlaying.play([1, 2, 3].map(Fixture.item))
        clock.elapsed = 5
        nowPlaying.nextSurah()
        XCTAssertTrue(history.sessions.isEmpty)

        try await waitForLength(of: nowPlaying)
        clock.elapsed = 1
        nowPlaying.nextSurah()
        XCTAssertTrue(history.sessions.isEmpty, "A second or less is not a session")

        try await waitForLength(of: nowPlaying)
        clock.elapsed = 2
        nowPlaying.previousSurah()
        XCTAssertEqual(history.sessions.map(\.recording.chapterId), [3])
        XCTAssertEqual(history.sessions.first?.positionMs, 2000)
        XCTAssertEqual(history.sessions.first?.durationMs, 30000)

        LibraryWriteQueue.flush()
        let saved = home.appendingPathComponent("Library/Application Support/Tilawa/sessions.json")
        XCTAssertTrue(FileManager.default.fileExists(atPath: saved.path), "The session is written to the temporary home")
    }

    func testAQueueWaitsAtASurahThatIsNotSavedAndKeepsItsOrder() async throws {
        let (nowPlaying, _) = makeNowPlaying { _, _ in
            SurahResult(track: nil, failure: QuranFailure(code: .NETWORK, retryable: true, message: ""))
        }
        nowPlaying.isSaved = { [1, 4].contains($0.chapter.id) }
        nowPlaying.play([1, 2, 3, 4].map(Fixture.item), startingAt: 1)
        let deadline = Date().addingTimeInterval(10)
        while nowPlaying.offlineStop == nil {
            guard Date() < deadline else { return XCTFail("The queue never stopped") }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTAssertEqual(nowPlaying.offlineStop?.saved, 2)
        XCTAssertEqual(nowPlaying.offlineStop?.total, 4)
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2, "It waits there and moves to no other surah by itself")

        nowPlaying.playDownloaded()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 4, "The next saved surah after the stop")
        XCTAssertEqual(nowPlaying.played.map(\.item.chapter.id), [1], "What isn't saved leaves; the order stays")
        XCTAssertNil(nowPlaying.offlineStop)
    }

    private func waitForLength(of nowPlaying: NowPlaying) async throws {
        let deadline = Date().addingTimeInterval(10)
        while nowPlaying.player.duration == 0 {
            guard Date() < deadline else { return XCTFail("The silent recording never reported its length") }
            try await Task.sleep(for: .milliseconds(20))
        }
    }

    /// A mono 8 kHz WAV of silence.
    private func silence(seconds: Double) throws -> URL {
        let url = home.appendingPathComponent("silence.wav")
        let file = try AVAudioFile(forWriting: url, settings: [
            AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 8000, AVNumberOfChannelsKey: 1,
            AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false,
        ])
        let frames = AVAudioFrameCount(8000 * seconds)
        let buffer = try XCTUnwrap(AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: frames))
        buffer.frameLength = frames
        memset(buffer.floatChannelData![0], 0, Int(frames) * MemoryLayout<Float>.size)
        try file.write(from: buffer)
        return url
    }
}
