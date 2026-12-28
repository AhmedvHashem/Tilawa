import AVFoundation
import MediaPlayer
import Shared
@testable import Tilawa
import XCTest

private typealias PlaybackTrack = com.hashem.tilawa.domain.model.PlaybackTrack
private typealias RecordingIdentity = com.hashem.tilawa.domain.model.RecordingIdentity

@MainActor
final class NowPlayingTests: XCTestCase {
    private var tempDir: URL!
    private var previousStateDir: String?

    override func setUp() async throws {
        tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("tilawa-ios-tests-\(UUID().uuidString)")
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

    private func makeNowPlaying(
        registersSystemControls: Bool = false,
        stream: @escaping StreamSource
    ) -> (NowPlaying, ListeningHistory, api.QuranLibrary) {
        let library = api.QuranLibrary()
        let history = ListeningHistory(library: library)
        let player = PlaybackController(configuresAudioSession: false, registersSystemControls: registersSystemControls)
        player.volume = 0
        return (NowPlaying(library: library, player: player, history: history, stream: stream), history, library)
    }

    func testPreviousGoesToPreviousSurahOnlyInFirstThreeSeconds() {
        let (nowPlaying, _, _) = makeNowPlaying { _, _ in SurahResult(track: nil, failure: nil) }
        let clock = nowPlaying.player.clock
        nowPlaying.play([1, 2, 3].map(Fixture.item), startingAt: 2)

        clock.elapsed = 3.5
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 3, "Past 3s, Previous restarts the current surah")

        clock.elapsed = 2.0
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2, "Within 3s, Previous goes back one surah")

