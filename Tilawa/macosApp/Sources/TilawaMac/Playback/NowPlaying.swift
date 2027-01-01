import AppKit
import Combine
import Shared
import SwiftUI

typealias QuranFailure = com.hashem.tilawa.domain.model.QuranFailure
typealias SurahResult = com.hashem.tilawa.domain.model.SurahResult
typealias VerseTiming = com.hashem.tilawa.domain.model.VerseTiming

struct QueueEntry: Identifiable {
    let id = UUID()
    let item: QueueItem
}

/// One āyah of the recording's timing, in seconds, as the āyah lens draws it.
/// The core decides which āyah is playing and where the āyah buttons seek.
struct AyahSpan: Equatable {
    let ayah: Int32
    let start: Double
    let end: Double
}

/// Where a surah's stream comes from. Tests substitute one that needs no network.
typealias StreamSource = (_ chapterId: Int32, _ editionId: Int32) async throws -> SurahResult

/// The queue the player works through and the surah it holds. Lives for the
/// whole app session, so playback survives every navigation.
@MainActor
final class NowPlaying: ObservableObject {
    let player: PlaybackController

    @Published private var queue: [QueueEntry] = []
    @Published private var index: Int?
    /// The surah's timing; empty for an untimed recording.
    @Published private(set) var spans: [AyahSpan] = []
    /// Whether the bar shows the āyah lens. Set from the edition when a surah
    /// opens, so the bar keeps its height while timing loads, then from the
    /// timing that arrived.
    @Published private(set) var showsLens = false
    /// The current surah's text for the reader. Nil while it loads and for a recording the core has no
    /// verified text for, which keeps the reader's entry disabled.
    @Published private(set) var reader: ReaderSurah?
    @Published private(set) var isLoading = false
    @Published private(set) var errorMessage: String?
    /// Plays the surah again when it ends instead of moving on. Next, Previous
    /// and the queue still move freely. Off at each launch.
    @Published var repeatsSurah = false
    /// Set while the queue waits at a surah that isn't on this Mac and couldn't be streamed. It holds
    /// its place there, never moving to another surah or reciter by itself.
    @Published private(set) var offlineStop: OfflineStop?

    struct OfflineStop: Equatable {
        let title: String
        /// How many of the queue's surahs play without a connection.
        let saved: Int
        let total: Int
        let isOffline: Bool
    }

    /// Whether an item's audio is on this Mac, and whether the Mac has a connection, as Downloads
    /// answers both. Tests leave everything unsaved and online.
    var isSaved: (QueueItem) -> Bool = { _ in false }
    var isOffline: () -> Bool = { false }

    private let library: api.QuranLibrary
    private let history: ListeningHistory
    private let stream: StreamSource
    private let rules = api.ListeningRules()
    private let currentRecordingSubject = CurrentValueSubject<SurahRecording?, Never>(nil)
    private var subscriptions: Set<AnyCancellable> = []
    private var loadGeneration = 0
    private var autoplayOnLoad = true
    private var restoredPaused = false
    private var requestedMs: Int64 = 0
    private var lastSaved = Date.distantPast

