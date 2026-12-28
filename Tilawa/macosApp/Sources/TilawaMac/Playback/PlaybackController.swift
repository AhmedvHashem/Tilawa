import AppKit
import AVFoundation
import Combine
import MediaPlayer

enum PlaybackState: Equatable {
    case idle
    case preparing
    case buffering
    case playing
    case paused
    case ended
    case failed(String)
}

struct PlaybackMetadata {
    let chapterId: Int32
    let title: String
    let artist: String
    let album: String
}

private struct ArtworkImageBox: @unchecked Sendable {
    let image: NSImage?
}

/// The playback position, which ticks five times a second, and the ayah at
/// it. Kept apart from the controller so that only the views showing the
/// position re-render on each tick.
@MainActor
final class PlaybackClock: ObservableObject {
    @Published var elapsed: Double = 0 { didSet { tickedAt = Date() } }
    /// The ayah at the position; only a timed recording has one.
    @Published var ayah: Int32?
    /// The ayah whose recitation started last, for the reader. It lasts through the silence after an ayah.
    @Published var recited: Int32?
    private var tickedAt = Date()

    /// The position at `date`. While playing it runs on from the last tick, at
    /// most one tick's worth, so a moving view can draw between ticks.
    func position(at date: Date, playing: Bool) -> Double {
        playing ? elapsed + min(max(date.timeIntervalSince(tickedAt), 0), 0.25) : elapsed
    }
}

/// The app-owned player. Its observed AVFoundation state is the only playback truth.
@MainActor
final class PlaybackController: ObservableObject {
    @Published private(set) var state: PlaybackState = .idle
    @Published private(set) var duration: Double = 0
    @Published var volume: Float = 1 { didSet { player.volume = volume } }
    let clock = PlaybackClock()

    var elapsed: Double { clock.elapsed }

    var isPlaying: Bool { state == .playing }
    var isActive: Bool { state == .playing || state == .buffering }
    var onFinish: (() -> Void)?
    var onNext: (() -> Void)?
    var onPrevious: (() -> Void)?

    private let player = AVPlayer()
    private var metadata: PlaybackMetadata?
    private var artwork: MPMediaItemArtwork?
    private var pendingStart: Double = 0
    private var firstAudio: FirstAudio?
    private var timeObserver: Any?
    private var playerStateObserver: NSKeyValueObservation?
    private var itemObservers: [NSKeyValueObservation] = []
    private var notificationObservers: [NSObjectProtocol] = []
    private var accentObserver: NSObjectProtocol?
    private var remoteTargets: [(MPRemoteCommand, Any)] = []
    private var artworkGeneration = 0
    private var artworkTask: Task<Void, Never>?

