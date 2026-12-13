import AppKit
import Combine
import Shared
import SwiftUI

struct QueueEntry: Identifiable {
    let id = UUID()
    let item: QueueItem
}

/// One timing segment of the recording, in seconds. Āyah 0 is an unlabeled
/// region, such as the opening before āyah 1.
struct AyahSpan: Equatable {
    let ayah: Int32
    let start: Double
    let end: Double
}

extension Array where Element == AyahSpan {
    /// The last span to have started by `time`. The 50 ms margin keeps a seek
    /// to a span's start inside that span.
    func index(at time: Double) -> Int? {
        var low = 0
        var high = count
        while low < high {
            let mid = low + (high - low) / 2
            if self[mid].start <= time + 0.05 { low = mid + 1 } else { high = mid }
        }
        return low > 0 ? low - 1 : nil
    }

    /// The āyah at `time`, if any: none before āyah 1, in a gap or in an unlabeled region.
    func ayah(at time: Double) -> Int32? {
        guard let i = index(at: time), time < self[i].end, self[i].ayah > 0 else { return nil }
        return self[i].ayah
    }
}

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
    @Published private(set) var isLoading = false
    @Published private(set) var errorMessage: String?

    private let library: api.QuranLibrary
    private let history: ListeningHistory
    private let currentRecordingSubject = CurrentValueSubject<SurahRecording?, Never>(nil)
    private var subscriptions: Set<AnyCancellable> = []
    private var loadGeneration = 0
    private var autoplayOnLoad = true
    private var lastSaved = Date.distantPast

    var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        currentRecordingSubject.eraseToAnyPublisher()
    }

    init(library: api.QuranLibrary, player: PlaybackController, history: ListeningHistory) {
        self.library = library
        self.player = player
        self.history = history

        player.clock.$elapsed
            .sink { [weak self] elapsed in self?.elapsedChanged(elapsed) }
            .store(in: &subscriptions)
        // A pause and the end of a surah are natural resume points.
        player.$state
            .filter { $0 == .paused || $0 == .ended }
            .sink { [weak self] _ in self?.saveSession() }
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

        player.onFinish = { [weak self] in self?.advance() }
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

    /// Plays `items` from `start`, resuming at `positionMs` when given.
    func play(_ items: [QueueItem], startingAt start: Int = 0, positionMs: Int64 = 0) {
        open(at: start, in: items.map(QueueEntry.init), positionMs: positionMs)
    }

    func shuffle(_ items: [QueueItem]) {
        let order = Catalog.rules.shuffleOrder(size: Int32(items.count), seed: .random(in: .min ... .max))
        play(order.map { items[Int($0)] })
    }

    func retry() {
        guard let index else { return }
        open(at: index)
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

    /// Saves where the current surah stopped, then loads `newIndex` of `items`.
    private func open(at newIndex: Int, in items: [QueueEntry]? = nil, positionMs: Int64 = 0) {
        guard (items ?? queue).indices.contains(newIndex) else { return }
        saveSession()
        loadGeneration += 1
        let generation = loadGeneration
        autoplayOnLoad = true
        player.clear()
        if let items { queue = items }
        index = newIndex
        syncCurrentRecording()
        setTiming(nil)
        player.clock.ayah = nil
        errorMessage = nil
        isLoading = true

        let item = queue[newIndex].item
        showsLens = item.edition.hasTiming
        Task { await load(item, generation: generation, positionMs: positionMs) }
    }

    private func load(_ item: QueueItem, generation: Int, positionMs: Int64) async {
        guard generation == loadGeneration else { return }
        do {
            let result = try await library.surahStream(chapterId: item.chapter.id, editionId: item.edition.id)
            guard generation == loadGeneration else { return }
            isLoading = false
            guard let track = result.track, let url = URL(string: track.trackUrl) else {
                Diagnostics.log.error("Surah unavailable: \(String(describing: result.failure?.code), privacy: .public)")
                errorMessage = result.failure?.localizedMessage ?? String(localized: "This surah can't be played right now.")
                showsLens = false
                return
            }
            setTiming(track.timing)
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
            errorMessage = error.localizedDescription
            showsLens = false
        }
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

    /// The start of this surah, or the previous surah within its first three seconds.
    func previousSurah() {
        if player.elapsed <= 3, let index, index > 0 {
            open(at: index - 1)
        } else {
            player.restart()
        }
    }

    /// The start of the next āyah.
    func nextAyah() {
        let next = spans.index(at: player.elapsed).map { $0 + 1 } ?? 0
        if spans.indices.contains(next) { player.seek(to: spans[next].start) }
    }

    /// The start of the previous āyah, or the start of the surah from the first.
    func previousAyah() {
        if let current = spans.index(at: player.elapsed), current > 0 {
            player.seek(to: spans[current - 1].start)
        } else {
            player.restart()
        }
    }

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
        let number = hasTiming ? spans.ayah(at: elapsed) : nil
        if player.clock.ayah != number { player.clock.ayah = number }
        if player.isPlaying, Date().timeIntervalSince(lastSaved) > 10 { saveSession() }
    }

    private func saveSession() {
        guard let item = current, player.duration > 0, player.elapsed > 1 else { return }
        lastSaved = Date()
        history.record(
            item.recording,
            positionMs: Int64(player.elapsed * 1000),
            durationMs: Int64(player.duration * 1000),
            ayah: ayah
        )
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

    @MainActor func shuffle(_ items: [QueueItem]) { nowPlaying?.shuffle(items) }

    @MainActor func enqueue(_ item: QueueItem, next: Bool = false) {
        nowPlaying?.enqueue(item, next: next)
    }

    @MainActor var currentRecordingValue: SurahRecording? { nowPlaying?.current?.recording }

    @MainActor var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        nowPlaying?.currentRecordingPublisher ?? Empty().eraseToAnyPublisher()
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