        nowPlaying.play([1, 2, 3].map(Fixture.item))
        clock.elapsed = 1.0
        nowPlaying.previousSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 1, "At index 0, Previous stays on first surah")
    }

    func testSessionThresholdAndQueuePersistenceAcrossLibraryReload() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 20)
        let (nowPlaying, history, _) = makeNowPlaying { chapterId, editionId in
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }
        let clock = nowPlaying.player.clock

        // Switching before duration is known saves nothing.
        nowPlaying.play([1, 2, 3].map(Fixture.item))
        clock.elapsed = 5
        nowPlaying.nextSurah()
        XCTAssertTrue(history.sessions.isEmpty)

        try await waitForDuration(of: nowPlaying)
        clock.elapsed = 1.0
        nowPlaying.nextSurah()
        XCTAssertTrue(history.sessions.isEmpty, "At or below 1s does not save a session")

        try await waitForDuration(of: nowPlaying)
        clock.elapsed = 2.5
        nowPlaying.previousSurah()
        XCTAssertEqual(history.sessions.map(\.recording.chapterId), [3])
        XCTAssertEqual(history.sessions.first?.positionMs, 2500)

        LibraryWriteQueue.flush()
        let sessionsFile = tempDir.appendingPathComponent("sessions.json")
        let queueFile = tempDir.appendingPathComponent("queue.json")
        XCTAssertTrue(FileManager.default.fileExists(atPath: sessionsFile.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: queueFile.path))

        // Verify a fresh library reads back the persisted session & restored queue.
        let reloadedLibrary = api.QuranLibrary()
        let reloadedSessions = reloadedLibrary.sessions()
        XCTAssertEqual(reloadedSessions.first?.recording.chapterId, 3)
        let savedQueue = try XCTUnwrap(reloadedLibrary.restoredQueue(recording: reloadedSessions[0].recording))
        XCTAssertEqual(savedQueue.recordings.map(\.chapterId), [1, 2, 3])
        XCTAssertEqual(savedQueue.index, 2)
    }

    func testRapidSelectionCancelsStaleLoadAndRetryRecoversFromStreamFailure() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 10)
        var failSurahOne = true
        let (nowPlaying, _, _) = makeNowPlaying { chapterId, editionId in
            if chapterId == 2 {
                try await Task.sleep(for: .milliseconds(120))
            }
            if chapterId == 1 && failSurahOne {
                return SurahResult(track: nil, failure: QuranFailure(code: .NETWORK, retryable: true, message: "Offline"))
            }
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        // Trigger failure then Retry recovery.
        nowPlaying.play([Fixture.item(1)])
        try await waitUntil { nowPlaying.errorMessage != nil }
        XCTAssertNotNil(nowPlaying.errorMessage)

        failSurahOne = false
        nowPlaying.retry()
        try await waitForDuration(of: nowPlaying)
        XCTAssertNil(nowPlaying.errorMessage)

        // Rapid switch: surah 2 sleeps longer than surah 3; surah 3 must remain active cleanly.
        let queue = [Fixture.item(2), Fixture.item(3)]
        nowPlaying.play(queue, startingAt: 0)
        nowPlaying.play(queue, startingAt: 1)
        try await Task.sleep(for: .milliseconds(200))
        XCTAssertEqual(nowPlaying.current?.chapter.id, 3)
        XCTAssertNil(nowPlaying.errorMessage)
    }

    func testAQueueWaitsAtASurahThatIsNotSavedAndKeepsItsOrder() async throws {
        let (nowPlaying, _, _) = makeNowPlaying { _, _ in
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

    func testRetryPreservesPendingResumePositionWhenDurationIsZero() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 30)
        var failOnce = true
        let (nowPlaying, _, _) = makeNowPlaying { chapterId, editionId in
            if failOnce {
                failOnce = false
                return SurahResult(track: nil, failure: QuranFailure(code: .NETWORK, retryable: true, message: "Offline"))
            }
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        // Start playback at 12 seconds; first stream attempt fails while duration is 0.
        nowPlaying.play([Fixture.item(1)], startingAt: 0, positionMs: 12_000)
        try await waitUntil { nowPlaying.errorMessage != nil }
        XCTAssertEqual(nowPlaying.player.duration, 0)

        // Retrying must preserve the 12s resume target rather than resetting to 0:00.
        nowPlaying.retry()
        try await waitForDuration(of: nowPlaying)
        try await waitUntil { nowPlaying.player.state == .playing }
        XCTAssertNil(nowPlaying.errorMessage)
        XCTAssertGreaterThanOrEqual(nowPlaying.player.elapsed, 11.0)
    }

    func testRestoreUsesSavedQueueAndFallsBackToEditionQueue() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 15)
        let library = api.QuranLibrary()
        let edition = Fixture.edition(53, of: Fixture.basit, style: "Murattal", surahs: [1, 2, 3])
        let catalog = Catalog(
            library: library,
            chaptersProvider: { [Fixture.chapter(1), Fixture.chapter(2), Fixture.chapter(3)] },
            recitersProvider: { com.hashem.tilawa.domain.model.RecitersResult(reciters: [Fixture.basit], failure: nil) },
            editionsProvider: { EditionsResult(editions: [edition], failure: nil, filterRiwayat: [], moreRiwayat: [], filterStyles: [], moreStyles: []) }
        )
        await catalog.load()

        let rec1 = QueueItem(reciter: Fixture.basit, edition: edition, chapter: Fixture.chapter(1)).recording
        let rec2 = QueueItem(reciter: Fixture.basit, edition: edition, chapter: Fixture.chapter(2)).recording
        let rec3 = QueueItem(reciter: Fixture.basit, edition: edition, chapter: Fixture.chapter(3)).recording

        // Save a custom queue [3, 1] positioned at index 1 (rec1).
        library.saveQueue(recordings: [rec3, rec1], index: 1)
        let session = com.hashem.tilawa.domain.model.ListeningSession(
            recording: rec1,
            positionMs: 4_000,
            durationMs: 15_000,
            ayah: nil,
            heardFraction: 0.25,
            lastPlayedAtMs: 100
        )

        var streamCalls = 0
        let makeStream: StreamSource = { chapterId, editionId in
            streamCalls += 1
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        let history = ListeningHistory(library: library)
        let player1 = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
        player1.volume = 0
        let restored = NowPlaying(library: library, player: player1, history: history, stream: makeStream)
        restored.restore(session, from: catalog)

        XCTAssertEqual(restored.current?.chapter.id, 1)
        XCTAssertEqual(restored.played.map(\.item.chapter.id), [3])
        XCTAssertTrue(restored.upcoming.isEmpty)
        XCTAssertFalse(restored.player.isActive)
        XCTAssertEqual(streamCalls, 0, "Cold-launch restore must not open a stream or post Now Playing until Play")
        XCTAssertEqual(restored.player.elapsed, 4.0, accuracy: 0.01)
        XCTAssertEqual(restored.player.duration, 15.0, accuracy: 0.01)

        // Pressing Play lazily resolves and plays from the restored position.
        restored.resumeOrPlay()
        try await waitUntil { restored.player.state == .playing }
        XCTAssertEqual(streamCalls, 1)

        // When session recording is not in the saved queue, restore falls back to the edition queue [1, 2, 3].
        let fallbackSession = com.hashem.tilawa.domain.model.ListeningSession(
            recording: rec2,
            positionMs: 3_000,
            durationMs: 15_000,
            ayah: nil,
            heardFraction: 0.2,
            lastPlayedAtMs: 200
        )
        let player2 = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
        player2.volume = 0
        let fallback = NowPlaying(library: library, player: player2, history: history, stream: makeStream)
        fallback.restore(fallbackSession, from: catalog)

        XCTAssertEqual(fallback.current?.chapter.id, 2)
        XCTAssertEqual(fallback.played.map(\.item.chapter.id), [1])
        XCTAssertEqual(fallback.upcoming.map(\.item.chapter.id), [3])
        XCTAssertFalse(fallback.player.isActive)
        XCTAssertEqual(streamCalls, 1, "Fallback restore also defers stream loading until Play")
    }

    func testInterruptionDuringInFlightLoadPreventsAutoplay() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 15)
        let (nowPlaying, _, _) = makeNowPlaying { chapterId, editionId in
            try await Task.sleep(for: .milliseconds(150))
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        nowPlaying.play([Fixture.item(1)])
        try await Task.sleep(for: .milliseconds(30))
        // Audio interruption arrives before surahStream returns.
        nowPlaying.player.handleInterruption(type: .began, options: [])

        try await waitForDuration(of: nowPlaying)
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertFalse(nowPlaying.player.isPlaying, "In-flight stream finishing after interruption .began must not autoplay")
        XCTAssertFalse(nowPlaying.player.isActive)
    }

    func testRemoteCommandAvailabilityUpdatesImmediatelyWithQueueChanges() {
        let (nowPlaying, _, _) = makeNowPlaying(registersSystemControls: false) { _, _ in SurahResult(track: nil, failure: nil) }

        XCTAssertFalse(nowPlaying.player.remotePreviousEnabled)
        XCTAssertFalse(nowPlaying.player.remoteNextEnabled)

        // Single-item queue: previous is enabled (restart current), next is disabled.
        nowPlaying.play([Fixture.item(1)])
        XCTAssertTrue(nowPlaying.player.remotePreviousEnabled)
        XCTAssertFalse(nowPlaying.player.remoteNextEnabled)

        // Two-item queue at index 0: both previous and next are enabled.
        nowPlaying.play([Fixture.item(1), Fixture.item(2)], startingAt: 0)
        XCTAssertTrue(nowPlaying.player.remotePreviousEnabled)
        XCTAssertTrue(nowPlaying.player.remoteNextEnabled)

        // Advancing to the last item disables next immediately.
        nowPlaying.nextSurah()
        XCTAssertTrue(nowPlaying.player.remotePreviousEnabled)
        XCTAssertFalse(nowPlaying.player.remoteNextEnabled)

        // Appending a surah enables next immediately; clearing upcoming disables it again.
        nowPlaying.enqueue(Fixture.item(3))
        XCTAssertTrue(nowPlaying.player.remotePreviousEnabled)
        XCTAssertTrue(nowPlaying.player.remoteNextEnabled)

        nowPlaying.clearUpcoming()
        XCTAssertTrue(nowPlaying.player.remotePreviousEnabled)
        XCTAssertFalse(nowPlaying.player.remoteNextEnabled)
    }

    func testClearHistoryDoesNotResurrectDeletedSessionOnBackgroundSave() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 20)
        let (nowPlaying, history, _) = makeNowPlaying { chapterId, editionId in
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        nowPlaying.play([Fixture.item(1)])
        try await waitUntil { nowPlaying.player.state == .playing && nowPlaying.player.duration > 5 }
        nowPlaying.player.clock.elapsed = 4.0
        nowPlaying.pause()
        try await waitUntil { nowPlaying.player.state == .paused }
        XCTAssertEqual(history.sessions.count, 1)

        // Clearing History removes the session and hides it from Continue Listening.
        history.clearHistory()
        XCTAssertTrue(history.sessions.isEmpty)
        XCTAssertNil(nowPlaying.continueRecording)

        // Backgrounding without resuming playback must NOT recreate the deleted session.
        nowPlaying.saveSession()
        LibraryWriteQueue.flush()
        XCTAssertTrue(history.sessions.isEmpty)
        XCTAssertTrue(api.QuranLibrary().sessions().isEmpty)
    }

    func testHeadphoneDisconnectAndExplicitPauseDuringInFlightLoadPreventAutoplay() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 15)
        let (nowPlaying, _, _) = makeNowPlaying { chapterId, editionId in
            try await Task.sleep(for: .milliseconds(140))
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        // 1. Headphone disconnect while stream is resolving prevents autoplay through speaker.
        nowPlaying.play([Fixture.item(1)])
        try await Task.sleep(for: .milliseconds(30))
        nowPlaying.player.handleRouteChange(reason: .oldDeviceUnavailable)
        try await waitForDuration(of: nowPlaying)
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertFalse(nowPlaying.player.isPlaying)

        // 2. Explicit togglePlay() pause while stream is resolving cancels autoplay.
        nowPlaying.play([Fixture.item(2)])
        try await Task.sleep(for: .milliseconds(30))
        nowPlaying.togglePlay()
        try await waitForDuration(of: nowPlaying)
        try await Task.sleep(for: .milliseconds(150))
        XCTAssertFalse(nowPlaying.player.isPlaying)
    }

    func testRetryPreservesUncommittedResumePositionEvenWhenDurationIsKnown() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 25)
        let (nowPlaying, _, _) = makeNowPlaying { chapterId, editionId in
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        // Simulate a restored session preview (duration known, position 12s) whose clock was reset to 0 before seek completed.
        nowPlaying.player.setRestoredPreview(elapsed: 12.0, duration: 25.0, ayah: nil)
        nowPlaying.player.clock.elapsed = 0
        XCTAssertEqual(nowPlaying.player.uncommittedResumeStart, 12.0)

        nowPlaying.play([Fixture.item(1)], startingAt: 0, positionMs: 12_000)
        try await waitUntil { nowPlaying.player.state == .playing && nowPlaying.player.elapsed >= 11.0 }
        XCTAssertGreaterThanOrEqual(nowPlaying.player.elapsed, 11.0)
    }

    func testPeriodicSaveUsesEmittedElapsedInsteadOfStalePreMutationClock() async throws {
        let audio = try Fixture.silenceWAV(in: tempDir, seconds: 30)
        let (nowPlaying, history, _) = makeNowPlaying { chapterId, editionId in
            let identity = RecordingIdentity(
                provider: Fixture.basit.provider,
                editionId: editionId,
                reciterId: Fixture.basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "1"
            )
            return SurahResult(
                track: PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: audio.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }

        nowPlaying.play([Fixture.item(1)])
        try await waitUntil { nowPlaying.player.state == .playing && nowPlaying.player.duration > 10 }
        // Mutating clock.elapsed triggers Combine willSet; emitted value (14.5s) must be what gets recorded, not old ~0s.
        nowPlaying.player.clock.elapsed = 14.5
        XCTAssertEqual(history.sessions.first?.positionMs, 14_500)
    }

    func testMoveQueuedBySnapshotIDsRejectsStaleDragAfterAutoAdvance() {
        let (nowPlaying, _, _) = makeNowPlaying { _, _ in SurahResult(track: nil, failure: nil) }
        nowPlaying.play([1, 2, 3, 4].map(Fixture.item), startingAt: 0)
        let staleSnapshot = Array(nowPlaying.upcoming) // [2, 3, 4]

        // Advance so chapter 2 is now playing, upcoming is [3, 4].
        nowPlaying.nextSurah()
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2)
        XCTAssertEqual(nowPlaying.upcoming.map(\.item.chapter.id), [3, 4])

        // Moving stale index 0 (chapter 2, already playing) must be rejected without crashing or corrupting queue.
        nowPlaying.moveQueued(entries: staleSnapshot, fromOffsets: IndexSet(integer: 0), toOffset: 3)
        XCTAssertEqual(nowPlaying.current?.chapter.id, 2)
        XCTAssertEqual(nowPlaying.upcoming.map(\.item.chapter.id), [3, 4])

        // Moving entry 4 (stale index 2) before entry 3 (stale index 1) still resolves cleanly by stable ID.
        nowPlaying.moveQueued(entries: staleSnapshot, fromOffsets: IndexSet(integer: 2), toOffset: 1)
        XCTAssertEqual(nowPlaying.upcoming.map(\.item.chapter.id), [4, 3])
    }

    private func waitForDuration(of nowPlaying: NowPlaying) async throws {
        try await waitUntil { nowPlaying.player.duration > 0 }
    }

    private func waitUntil(_ condition: () -> Bool) async throws {
        let deadline = Date().addingTimeInterval(10)
        while !condition() {
            if Date() >= deadline {
                XCTFail("Timed out waiting for expectation")
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
    }
}