    var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        currentRecordingSubject.eraseToAnyPublisher()
    }

    init(library: api.QuranLibrary, player: PlaybackController, history: ListeningHistory, stream: StreamSource? = nil) {
        self.library = library
        self.player = player
        self.history = history
        self.stream = stream ?? { try await library.surahStream(chapterId: $0, editionId: $1) }

        player.clock.$elapsed
            .sink { [weak self] elapsed in self?.elapsedChanged(elapsed) }
            .store(in: &subscriptions)
        // A pause and the end of a surah are natural resume points.
        player.$state
            .sink { [weak self] state in
                if state == .playing { self?.restoredPaused = false }
                if state == .paused || state == .ended { self?.saveSession() }
                if case .failed = state { self?.playbackFailed() }
            }
            .store(in: &subscriptions)
        NotificationCenter.default
            .publisher(for: NSApplication.willTerminateNotification)
            .sink { [weak self] _ in
                self?.saveSession()
                LibraryWriteQueue.flush()
            }
            .store(in: &subscriptions)

        let workspace = NSWorkspace.shared
        let center = workspace.notificationCenter
        let sleepObserver = center.addObserver(
            forName: NSWorkspace.willSleepNotification, object: workspace, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.autoplayOnLoad = false
                self?.player.pause()
            }
        }
        subscriptions.insert(AnyCancellable { center.removeObserver(sleepObserver) })

        // Saving the queue as it changes lets a relaunch restore it rather than the whole edition.
        $queue.combineLatest($index)
            .dropFirst()
            .sink { queue, index in
                let recordings = queue.map(\.item.recording)
                LibraryWriteQueue.async { library.saveQueue(recordings: recordings, index: Int32(index ?? -1)) }
            }
            .store(in: &subscriptions)

        // The end of a surah already saved its session; Play starts it again from the top.
        player.onFinish = { [weak self] in
            guard let self else { return }
            if repeatsSurah { player.play() } else { advance() }
        }
        // System controls mirror the bar's ⏮ and ⏭, which move by surah.
        player.onNext = { [weak self] in self?.nextSurah() }
        player.onPrevious = { [weak self] in self?.previousSurah() }
    }

    var current: QueueItem? {
        guard let index, queue.indices.contains(index) else { return nil }
        return queue[index].item
    }

    var currentID: QueueEntry.ID? {
        guard let index, queue.indices.contains(index) else { return nil }
        return queue[index].id
    }

    var played: ArraySlice<QueueEntry> {
        guard let index, index > 0 else { return [] }
        return queue[..<min(index, queue.count)]
    }

    var upcoming: ArraySlice<QueueEntry> { queue.dropFirst((index ?? -1) + 1) }

    /// The queued surahs either side of the current one, which the bar names.
    var previousItem: QueueItem? { index.flatMap { $0 > 0 ? queue[$0 - 1].item : nil } }
    var nextItem: QueueItem? { upcoming.first?.item }

    var canPlay: Bool { !queue.isEmpty }

    /// The ayah at the media position; only a timed recording has one.
    var ayah: Int32? { player.clock.ayah }

    var hasTiming: Bool { !spans.isEmpty }

    var volume: Float {
        get { player.volume }
        set { player.volume = newValue }
    }

    var progress: Double {
        player.duration > 0 ? min(max(player.elapsed / player.duration, 0), 1) : 0
    }

    func isCurrent(_ recording: SurahRecording) -> Bool {
        current.map { $0.recording.sameTrack(other: recording) } ?? false
    }

    // MARK: - Queue

    /// Opens a session's surah at launch, paused, in the queue it was played from.
    func restore(_ session: ListeningSession, from catalog: Catalog) {
        guard queue.isEmpty, let item = catalog.item(for: session.recording) else { return }
        let items: [QueueItem], start: Int
        if item.imported != nil, LibraryWriteQueue.sync({ library.restoredQueue(recording: session.recording) }) == nil {
            // An import belongs to no recording whose surahs could fill the queue around it.
            items = [item]
            start = 0
        } else if let saved = LibraryWriteQueue.sync({ library.restoredQueue(recording: session.recording) }) {
            // Surahs that left the catalog drop out around the restored one.
            let at = Int(saved.index)
            let before = saved.recordings[..<at].compactMap(catalog.item(for:))
            items = before + [item] + saved.recordings[(at + 1)...].compactMap(catalog.item(for:))
            start = before.count
        } else {
            items = catalog.queue(item.edition)
            guard let index = items.firstIndex(where: { $0.chapter.id == item.chapter.id }) else { return }
            start = index
        }
        open(at: start, in: items.map(QueueEntry.init),
             positionMs: session.resumePositionMs(currentRevision: item.edition.revision), autoplay: false)
    }

    /// Plays `items` from `start`, resuming at `positionMs` when given.
    func play(_ items: [QueueItem], startingAt start: Int = 0, positionMs: Int64 = 0) {
        open(at: start, in: items.map(QueueEntry.init), positionMs: positionMs)
    }

    func retry() {
        guard let index else { return }
        // From where the surah stopped, or where it was asked to start if it never did.
        open(at: index, positionMs: player.elapsed > 0 ? Self.ms(player.elapsed) : requestedMs)
    }

    func enqueue(_ item: QueueItem, next: Bool = false) {
        let insertion = next ? upcoming.startIndex : queue.endIndex
        queue.insert(QueueEntry(item: item), at: insertion)
    }

    func playPlayed(_ id: QueueEntry.ID) {
        guard let position = played.firstIndex(where: { $0.id == id }) else { return }
        open(at: position)
    }

    func playQueued(_ id: QueueEntry.ID) {
        guard let position = upcoming.firstIndex(where: { $0.id == id }) else { return }
        open(at: position)
    }

    func moveQueued(_ id: QueueEntry.ID, to target: QueueEntry.ID) {
        guard id != target,
              let source = upcoming.firstIndex(where: { $0.id == id }),
              let destination = upcoming.firstIndex(where: { $0.id == target }) else { return }
        queue.move(fromOffsets: IndexSet(integer: source), toOffset: destination + (source < destination ? 1 : 0))
    }

    func removeQueued(_ id: QueueEntry.ID) {
        guard let position = upcoming.firstIndex(where: { $0.id == id }) else { return }
        queue.remove(at: position)
    }

    func clearUpcoming() {
        queue.removeSubrange(upcoming.indices)
    }

    /// Moves past the surah the queue stopped at. At the end of the queue there is nothing to move to.
    func skip() {
        guard !upcoming.isEmpty else { return }
        open(at: upcoming.startIndex)
    }

    /// Keeps only what plays without a connection, in the queue's order, and plays from where it stopped.
    func playDownloaded() {
        guard let index else { return }
        let kept = queue.enumerated().filter { isSaved($0.element.item) }
        guard let start = kept.firstIndex(where: { $0.offset > index }) ?? kept.indices.first else { return }
        open(at: start, in: kept.map(\.element))
    }

    // MARK: - Imports

    func holds(_ recording: SurahRecording) -> Bool {
        queue.contains { $0.item.recording.sameTrack(other: recording) }
    }

    /// Shows an import's new title and reciter wherever the queue holds it. Playback carries on.
    func refresh(_ imported: ImportedRecording) {
        let item = QueueItem(imported)
        guard holds(item.recording) else { return }
        queue = queue.map { $0.item.recording.sameTrack(other: item.recording) ? QueueEntry(item: item) : $0 }
        syncCurrentRecording()
    }

    /// Takes a deleted import out of the queue. Playing, it stops there: what follows is loaded
    /// paused and nothing starts by itself.
    func forget(_ imported: ImportedRecording) {
        let recording = imported.recording
        guard holds(recording) else { return }
        guard let place = index else { return queue.removeAll { $0.item.recording.sameTrack(other: recording) } }
        let wasCurrent = isCurrent(recording)
        let kept = queue.prefix(place).filter { !$0.item.recording.sameTrack(other: recording) }.count
        // Nothing is current while the queue changes, so no session is saved for the deleted file.
        index = nil
        queue.removeAll { $0.item.recording.sameTrack(other: recording) }
        if !wasCurrent {
            index = kept
        } else if queue.isEmpty {
            loadGeneration += 1
            player.clear()
            setTiming(nil)
            reader = nil
            showsLens = false
            errorMessage = nil
            offlineStop = nil
            isLoading = false
        } else {
            open(at: min(kept, queue.count - 1), autoplay: false)
        }
        syncCurrentRecording()
    }

    /// Saves where the current surah stopped, then loads `newIndex` of `items`.
    private func open(at newIndex: Int, in items: [QueueEntry]? = nil, positionMs: Int64 = 0, autoplay: Bool = true) {
        guard (items ?? queue).indices.contains(newIndex) else { return }
        saveSession()
        loadGeneration += 1
        let generation = loadGeneration
        autoplayOnLoad = autoplay
        restoredPaused = !autoplay
        requestedMs = positionMs
        player.clear()
        if let items { queue = items }
        index = newIndex
        syncCurrentRecording()
        setTiming(nil)
        reader = nil
        player.clock.ayah = nil
        player.clock.recited = nil
        errorMessage = nil
        offlineStop = nil
        isLoading = true

        let item = queue[newIndex].item
        showsLens = item.edition.hasTiming
        Task { await load(item, generation: generation, positionMs: positionMs) }
    }

    private func load(_ item: QueueItem, generation: Int, positionMs: Int64) async {
        guard generation == loadGeneration else { return }
        if let imported = item.imported {
            // The file itself: an import has no surah identity, timing or text.
            isLoading = false
            showsLens = false
            guard let url = Imports.fileURL(imported), FileManager.default.fileExists(atPath: url.path) else {
                errorMessage = String(localized: "This import’s file is missing.")
                return
            }
            player.load(
                url,
                metadata: PlaybackMetadata(chapterId: 0, title: imported.title, artist: item.reciter.displayName, album: ""),
                startAt: Double(positionMs) / 1000,
                autoplay: autoplayOnLoad
            )
            return
        }
        do {
            // Downloads plays the file it lists, whichever version the catalog names now.
            let saved = item.playsSavedCopy
                ? try await library.savedSurah(chapterId: item.chapter.id, editionId: item.edition.id) : nil
            let result = saved == nil ? try await stream(item.chapter.id, item.edition.id) : nil
            guard generation == loadGeneration else { return }
            isLoading = false
            guard let track = saved ?? result?.track, let url = Downloads.playbackURL(track.trackUrl) else {
                Diagnostics.log.error("Surah unavailable: \(String(describing: result?.failure?.code), privacy: .public)")
                showsLens = false
                if result?.failure?.code == .NETWORK, stopOffline(at: item) { return }
                errorMessage = result?.failure?.localizedMessage ?? String(localized: "This surah can't be played right now.")
                return
            }
            setTiming(track.timing)
            reader = library.readerText(track: track).map(ReaderSurah.init)
            player.load(
                url,
                metadata: PlaybackMetadata(
                    chapterId: item.chapter.id,
                    title: item.chapter.displayName,
                    artist: item.reciter.displayName,
                    album: "\(item.edition.riwayah.displayName) · \(item.edition.recordingName)"
                ),
                startAt: Double(positionMs) / 1000,
                autoplay: autoplayOnLoad
            )
            if !hasTiming, item.edition.hasTiming,
               let fetched = try? await library.surahTiming(chapterId: item.chapter.id, editionId: item.edition.id),
               generation == loadGeneration, !fetched.isEmpty {
                setTiming(fetched)
                elapsedChanged(player.elapsed)
            }
            if generation == loadGeneration { showsLens = hasTiming }
        } catch is CancellationError {
            return
        } catch {
            guard generation == loadGeneration else { return }
            Diagnostics.log.error("Surah failed to load: \(error.localizedDescription)")
            isLoading = false
            showsLens = false
            if !stopOffline(at: item) { errorMessage = error.localizedDescription }
        }
    }

    /// A surah that isn't saved couldn't be reached: the queue waits at it. False for a saved one,
    /// whose failure is the file's and not the connection's.
    private func stopOffline(at item: QueueItem) -> Bool {
        guard !isSaved(item) else { return false }
        offlineStop = OfflineStop(
            title: item.chapter.displayName, saved: queue.filter { isSaved($0.item) }.count, total: queue.count,
            isOffline: isOffline()
        )
        return true
    }

    /// The player gave up on the audio after it was handed over, as a stream does without a connection.
    private func playbackFailed() {
        guard let item = current, offlineStop == nil, errorMessage == nil else { return }
        showsLens = false
        if !stopOffline(at: item) { errorMessage = String(localized: "This surah can't be played right now.") }
    }

    /// Continues to the next queued surah, or stops at the end of the queue.
    private func advance() {
        guard !upcoming.isEmpty else { return }
        open(at: upcoming.startIndex)
    }

    // MARK: - Transport

    func togglePlay() {
        if current == nil { advance() } else { player.toggle() }
    }

    /// The next surah in the queue; nothing at the end of the queue.
    func nextSurah() { advance() }

    /// The start of this surah, or the previous surah early in this one, as the core decides.
    func previousSurah() {
        if let index, rules.previousSurahGoesBack(positionMs: Self.ms(player.elapsed), queueIndex: Int32(index)) {
            open(at: index - 1)
        } else {
            player.restart()
        }
    }

    /// The start of the next āyah; nothing after the last.
    func nextAyah() {
        if let start = ayahStart(library.nextAyahStartMs) { player.seek(to: start) }
    }

    /// The start of the previous āyah, or the start of the surah from the first.
    func previousAyah() {
        if let start = ayahStart(library.previousAyahStartMs) { player.seek(to: start) }
    }

    /// The core's seek target from the current position, in seconds; nil without timing.
    private func ayahStart(_ target: (Int32, Int32, Int64) -> Int64?) -> Double? {
        guard let item = current else { return nil }
        return target(item.edition.id, item.chapter.id, Self.ms(player.elapsed)).map { Double($0) / 1000 }
    }

    private static func ms(_ seconds: Double) -> Int64 { Int64(seconds * 1000) }

    func seek(to seconds: Double) {
        guard player.duration > 0 else { return }
        player.seek(to: min(max(seconds, 0), player.duration))
    }

    private func setTiming(_ segments: [VerseTiming]?) {
        let spans = (segments ?? []).map {
            AyahSpan(ayah: $0.verseNumber, start: Double($0.startMs) / 1000, end: Double($0.endMs) / 1000)
        }
        if self.spans != spans { self.spans = spans }
    }

    // MARK: - History

    private func syncCurrentRecording() {
        let next = current?.recording
        if currentRecordingSubject.value != next {
            currentRecordingSubject.send(next)
        }
    }

    private func elapsedChanged(_ elapsed: Double) {
        let item = hasTiming ? current : nil, positionMs = Self.ms(elapsed)
        let number = item.flatMap { library.ayahAt(editionId: $0.edition.id, chapterId: $0.chapter.id, positionMs: positionMs) }
        if player.clock.ayah != number { player.clock.ayah = number }
        let recited = item.flatMap {
            library.recitedAyahAt(editionId: $0.edition.id, chapterId: $0.chapter.id, positionMs: positionMs)
        }
        if player.clock.recited != recited { player.clock.recited = recited }
        if player.isPlaying, rules.periodicSaveDue(sinceLastSaveMs: Self.ms(Date().timeIntervalSince(lastSaved))) {
            saveSession()
        }
    }

    private func saveSession() {
        let positionMs = Self.ms(player.elapsed), durationMs = Self.ms(player.duration)
        guard !restoredPaused, let item = current, rules.recordsSession(positionMs: positionMs, durationMs: durationMs) else { return }
        lastSaved = Date()
        history.record(item.recording, positionMs: positionMs, durationMs: durationMs, ayah: ayah)
    }
}

