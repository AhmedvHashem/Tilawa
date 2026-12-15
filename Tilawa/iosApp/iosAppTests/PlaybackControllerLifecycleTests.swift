import AVFoundation
@testable import Tilawa
import XCTest

@MainActor
final class PlaybackControllerLifecycleTests: XCTestCase {
    private var tempDir: URL!

    override func setUp() async throws {
        tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("tilawa-player-tests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        try? FileManager.default.removeItem(at: tempDir)
    }

    func testObservedPlayingStateInterruptionsAndRouteChangePause() async throws {
        let audioURL = try Fixture.silenceWAV(in: tempDir, seconds: 15)
        let controller = PlaybackController(configuresAudioSession: true, registersSystemControls: false)
        controller.volume = 0

        controller.load(
            audioURL,
            metadata: PlaybackMetadata(chapterId: 1, title: "Al-Fatihah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: true
        )

        try await waitUntil { controller.state == .playing }
        XCTAssertEqual(controller.state, .playing)
        XCTAssertGreaterThan(controller.duration, 1.0)

        // Interruption began -> AVPlayer pauses.
        controller.handleInterruption(type: .began, options: [])
        try await waitUntil { controller.state == .paused }
        XCTAssertEqual(controller.state, .paused)

        // Interruption ended with .shouldResume -> resumes playing.
        controller.handleInterruption(type: .ended, options: [.shouldResume])
        try await waitUntil { controller.state == .playing }
        XCTAssertEqual(controller.state, .playing)

        // Interruption without .shouldResume stays paused.
        controller.handleInterruption(type: .began, options: [])
        try await waitUntil { controller.state == .paused }
        controller.handleInterruption(type: .ended, options: [])
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertEqual(controller.state, .paused)

        // Explicit pause before an interruption must NOT auto-resume on .shouldResume.
        controller.play()
        try await waitUntil { controller.state == .playing }
        controller.pause()
        try await waitUntil { controller.state == .paused }
        controller.handleInterruption(type: .began, options: [])
        controller.handleInterruption(type: .ended, options: [.shouldResume])
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertEqual(controller.state, .paused)

        // Explicit pause DURING an interruption must NOT auto-resume when .shouldResume arrives.
        controller.play()
        try await waitUntil { controller.state == .playing }
        controller.handleInterruption(type: .began, options: [])
        try await waitUntil { controller.state == .paused }
        controller.pause()
        controller.handleInterruption(type: .ended, options: [.shouldResume])
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertEqual(controller.state, .paused)

        // Route change (.oldDeviceUnavailable / headphones unplugged) pauses active playback.
        controller.play()
        try await waitUntil { controller.state == .playing }
        controller.handleRouteChange(reason: .oldDeviceUnavailable)
        try await waitUntil { controller.state == .paused }
        XCTAssertEqual(controller.state, .paused)
    }

    func testRapidPlayThenPauseCancelsPendingAudioSessionPlaybackIntent() async throws {
        let audioURL = try Fixture.silenceWAV(in: tempDir, seconds: 10)
        let controller = PlaybackController(configuresAudioSession: true, registersSystemControls: false)
        controller.volume = 0

        controller.load(
            audioURL,
            metadata: PlaybackMetadata(chapterId: 1, title: "Al-Fatihah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: true
        )
        // Immediately pause before async audioSessionQueue activation completes.
        controller.pause()
        try await Task.sleep(for: .milliseconds(300))

        XCTAssertFalse(controller.isPlaying, "Superseded async AVAudioSession activation must not start playback after pause()")
        XCTAssertFalse(controller.isActive)
    }

    func testSupersededSeekAcrossTrackSwitchDoesNotCorruptNewTrackClock() async throws {
        let trackA = try Fixture.silenceWAV(in: tempDir, seconds: 30)
        let trackB = try Fixture.silenceWAV(in: tempDir, seconds: 30)
        let controller = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
        controller.volume = 0

        controller.load(
            trackA,
            metadata: PlaybackMetadata(chapterId: 1, title: "Al-Fatihah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: false
        )
        try await waitUntil { controller.duration > 5 }

        // Start a seek deep into track A, then immediately switch to track B at 0s.
        controller.seek(to: 20)
        controller.load(
            trackB,
            metadata: PlaybackMetadata(chapterId: 2, title: "Al-Baqarah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: false
        )
        try await waitUntil { controller.duration > 5 }
        try await Task.sleep(for: .milliseconds(250))

        XCTAssertLessThan(controller.elapsed, 1.0, "Cancelled seek from track A must not overwrite track B's clock.elapsed")
    }

    func testFirstAudioStartsOncePerTrackLoadNotOnPauseResume() async throws {
        let audioURL = try Fixture.silenceWAV(in: tempDir, seconds: 15)
        let controller = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
        controller.volume = 0

        controller.load(
            audioURL,
            metadata: PlaybackMetadata(chapterId: 1, title: "Al-Fatihah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: true
        )
        try await waitUntil { controller.state == .playing }
        XCTAssertEqual(controller.firstAudioStartCount, 1)

        controller.pause()
        try await waitUntil { controller.state == .paused }
        controller.play()
        try await waitUntil { controller.state == .playing }
        XCTAssertEqual(controller.firstAudioStartCount, 1, "Ordinary pause->resume must not re-record FirstAudio")
    }

    func testSeekAfterTrackEndedResumesFromSeekTargetInsteadOfZero() async throws {
        let audioURL = try Fixture.silenceWAV(in: tempDir, seconds: 2)
        let controller = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
        controller.volume = 0

        controller.load(
            audioURL,
            metadata: PlaybackMetadata(chapterId: 1, title: "Al-Fatihah", artist: "Abdul Basit", album: "Ḥafṣ · Murattal"),
            startAt: 0,
            autoplay: true
        )
        try await waitUntil { controller.state == .ended }

        controller.seek(to: 1.0)
        try await waitUntil { controller.state == .paused && abs(controller.elapsed - 1.0) < 0.25 }
        XCTAssertEqual(controller.state, .paused)

        controller.play()
        try await waitUntil { controller.state == .playing }
        XCTAssertGreaterThanOrEqual(controller.elapsed, 0.8, "Playing after seeking an ended track must resume from the seeked target")
    }

    private func waitUntil(_ condition: () -> Bool) async throws {
        let deadline = Date().addingTimeInterval(10)
        while !condition() {
            if Date() >= deadline {
                XCTFail("Timed out waiting for PlaybackController state transition")
                return
            }
            try await Task.sleep(for: .milliseconds(25))
        }
    }
}
