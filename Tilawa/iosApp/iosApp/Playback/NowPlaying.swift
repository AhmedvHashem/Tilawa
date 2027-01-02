import Combine
import Shared
import SwiftUI
import UIKit

typealias QuranFailure = com.hashem.tilawa.domain.model.QuranFailure
typealias SurahResult = com.hashem.tilawa.domain.model.SurahResult
typealias VerseTiming = com.hashem.tilawa.domain.model.VerseTiming

struct QueueEntry: Identifiable, Equatable {
    let id: UUID
    let item: QueueItem

    init(id: UUID = UUID(), item: QueueItem) {
        self.id = id
        self.item = item
    }
}

/// One āyah of the recording's timing, in seconds, as the āyah lens draws it.
struct AyahSpan: Equatable {
    let ayah: Int32
    let start: Double
    let end: Double
}

typealias StreamSource = (_ chapterId: Int32, _ editionId: Int32) async throws -> SurahResult

/// Owns the playback queue, surah loading, āyah lookups, and session saving.
/// Lives for the whole app session so playback survives screen transitions and lock screen.
@MainActor
final class NowPlaying: ObservableObject {
    let player: PlaybackController

    @Published private var queue: [QueueEntry] = []
    @Published private var index: Int?
    /// The name a queue was started under, such as a collection's title.
    @Published private var queueTitle: String?
    @Published private(set) var spans: [AyahSpan] = []
    @Published private(set) var showsLens = false
    /// The current surah's text for the reader. Nil while it loads and for a recording the core has no
    /// verified text for, which keeps the reader's button disabled.
    @Published private(set) var reader: ReaderSurah?
    @Published private(set) var isLoading = false
    @Published private(set) var pendingAutoplay = false
    @Published private(set) var errorMessage: String?
    /// Whether the failure was the network's, which a saved surah wouldn't have met.
    @Published private(set) var errorIsNetwork = false
    /// Whether an item's audio is on this device, and whether the device has a connection, as
    /// Downloads answers both. Tests leave everything unsaved and online.
    var isSaved: (QueueItem) -> Bool = { _ in false }
    var isOffline: () -> Bool = { false }

    /// The queue waiting at a surah that isn't on this device and couldn't be streamed. It holds
    /// its place there, never moving to another surah by itself.
    struct OfflineStop: Equatable {
        let title: String
        /// How many of the queue's surahs play without a connection.
        let saved: Int
        let total: Int
        let isOffline: Bool
    }

    var offlineStop: OfflineStop? {
        guard errorMessage != nil, errorIsNetwork, let item = current, !isSaved(item) else { return nil }
        return OfflineStop(
            title: item.chapter.displayName, saved: queue.filter { isSaved($0.item) }.count, total: queue.count,
            isOffline: isOffline()
        )
    }
    /// Plays the surah again when it ends instead of moving on. Next, Previous
    /// and the queue still move freely. Off at each launch.
    @Published var repeatsSurah = false

    private let library: api.QuranLibrary
    private let history: ListeningHistory
    private let stream: StreamSource
    private let rules = api.ListeningRules()
    private let currentRecordingSubject = CurrentValueSubject<SurahRecording?, Never>(nil)
    private var subscriptions: Set<AnyCancellable> = []
    private var loadGeneration = 0
    private var loadTask: Task<Void, Never>?
    private var pendingPositionMs: Int64 = 0
    private var autoplayOnLoad = true
    private var restoredPaused = false
    /// Whether the current surah's audio, and so its text, has been loaded. A session restored at launch waits for Play.
    private(set) var engineLoadedForCurrentTrack = false
    private var historySuppressedForCurrent = false
    private var hideFromContinue = false
    private var lastSaved = Date.distantPast
    #if DEBUG
    private var shouldFailNextStreamOnce = ProcessInfo.processInfo.arguments.contains("-tilawa-fail-next-stream")
    #endif

    private var isPlayerFailed: Bool {
        if case .failed = player.state { return true }
        return false
    }