extension QuranFailure {
    /// The shared core reports what failed; the words are the app's, in its own language.
    var localizedMessage: String {
        switch code {
        case .NETWORK: String(localized: "Could not connect. Please try again.")
        case .EDITION_NOT_FOUND: String(localized: "This recording is no longer available.")
        case .SURAH_UNAVAILABLE: String(localized: "This surah is unavailable in the selected recording.")
        }
    }
}

/// Non-observing playback actions injected via environment so rows and cards
/// can start or enqueue playback without subscribing to `NowPlaying` updates.
struct PlaybackActions {
    private weak var nowPlaying: NowPlaying?
    let player: PlaybackController?

    nonisolated init() {
        self.nowPlaying = nil
        self.player = nil
    }

    @MainActor init(_ nowPlaying: NowPlaying) {
        self.nowPlaying = nowPlaying
        self.player = nowPlaying.player
    }

    @MainActor func togglePlay() { nowPlaying?.togglePlay() }

    @MainActor func play(_ items: [QueueItem], startingAt start: Int = 0, positionMs: Int64 = 0) {
        nowPlaying?.play(items, startingAt: start, positionMs: positionMs)
    }

    @MainActor func enqueue(_ item: QueueItem, next: Bool = false) {
        nowPlaying?.enqueue(item, next: next)
    }

