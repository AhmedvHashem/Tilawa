import AppKit
import Combine
import Shared
import SwiftUI

struct QueueEntry: Identifiable {
    let id = UUID()
    let item: QueueItem
}

/// The queue the player works through and the surah it holds. Lives for the
/// whole app session, so playback survives every navigation.
@MainActor
final class NowPlaying: ObservableObject {
    let player: PlaybackController

    @Published private var queue: [QueueEntry] = []
    @Published private var index: Int?
    @Published private(set) var markers: [Double] = []
    @Published private(set) var isLoading = false
    @Published private(set) var errorMessage: String?

    private let library: QuranLibrary
    private let history: ListeningHistory
    private var timingStarts: [Int64] = []
    private var subscriptions: Set<AnyCancellable> = []
    private var loadGeneration = 0
    private var autoplayOnLoad = true
    private var lastSaved = Date.distantPast

    init(library: QuranLibrary, player: PlaybackController, history: ListeningHistory) {
        self.library = library
        self.player = player
        self.history = history

        player.clock.$elapsed
            .sink { [weak self] elapsed in self?.elapsedChanged(elapsed) }
            .store(in: &subscriptions)
        player.$duration
            .sink { [weak self] duration in self?.refreshMarkers(duration: duration) }
            .store(in: &subscriptions)
        // A pause and the end of a surah are natural resume points.
        player.$state
            .filter { $0 == .paused || $0 == .ended }
            .sink { [weak self] _ in self?.saveSession() }
            .store(in: &subscriptions)
        NotificationCenter.default
            .publisher(for: NSApplication.willTerminateNotification)
            .sink { [weak self] _ in self?.saveSession() }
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
        player.onNext = { [weak self] in self?.next() }
        player.onPrevious = { [weak self] in self?.previous() }
    }

    var current: QueueItem? {
        guard let index, queue.indices.contains(index) else { return nil }
        return queue[index].item
    }

    var upcoming: ArraySlice<QueueEntry> { queue.dropFirst((index ?? -1) + 1) }

    var canPlay: Bool { !queue.isEmpty }

    /// The ayah at the media position; only a timed recording has one.
    var ayah: Int32? { player.clock.ayah }

    var hasTiming: Bool { !timingStarts.isEmpty }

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
        // ponytail: system shuffle; P0 still has to define the shuffle rule.
        play(items.shuffled())
    }

    func retry() {
        guard let index else { return }
        open(at: index)
    }

    func enqueue(_ item: QueueItem, next: Bool = false) {
        let insertion = next ? upcoming.startIndex : queue.endIndex
        queue.insert(QueueEntry(item: item), at: insertion)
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
        setTiming(nil)
        player.clock.ayah = nil
        errorMessage = nil
        isLoading = true

        let item = queue[newIndex].item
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
        } catch is CancellationError {
            return
        } catch {
            guard generation == loadGeneration else { return }
            Diagnostics.log.error("Surah failed to load: \(error.localizedDescription)")
            isLoading = false
            errorMessage = error.localizedDescription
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

    /// The next ayah in a timed surah, otherwise the next surah.
    func next() {
        let target = Int64(player.elapsed * 1000) + 50
        var low = 0
        var high = timingStarts.count
        while low < high {
            let mid = low + (high - low) / 2
            if timingStarts[mid] <= target { low = mid + 1 } else { high = mid }
        }
        if low < timingStarts.count {
            player.seek(to: Double(timingStarts[low]) / 1000)
        } else {
            advance()
        }
    }

    /// The start of this ayah, otherwise the previous surah.
    func previous() {
        if player.elapsed > 2, !timingStarts.isEmpty {
            let elapsedMs = Int64(player.elapsed * 1000)
            var low = 0
            var high = timingStarts.count
            while low < high {
                let mid = low + (high - low) / 2
                if timingStarts[mid] <= elapsedMs { low = mid + 1 } else { high = mid }
            }
            if low > 0 {
                player.seek(to: Double(timingStarts[low - 1]) / 1000)
                return
            }
        }
        if let index, index > 0 {
            open(at: index - 1)
        } else {
            player.restart()
        }
    }

    func seek(toFraction fraction: Double) {
        guard player.duration > 0 else { return }
        player.seek(to: fraction * player.duration)
    }

    private func setTiming(_ segments: [VerseTiming]?) {
        guard let segments, !segments.isEmpty else {
            timingStarts = []
            if !markers.isEmpty { markers = [] }
            return
        }
        timingStarts = segments.map(\.startMs)
        refreshMarkers(duration: player.duration)
    }

    private func refreshMarkers(duration: Double) {
        guard !timingStarts.isEmpty, duration > 0 else {
            if !markers.isEmpty { markers = [] }
            return
        }
        let durationMs = duration * 1000
        markers = timingStarts.compactMap { startMs in
            let fraction = Double(startMs) / durationMs
            return (fraction > 0 && fraction < 1) ? fraction : nil
        }
    }

    // MARK: - History

    private func elapsedChanged(_ elapsed: Double) {
        var number: Int32?
        if hasTiming, let item = current,
           let verse = library.ayahAt(
               editionId: item.edition.id,
               chapterId: item.chapter.id,
               positionMs: Int64(elapsed * 1000)
           )?.int32Value,
           verse > 0 {
            number = verse
        }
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
        case .network: String(localized: "Could not connect. Please try again.")
        case .editionNotFound: String(localized: "This recording is no longer available.")
        case .surahUnavailable: String(localized: "This surah is unavailable in the selected recording.")
        }
    }
}