    var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        currentRecordingSubject.eraseToAnyPublisher()
    }

    deinit {
        loadTask?.cancel()
    }

    init(library: api.QuranLibrary, player: PlaybackController, history: ListeningHistory, stream: StreamSource? = nil) {
        self.library = library
        self.player = player
        self.history = history
        self.stream = stream ?? { try await library.surahStream(chapterId: $0, editionId: $1) }

        player.clock.$elapsed
            .sink { [weak self] elapsed in self?.elapsedChanged(elapsed) }
            .store(in: &subscriptions)

        player.$state
            .sink { [weak self] state in
                guard let self else { return }
                guard self.engineLoadedForCurrentTrack else { return }
                if state == .playing {
                    self.restoredPaused = false
                    self.historySuppressedForCurrent = false
                    if self.hideFromContinue {
                        self.hideFromContinue = false
                        self.syncCurrentRecording()
                    }
                }
                if state == .playing || state == .buffering {
                    if self.errorMessage != nil { self.errorMessage = nil }
                }
                if state == .paused || state == .ended { self.saveSession() }
                if case .failed = state {
                    self.errorIsNetwork = true
                    self.errorMessage = String(localized: "Couldn’t play. Check your connection.")
                }
            }
            .store(in: &subscriptions)

        history.mutations
            .sink { [weak self] mutation in
                guard let self, let currentRec = self.current?.recording else { return }
                let affected: Bool
                switch mutation {
                case .cleared:
                    affected = true
                case .removed(let recording):
                    affected = currentRec.sameTrack(other: recording)
                }
                if affected {
                    self.historySuppressedForCurrent = true
                    self.hideFromContinue = true
                    self.syncCurrentRecording()
                }
            }
            .store(in: &subscriptions)

        NotificationCenter.default
            .publisher(for: UIApplication.didEnterBackgroundNotification)
            .sink { [weak self] _ in
                self?.saveSession()
                LibraryWriteQueue.flush()
            }
            .store(in: &subscriptions)

        NotificationCenter.default
            .publisher(for: UIApplication.willTerminateNotification)
            .sink { [weak self] _ in
                self?.saveSession()
                LibraryWriteQueue.flush()
            }
            .store(in: &subscriptions)

        $queue.combineLatest($index)
            .dropFirst()
            .sink { queue, index in
                let recordings = queue.map(\.item.recording)
                LibraryWriteQueue.async { library.saveQueue(recordings: recordings, index: Int32(index ?? -1)) }
            }
            .store(in: &subscriptions)

        $queue.combineLatest($index)
            .sink { [weak self] queue, index in
                guard let self else { return }
                let hasCurrent = index.map { queue.indices.contains($0) } ?? false
                let hasNext = index.map { $0 + 1 < queue.count } ?? false
                self.player.updateRemoteCommandAvailability(
                    hasCurrent: hasCurrent,
                    hasNext: hasNext
                )
            }
            .store(in: &subscriptions)

        // The end of a surah already saved its session; Play starts it again from the top.
        player.onFinish = { [weak self] in
            guard let self else { return }
            if repeatsSurah { player.play() } else { advance() }
        }
        player.onNext = { [weak self] in self?.nextSurah() }
        player.onPrevious = { [weak self] in self?.previousSurah() }
        player.onPlay = { [weak self] in self?.resumeOrPlay() }
        player.onRetry = { [weak self] in self?.retry() }
        player.onExternalPause = { [weak self] in self?.handleExternalPause() }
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

    var previousItem: QueueItem? { index.flatMap { $0 > 0 ? queue[$0 - 1].item : nil } }
    var nextItem: QueueItem? { upcoming.first?.item }

    /// The queue's title, else the recording all its surahs share ("Reciter · Recording"), else "Queue".
    /// ponytail: the title isn't saved with the queue, so a restored collection queue shows its recording or "Queue".
    var queueName: String {
        if let queueTitle { return queueTitle }
        guard let first = queue.first?.item,
              queue.allSatisfy({ $0.item.edition.id == first.edition.id && $0.item.edition.provider == first.edition.provider })
        else { return String(localized: "Queue") }
        return "\(first.reciter.displayName) · \(first.edition.recordingName)"
    }

    var canPlay: Bool { !queue.isEmpty }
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

    /// Restores a session paused at launch inside the saved queue without opening
    /// a network stream or publishing Now Playing metadata until Play.
    func restore(_ session: ListeningSession, from catalog: Catalog) {
        guard queue.isEmpty, let item = catalog.item(for: session.recording) else { return }
        let items: [QueueItem], start: Int
        if let saved = LibraryWriteQueue.sync({ library.restoredQueue(recording: session.recording) }) {
            let at = min(max(Int(saved.index), 0), max(saved.recordings.count - 1, 0))
            let before = saved.recordings[..<at].compactMap(catalog.item(for:))
            let afterSlice = at + 1 < saved.recordings.count ? saved.recordings[(at + 1)...].compactMap(catalog.item(for:)) : []
            items = before + [item] + afterSlice
            start = before.count
        } else {
            items = catalog.queue(item.edition)
            guard let found = items.firstIndex(where: { $0.chapter.id == item.chapter.id }) else { return }
            start = found
        }
        let resumeMs = max(session.resumePositionMs(currentRevision: item.edition.revision), 0)
        loadTask?.cancel()
        loadGeneration += 1
        pendingPositionMs = resumeMs
        autoplayOnLoad = false
        pendingAutoplay = false
        restoredPaused = true
        engineLoadedForCurrentTrack = false
        historySuppressedForCurrent = false
        hideFromContinue = false
        queue = items.map { QueueEntry(item: $0) }
        index = start
        syncCurrentRecording()
        setTiming(nil)
        errorMessage = nil
        isLoading = false
        showsLens = item.edition.hasTiming
        player.setRestoredPreview(
            elapsed: Double(resumeMs) / 1000,
            duration: Double(max(session.durationMs, 0)) / 1000,
            ayah: session.ayah
        )
    }

    func play(_ items: [QueueItem], startingAt start: Int = 0, positionMs: Int64 = 0, title: String? = nil) {
        queueTitle = title
        open(at: start, in: items.map { QueueEntry(item: $0) }, positionMs: positionMs)
    }

    func retry() {
        guard let index else { return }
        let resumeMs: Int64
        if let uncommitted = player.uncommittedResumeStart {
            resumeMs = Self.ms(uncommitted)
        } else if player.duration > 0 {
            resumeMs = Self.ms(player.elapsed)
        } else {
            resumeMs = pendingPositionMs
        }
        open(at: index, positionMs: resumeMs, autoplay: true)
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

    func moveQueued(entries snapshot: [QueueEntry], fromOffsets source: IndexSet, toOffset destination: Int) {
        let movingIDs = source.compactMap { snapshot.indices.contains($0) ? snapshot[$0].id : nil }
        guard !movingIDs.isEmpty else { return }
        let upcomingStart = upcoming.startIndex
        let currentUpcoming = Array(upcoming)
        let currentUpcomingIDs = Set(currentUpcoming.map(\.id))
        // Reject stale moves if any dragged entry has already advanced out of Up Next.
        guard movingIDs.allSatisfy({ currentUpcomingIDs.contains($0) }) else { return }

        let movingSet = Set(movingIDs)
        let anchorID: QueueEntry.ID? = snapshot.indices
            .filter { $0 >= destination }
            .map { snapshot[$0].id }
            .first { !movingSet.contains($0) && currentUpcomingIDs.contains($0) }

        let extracted = currentUpcoming.filter { movingSet.contains($0.id) }
        var remaining = currentUpcoming.filter { !movingSet.contains($0.id) }
        let insertionOffset: Int
        if let anchorID, let anchorIdx = remaining.firstIndex(where: { $0.id == anchorID }) {
            insertionOffset = anchorIdx
        } else {
            insertionOffset = remaining.count
        }
        remaining.insert(contentsOf: extracted, at: insertionOffset)
        queue.replaceSubrange(upcomingStart..<queue.endIndex, with: remaining)
    }

    func moveQueued(fromOffsets source: IndexSet, toOffset destination: Int) {
        moveQueued(entries: Array(upcoming), fromOffsets: source, toOffset: destination)
    }

    func removeQueued(_ id: QueueEntry.ID) {
        guard let position = upcoming.firstIndex(where: { $0.id == id }) else { return }
        queue.remove(at: position)
    }

    func clearUpcoming() {
        queue.removeSubrange(upcoming.indices)
    }

    private func open(at newIndex: Int, in items: [QueueEntry]? = nil, positionMs: Int64 = 0, autoplay: Bool = true) {
        guard (items ?? queue).indices.contains(newIndex) else { return }
        saveSession()
        loadTask?.cancel()
        loadGeneration += 1
        let generation = loadGeneration
        pendingPositionMs = max(positionMs, 0)
        autoplayOnLoad = autoplay
        pendingAutoplay = autoplay
        restoredPaused = !autoplay
        engineLoadedForCurrentTrack = false
        historySuppressedForCurrent = false
        hideFromContinue = false
        player.prepareForTransition(startAt: Double(pendingPositionMs) / 1000)
        if let items { queue = items }
        index = newIndex
        syncCurrentRecording()
        setTiming(nil)
        reader = nil
        errorMessage = nil
        isLoading = true

        let item = queue[newIndex].item
        let startPositionMs = pendingPositionMs
        showsLens = item.edition.hasTiming
        loadTask = Task { [weak self] in
            await self?.load(item, generation: generation, positionMs: startPositionMs)
        }
    }

    private func handleExternalPause() {
        if isLoading {
            autoplayOnLoad = false
            pendingAutoplay = false
            restoredPaused = true
        }
    }

    private func load(_ item: QueueItem, generation: Int, positionMs: Int64) async {
        guard !Task.isCancelled, generation == loadGeneration else { return }
        #if DEBUG
        if shouldFailNextStreamOnce && autoplayOnLoad {
            shouldFailNextStreamOnce = false
            isLoading = false
            pendingAutoplay = false
            errorIsNetwork = true
            errorMessage = QuranFailure(code: .NETWORK, retryable: true, message: "Network unavailable").localizedMessage
            showsLens = false
            return
        }
        #endif
        do {
            // Downloads plays the file it lists, whichever version the catalog names now.
            let saved = item.playsSavedCopy
                ? try await library.savedSurah(chapterId: item.chapter.id, editionId: item.edition.id) : nil
            let result = saved == nil ? try await stream(item.chapter.id, item.edition.id) : nil
            guard generation == loadGeneration else { return }
            isLoading = false
            pendingAutoplay = false
            guard let track = saved ?? result?.track, let url = Downloads.playbackURL(track.trackUrl) else {
                Diagnostics.log.error("Surah unavailable: \(String(describing: result?.failure?.code), privacy: .public)")
                errorIsNetwork = result?.failure?.code == .NETWORK
                errorMessage = result?.failure?.localizedMessage ?? String(localized: "This surah can't be played right now.")
                showsLens = false
                return
            }
            setTiming(track.timing)
            reader = library.readerText(track: track).map(ReaderSurah.init)
            engineLoadedForCurrentTrack = true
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
            Diagnostics.log.error("Surah failed to load")
            isLoading = false
            pendingAutoplay = false
            errorIsNetwork = true
            errorMessage = String(localized: "Could not connect. Please try again.")
            showsLens = false
        }
    }

    private func advance() {
        guard !upcoming.isEmpty else { return }
        open(at: upcoming.startIndex)
    }

    // MARK: - Transport

    func resumeOrPlay() {
        if errorMessage != nil || isPlayerFailed {
            retry()
        } else if current == nil {
            advance()
        } else if isLoading {
            autoplayOnLoad = true
            pendingAutoplay = true
            restoredPaused = false
        } else if !engineLoadedForCurrentTrack, let index {
            let resumeMs = pendingPositionMs > 0 ? pendingPositionMs : Self.ms(player.elapsed)
            open(at: index, positionMs: resumeMs, autoplay: true)
        } else {
            player.play()
        }
    }

    func pause() {
        if isLoading {
            autoplayOnLoad = false
            pendingAutoplay = false
            restoredPaused = true
        }
        player.pause()
    }

    func togglePlay() {
        if errorMessage != nil || isPlayerFailed {
            retry()
        } else if current == nil {
            advance()
        } else if isLoading {
            autoplayOnLoad.toggle()
            pendingAutoplay = autoplayOnLoad
            restoredPaused = !autoplayOnLoad
        } else if !engineLoadedForCurrentTrack, let index {
            let resumeMs = pendingPositionMs > 0 ? pendingPositionMs : Self.ms(player.elapsed)
            open(at: index, positionMs: resumeMs, autoplay: true)
        } else {
            player.toggle()
        }
    }

    func nextSurah() { advance() }

    /// Keeps only what plays without a connection, in the queue's order, and plays from where it stopped.
    func playDownloaded() {
        guard let index else { return }
        let kept = queue.enumerated().filter { isSaved($0.element.item) }
        guard let start = kept.firstIndex(where: { $0.offset > index }) ?? kept.indices.first else { return }
        open(at: start, in: kept.map(\.element))
    }

    func previousSurah() {
        if let index, rules.previousSurahGoesBack(positionMs: Self.ms(player.elapsed), queueIndex: Int32(index)) {
            open(at: index - 1)
        } else if engineLoadedForCurrentTrack {
            player.restart()
        } else {
            pendingPositionMs = 0
            player.updatePreviewElapsed(0)
        }
    }

    func nextAyah() {
        guard engineLoadedForCurrentTrack else { return }
        if let start = ayahStart(library.nextAyahStartMs) { player.seek(to: start) }
    }

    func previousAyah() {
        guard engineLoadedForCurrentTrack else { return }
        if let start = ayahStart(library.previousAyahStartMs) { player.seek(to: start) }
    }

    private func ayahStart(_ target: (Int32, Int32, Int64) -> Int64?) -> Double? {
        guard let item = current else { return nil }
        return target(item.edition.id, item.chapter.id, Self.ms(player.elapsed)).map { Double($0) / 1000 }
    }

    private static func ms(_ seconds: Double) -> Int64 { Int64(seconds * 1000) }

    func seek(to seconds: Double) {
        guard player.duration > 0 else { return }
        let clamped = min(max(seconds, 0), player.duration)
        if engineLoadedForCurrentTrack {
            player.seek(to: clamped)
        } else {
            pendingPositionMs = Self.ms(clamped)
            player.updatePreviewElapsed(clamped)
        }
    }

    private func setTiming(_ segments: [VerseTiming]?) {
        let spans = (segments ?? []).map {
            AyahSpan(ayah: $0.verseNumber, start: Double($0.startMs) / 1000, end: Double($0.endMs) / 1000)
        }
        if self.spans != spans { self.spans = spans }
    }

    // MARK: - History

    var continueRecording: SurahRecording? {
        hideFromContinue ? nil : current?.recording
    }

    private func syncCurrentRecording() {
        let next = continueRecording
        if currentRecordingSubject.value != next {
            currentRecordingSubject.send(next)
        }
    }

    private func elapsedChanged(_ elapsed: Double) {
        guard engineLoadedForCurrentTrack else { return }
        let item = hasTiming ? current : nil, positionMs = Self.ms(elapsed)
        let number = item.flatMap { library.ayahAt(editionId: $0.edition.id, chapterId: $0.chapter.id, positionMs: positionMs) }
        if player.clock.ayah != number { player.clock.ayah = number }
        let recited = item.flatMap {
            library.recitedAyahAt(editionId: $0.edition.id, chapterId: $0.chapter.id, positionMs: positionMs)
        }
        if player.clock.recited != recited { player.clock.recited = recited }
        if player.isPlaying, rules.periodicSaveDue(sinceLastSaveMs: Self.ms(Date().timeIntervalSince(lastSaved))) {
            saveSession(elapsed: elapsed)
        }
    }

    func saveSession(elapsed: Double? = nil) {
        let positionMs = Self.ms(elapsed ?? player.elapsed), durationMs = Self.ms(player.duration)
        guard !restoredPaused,
              !historySuppressedForCurrent,
              engineLoadedForCurrentTrack,
              let item = current,
              rules.recordsSession(positionMs: positionMs, durationMs: durationMs) else { return }
        lastSaved = Date()
        history.record(item.recording, positionMs: positionMs, durationMs: durationMs, ayah: ayah)
    }
}

extension QuranFailure {
    var localizedMessage: String {
        switch code {
        case .NETWORK: String(localized: "Could not connect. Please try again.")
        case .EDITION_NOT_FOUND: String(localized: "This recording is no longer available.")
        case .SURAH_UNAVAILABLE: String(localized: "This surah is unavailable in the selected recording.")
        }
    }
}

/// Non-observing playback actions injected via environment so rows and cards can start
/// or enqueue playback without subscribing to `NowPlaying` updates.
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

    @MainActor func resumeOrPlay() { nowPlaying?.resumeOrPlay() }

    @MainActor func play(_ items: [QueueItem], startingAt start: Int = 0, positionMs: Int64 = 0, title: String? = nil) {
        nowPlaying?.play(items, startingAt: start, positionMs: positionMs, title: title)
    }

    @MainActor func enqueue(_ item: QueueItem, next: Bool = false) {
        nowPlaying?.enqueue(item, next: next)
    }

    @MainActor var currentRecordingValue: SurahRecording? { nowPlaying?.continueRecording }

    @MainActor var currentRecordingPublisher: AnyPublisher<SurahRecording?, Never> {
        nowPlaying?.currentRecordingPublisher ?? Empty().eraseToAnyPublisher()
    }
}

extension PlaybackActions {
    @MainActor func resume(_ session: ListeningSession, in catalog: Catalog) {
        if currentRecordingValue?.sameTrack(other: session.recording) == true {
            resumeOrPlay()
            return
        }
        guard let item = catalog.item(for: session.recording) else { return }
        let queue = catalog.queue(item.edition)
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