    @MainActor var currentRecordingValue: SurahRecording? { nowPlaying?.current?.recording }

    @MainActor var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        nowPlaying?.currentRecordingPublisher ?? Empty().eraseToAnyPublisher()
    }
}

extension PlaybackActions {
    /// Resumes a history session in its recording's queue. It restarts from the top
    /// when heard to completion or if the edition's master revision changed.
    @MainActor func resume(_ session: ListeningSession, in catalog: Catalog) {
        if currentRecordingValue?.sameTrack(other: session.recording) == true {
            player?.play()
            return
        }
        guard let item = catalog.item(for: session.recording) else { return }
        // An import plays alone: it belongs to no recording whose surahs could follow it.
        let queue = item.imported == nil ? catalog.queue(item.edition) : [item]
        let start = queue.firstIndex { $0.chapter.id == item.chapter.id } ?? 0
        play(queue, startingAt: start, positionMs: session.resumePositionMs(currentRevision: item.edition.revision))
    }
}

private struct PlaybackActionsKey: EnvironmentKey {
    static let defaultValue = PlaybackActions()
}

extension EnvironmentValues {
    var playbackActions: PlaybackActions {
        get { self[PlaybackActionsKey.self] }
        set { self[PlaybackActionsKey.self] = newValue }
    }
}