    init() {
        timeObserver = player.addPeriodicTimeObserver(
            forInterval: CMTime(seconds: 0.2, preferredTimescale: 600), queue: .main
        ) { [weak self] time in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.clock.elapsed = time.seconds.isFinite ? max(time.seconds, 0) : 0
                self.refreshDuration()
            }
        }
        playerStateObserver = player.observe(\.timeControlStatus, options: [.initial, .new]) { [weak self] _, _ in
            DispatchQueue.main.async { self?.refreshState() }
        }
        configureRemoteCommands()
        accentObserver = NotificationCenter.default.addObserver(
            forName: NSColor.systemColorsDidChangeNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshArtwork() }
        }
    }

    deinit {
        artworkTask?.cancel()
        if let timeObserver { player.removeTimeObserver(timeObserver) }
        itemObservers.forEach { $0.invalidate() }
        notificationObservers.forEach(NotificationCenter.default.removeObserver)
        if let accentObserver { NotificationCenter.default.removeObserver(accentObserver) }
        remoteTargets.forEach { command, target in command.removeTarget(target) }
    }

    /// Loads an item; `startAt` is applied once the item is ready to seek.
    func load(_ url: URL?, metadata: PlaybackMetadata? = nil, startAt: Double = 0, autoplay: Bool = false) {
        clearItemObservers()
        artworkTask?.cancel()
        artworkGeneration += 1
        artwork = nil
        self.metadata = metadata
        pendingStart = startAt
        clock.elapsed = 0
        duration = 0
        firstAudio = nil

        guard let url else {
            player.replaceCurrentItem(with: nil)
            state = .idle
            MPNowPlayingInfoCenter.default().nowPlayingInfo = nil
            return
        }

        let item = AVPlayerItem(url: url)
        player.replaceCurrentItem(with: item)
        player.volume = volume
        state = .preparing
        observe(item)
        if autoplay {
            firstAudio = FirstAudio()
            player.play()
        } else {
            // A player that was playing keeps its rate across items, so loading paused says so.
            player.pause()
        }
        updateNowPlaying()
        scheduleArtworkRender(for: metadata?.chapterId)
    }

    func play() {
        guard player.currentItem != nil else { return }
        if state == .ended { seek(to: 0) }
        player.play()
    }

    func pause() { player.pause() }

    func toggle() { isActive ? pause() : play() }

    func next() { onNext?() }

    func previous() { onPrevious?() }

    func seek(to seconds: Double) {
        player.seek(
            to: CMTime(seconds: max(seconds, 0), preferredTimescale: 600),
            toleranceBefore: .zero,
            toleranceAfter: .zero
        ) { [weak self] _ in
            DispatchQueue.main.async { self?.updateNowPlaying() }
        }
    }

    func restart() { seek(to: 0) }

    func clear() { load(nil) }

    /// Re-renders Now Playing artwork when the app or system accent changes.
    func refreshArtwork() {
        guard let chapterId = metadata?.chapterId else { return }
        scheduleArtworkRender(for: chapterId)
    }

    private func scheduleArtworkRender(for chapterId: Int32?) {
        artworkTask?.cancel()
        artworkGeneration += 1
        let generation = artworkGeneration
        guard let chapterId else {
            if artwork != nil {
                artwork = nil
                updateNowPlaying()
            }
            return
        }
        let accent = AccentChoice.current.artworkAccentRGB()
        artworkTask = Task { [weak self] in
            let boxed = await Task.detached(priority: .utility) {
                ArtworkImageBox(image: SurahCalligraphy.artworkImage(for: chapterId, accent: accent))
            }.value
            guard !Task.isCancelled, let self, self.artworkGeneration == generation else { return }
            if let image = boxed.image {
                self.artwork = MPMediaItemArtwork(boundsSize: image.size) { _ in image }
            } else {
                self.artwork = nil
            }
            self.updateNowPlaying()
        }
    }

    private func observe(_ item: AVPlayerItem) {
        itemObservers = [
            item.observe(\.status, options: [.initial, .new]) { [weak self, weak item] _, _ in
                DispatchQueue.main.async {
                    guard let self, let item, self.player.currentItem === item else { return }
                    if item.status == .failed { self.logFailure(item.error) }
                    if item.status == .readyToPlay, self.pendingStart > 0 {
                        self.seek(to: self.pendingStart)
                        self.pendingStart = 0
                    }
                    self.refreshState()
                }
            },
            item.observe(\.duration, options: [.initial, .new]) { [weak self, weak item] _, _ in
                DispatchQueue.main.async {
                    guard let self, let item, self.player.currentItem === item else { return }
                    self.refreshDuration()
                }
            },
        ]

        notificationObservers = [
            NotificationCenter.default.addObserver(
                forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main
            ) { [weak self] _ in
                MainActor.assumeIsolated {
                    guard let self else { return }
                    self.clock.elapsed = self.duration
                    self.state = .ended
                    self.updateNowPlaying()
                    self.onFinish?()
                }
            },
            NotificationCenter.default.addObserver(
                forName: .AVPlayerItemFailedToPlayToEndTime, object: item, queue: .main
            ) { [weak self] notification in
                MainActor.assumeIsolated {
                    let error = notification.userInfo?[AVPlayerItemFailedToPlayToEndTimeErrorKey] as? Error
                    self?.logFailure(error)
                    self?.state = .failed(error?.localizedDescription ?? String(localized: "Playback failed"))
                }
            },
        ]
    }

    /// The error's domain and code only: its description can name the file.
    private func logFailure(_ error: Error?) {
        firstAudio = nil
        let error = error as NSError?
        Diagnostics.log.error("Playback failed: \(error?.domain ?? "unknown", privacy: .public) \(error?.code ?? 0, privacy: .public)")
    }

    private func clearItemObservers() {
        itemObservers.forEach { $0.invalidate() }
        itemObservers.removeAll()
        notificationObservers.forEach(NotificationCenter.default.removeObserver)
        notificationObservers.removeAll()
    }

    private func refreshDuration() {
        let seconds = player.currentItem?.duration.seconds ?? 0
        let duration = seconds.isFinite && seconds > 0 ? seconds : 0
        guard self.duration != duration else { return }
        self.duration = duration
        updateNowPlaying()
    }

    private func refreshState() {
        guard let item = player.currentItem else {
            state = .idle
            return
        }
        if item.status == .failed {
            state = .failed(item.error?.localizedDescription ?? player.error?.localizedDescription ?? String(localized: "Playback failed"))

            return
        }
        if item.status == .unknown {
            state = .preparing
            return
        }
        switch player.timeControlStatus {
        case .playing:
            state = .playing
            firstAudio?.end()
            firstAudio = nil
        case .waitingToPlayAtSpecifiedRate: state = .buffering
        case .paused where state != .ended: state = .paused
        default: break
        }
        updateNowPlaying()
    }

    private func configureRemoteCommands() {
        let commands = MPRemoteCommandCenter.shared()
        remoteTargets = [
            (commands.playCommand, commands.playCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.play() }
                return .success
            }),
            (commands.pauseCommand, commands.pauseCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.pause() }
                return .success
            }),
            (commands.togglePlayPauseCommand, commands.togglePlayPauseCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.toggle() }
                return .success
            }),
            (commands.nextTrackCommand, commands.nextTrackCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.next() }
                return .success
            }),
            (commands.previousTrackCommand, commands.previousTrackCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.previous() }
                return .success
            }),
            (commands.changePlaybackPositionCommand, commands.changePlaybackPositionCommand.addTarget { [weak self] event in
                guard let event = event as? MPChangePlaybackPositionCommandEvent else { return .commandFailed }
                DispatchQueue.main.async { self?.seek(to: event.positionTime) }
                return .success
            }),
        ]
    }

    /// The system advances the elapsed time from the rate, so this runs on
    /// state, duration and seek changes rather than on every position tick.
    private func updateNowPlaying() {
        guard let metadata else { return }
        let elapsed = player.currentTime().seconds
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: metadata.title,
            MPMediaItemPropertyArtist: metadata.artist,
            MPMediaItemPropertyAlbumTitle: metadata.album,
            MPMediaItemPropertyPlaybackDuration: duration,
            MPNowPlayingInfoPropertyElapsedPlaybackTime: elapsed.isFinite ? max(elapsed, 0) : 0,
            MPNowPlayingInfoPropertyPlaybackRate: isPlaying ? 1 : 0,
        ]
        if let artwork {
            info[MPMediaItemPropertyArtwork] = artwork
        }
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info
        MPNowPlayingInfoCenter.default().playbackState = isPlaying ? .playing : .paused
    }
}
