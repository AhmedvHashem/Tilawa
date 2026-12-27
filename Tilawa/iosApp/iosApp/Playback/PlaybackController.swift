import AVFoundation
import Combine
import MediaPlayer
import os
import UIKit

private struct ArtworkImageBox: @unchecked Sendable {
    let image: UIImage?
}

/// The app-owned player. Its observed `AVPlayer` state is the single source of playback truth.
@MainActor
final class PlaybackController: ObservableObject {
    @Published private(set) var state: PlaybackState = .idle
    @Published private(set) var duration: Double = 0
    @Published var volume: Float = 1 { didSet { player.volume = volume } }
    let clock = PlaybackClock()

    var elapsed: Double { clock.elapsed }
    var isPlaying: Bool { state == .playing }
    var isActive: Bool { state == .playing || (!explicitlyPaused && (state == .buffering || state == .preparing)) }

    var onFinish: (() -> Void)?
    var onNext: (() -> Void)?
    var onPrevious: (() -> Void)?
    var onPlay: (() -> Void)?
    var onRetry: (() -> Void)?
    var onExternalPause: (() -> Void)?

    /// Exposed internally for unit tests verifying `FirstAudio` fires once per track load.
    private(set) var firstAudioStartCount = 0
    /// Exposed internally for tests checking remote command state without clobbering global centers.
    private(set) var remotePreviousEnabled = false
    private(set) var remoteNextEnabled = false
    /// Preserves an uncommitted resume target until a seek completes or playback advances.
    private(set) var uncommittedResumeStart: Double?

    private let player = AVPlayer()
    private let configuresAudioSession: Bool
    private let registersSystemControls: Bool
    private let audioSessionQueue = DispatchQueue(label: "com.hashem.tilawa.audio-session", qos: .userInitiated)
    private let intentGeneration = OSAllocatedUnfairLock(initialState: 0)
    private var metadata: PlaybackMetadata?
    private var artwork: MPMediaItemArtwork?
    private var pendingStart: Double = 0
    private var isApplyingPendingStart = false
    private var seekGeneration = 0
    private var firstAudio: FirstAudio?
    private var hasRecordedFirstAudio = false
    private var timeObserver: Any?
    private var playerStateObserver: NSKeyValueObservation?
    private var itemObservers: [NSKeyValueObservation] = []
    private var notificationObservers: [NSObjectProtocol] = []
    private var audioSessionObservers: [NSObjectProtocol] = []
    private var remoteTargets: [(MPRemoteCommand, Any)] = []
    private var artworkGeneration = 0
    private var artworkTask: Task<Void, Never>?
    private var explicitlyPaused = true
    private var resumeAfterInterruption = false
    private var hasPublishedNowPlaying = false

    init(configuresAudioSession: Bool = true, registersSystemControls: Bool = true) {
        self.configuresAudioSession = configuresAudioSession
        self.registersSystemControls = registersSystemControls
        if configuresAudioSession {
            configureAudioSessionCategory()
        }
        timeObserver = player.addPeriodicTimeObserver(
            forInterval: CMTime(seconds: 0.2, preferredTimescale: 600),
            queue: .main
        ) { [weak self] time in
            MainActor.assumeIsolated {
                guard let self, self.pendingStart <= 0, !self.isApplyingPendingStart else { return }
                self.clock.elapsed = time.seconds.isFinite ? max(time.seconds, 0) : 0
                self.refreshDuration()
            }
        }
        playerStateObserver = player.observe(\.timeControlStatus, options: [.initial, .new]) { [weak self] _, _ in
            DispatchQueue.main.async { self?.refreshState() }
        }
        observeAudioSession()
        if registersSystemControls {
            configureRemoteCommands()
        }
    }

    deinit {
        artworkTask?.cancel()
        if let timeObserver { player.removeTimeObserver(timeObserver) }
        itemObservers.forEach { $0.invalidate() }
        notificationObservers.forEach(NotificationCenter.default.removeObserver)
        audioSessionObservers.forEach(NotificationCenter.default.removeObserver)
        remoteTargets.forEach { command, target in command.removeTarget(target) }
    }

    /// Loads an item; `startAt` is applied once ready to seek.
    func load(_ url: URL?, metadata: PlaybackMetadata? = nil, startAt: Double = 0, autoplay: Bool = false) {
        clearItemObservers()
        artworkTask?.cancel()
        artworkGeneration += 1
        artwork = nil
        bumpPlaybackIntent()
        seekGeneration += 1
        self.metadata = metadata
        pendingStart = max(startAt, 0)
        uncommittedResumeStart = pendingStart > 0 ? pendingStart : nil
        isApplyingPendingStart = false
        clock.elapsed = pendingStart
        duration = 0
        firstAudio = nil
        hasRecordedFirstAudio = false
        resumeAfterInterruption = false

        guard let url else {
            explicitlyPaused = true
            hasPublishedNowPlaying = false
            player.pause()
            player.replaceCurrentItem(with: nil)
            state = .idle
            if registersSystemControls {
                MPNowPlayingInfoCenter.default().nowPlayingInfo = nil
            }
            return
        }

        let item = AVPlayerItem(url: url)
        player.replaceCurrentItem(with: item)
        player.volume = volume
        explicitlyPaused = !autoplay
        state = .preparing
        observe(item)
        if autoplay {
            hasPublishedNowPlaying = true
            startFirstAudioIfNeeded()
            beginPlaybackWithAudioSession()
            updateNowPlaying()
            scheduleArtworkRender(for: metadata?.chapterId)
        }
    }

    /// Populates UI clock/duration for a cold-launch paused restore without creating
    /// an AVPlayerItem, opening a network stream, or publishing system Now Playing metadata.
    func setRestoredPreview(elapsed: Double, duration: Double, ayah: Int32?) {
        clearItemObservers()
        artworkTask?.cancel()
        artworkGeneration += 1
        artwork = nil
        metadata = nil
        bumpPlaybackIntent()
        seekGeneration += 1
        pendingStart = max(elapsed, 0)
        uncommittedResumeStart = pendingStart > 0 ? pendingStart : nil
        isApplyingPendingStart = false
        explicitlyPaused = true
        resumeAfterInterruption = false
        player.pause()
        player.replaceCurrentItem(with: nil)
        clock.elapsed = pendingStart
        clock.ayah = ayah
        clock.recited = ayah
        self.duration = max(duration, 0)
        state = .paused
    }

    /// Pauses current playback while resolving the next surah without tearing down the
    /// active AVPlayerItem or wiping Now Playing metadata mid-transition.
    func prepareForTransition(startAt: Double) {
        bumpPlaybackIntent()
        seekGeneration += 1
        explicitlyPaused = true
        resumeAfterInterruption = false
        firstAudio = nil
        pendingStart = max(startAt, 0)
        uncommittedResumeStart = pendingStart > 0 ? pendingStart : nil
        isApplyingPendingStart = false
        player.pause()
        clock.elapsed = pendingStart
        clock.ayah = nil
        clock.recited = nil
        duration = 0
        state = .preparing
    }

    func updatePreviewElapsed(_ seconds: Double) {
        let clamped = max(seconds, 0)
        pendingStart = clamped
        uncommittedResumeStart = clamped > 0 ? clamped : nil
        clock.elapsed = clamped
        clock.ayah = nil
        clock.recited = nil
    }

    func play() {
        if case .failed = state, let onRetry {
            onRetry()
            return
        }
        guard player.currentItem != nil else { return }
        explicitlyPaused = false
        resumeAfterInterruption = false
        let needsArtwork = !hasPublishedNowPlaying
        hasPublishedNowPlaying = true
        if state == .ended { seek(to: 0) }
        startFirstAudioIfNeeded()
        beginPlaybackWithAudioSession()
        if needsArtwork {
            updateNowPlaying()
            scheduleArtworkRender(for: metadata?.chapterId)
        }
    }

    func pause() {
        explicitlyPaused = true
        resumeAfterInterruption = false
        bumpPlaybackIntent()
        firstAudio = nil
        player.pause()
        refreshState()
    }

    func toggle() {
        isActive ? pause() : play()
    }

    func next() { onNext?() }

    func previous() { onPrevious?() }

    func seek(to seconds: Double) {
        pendingStart = 0
        uncommittedResumeStart = nil
        isApplyingPendingStart = false
        if state == .ended && (duration <= 0 || seconds < duration) {
            state = .paused
        }
        performSeek(to: seconds, isPendingStart: false)
    }

    func restart() { seek(to: 0) }

    func clear() { load(nil) }

    func refreshArtwork() {
        guard let chapterId = metadata?.chapterId else { return }
        scheduleArtworkRender(for: chapterId)
    }

    func updateRemoteCommandAvailability(hasCurrent: Bool, hasNext: Bool) {
        remotePreviousEnabled = hasCurrent
        remoteNextEnabled = hasNext
        guard registersSystemControls else { return }
        let commands = MPRemoteCommandCenter.shared()
        commands.previousTrackCommand.isEnabled = hasCurrent
        commands.nextTrackCommand.isEnabled = hasNext
    }

    func handleRemotePlay() {
        if let onPlay {
            onPlay()
        } else {
            play()
        }
    }

    func handleRemoteToggle() {
        if isActive {
            onExternalPause?()
            pause()
        } else {
            handleRemotePlay()
        }
    }

    // MARK: - Playback Intent & Seeking

    @discardableResult
    private func bumpPlaybackIntent() -> Int {
        intentGeneration.withLock { value in
            value += 1
            return value
        }
    }

    nonisolated private func currentPlaybackIntent() -> Int {
        intentGeneration.withLock { $0 }
    }

    private func startFirstAudioIfNeeded() {
        guard !hasRecordedFirstAudio, firstAudio == nil else { return }
        firstAudio = FirstAudio()
        firstAudioStartCount += 1
    }

    private func beginPlaybackWithAudioSession() {
        let generation = bumpPlaybackIntent()
        if !configuresAudioSession {
            player.play()
            refreshState()
            return
        }
        let intentBox = intentGeneration
        audioSessionQueue.async { [weak self] in
            guard intentBox.withLock({ $0 }) == generation else { return }
            do {
                let session = AVAudioSession.sharedInstance()
                try session.setCategory(.playback, mode: .spokenAudio, options: [])
                guard intentBox.withLock({ $0 }) == generation else { return }
                try session.setActive(true)
            } catch {
                let err = error as NSError
                Diagnostics.log.error("Audio session activation failed: \(err.domain, privacy: .public) \(err.code, privacy: .public)")
            }
            DispatchQueue.main.async {
                guard let self,
                      self.currentPlaybackIntent() == generation,
                      !self.explicitlyPaused,
                      self.player.currentItem != nil else { return }
                self.player.play()
                self.refreshState()
            }
        }
    }

    private func performSeek(to seconds: Double, isPendingStart: Bool) {
        guard let item = player.currentItem else {
            if isPendingStart {
                pendingStart = 0
                isApplyingPendingStart = false
            }
            return
        }
        let target = max(seconds, 0)
        seekGeneration += 1
        let generation = seekGeneration
        player.seek(
            to: CMTime(seconds: target, preferredTimescale: 600),
            toleranceBefore: .zero,
            toleranceAfter: .zero
        ) { [weak self, weak item] finished in
            DispatchQueue.main.async {
                guard let self, let item else { return }
                guard self.player.currentItem === item, generation == self.seekGeneration else { return }
                if isPendingStart {
                    self.isApplyingPendingStart = false
                    if finished {
                        self.pendingStart = 0
                        self.uncommittedResumeStart = nil
                    }
                } else if finished {
                    self.uncommittedResumeStart = nil
                }
                guard finished else { return }
                self.clock.elapsed = target
                self.updateNowPlaying()
            }
        }
    }

    // MARK: - Audio Session, Interruptions & Route Changes

    private func configureAudioSessionCategory() {
        audioSessionQueue.async {
            do {
                try AVAudioSession.sharedInstance().setCategory(.playback, mode: .spokenAudio, options: [])
            } catch {
                let err = error as NSError
                Diagnostics.log.error("Audio session category failed: \(err.domain, privacy: .public) \(err.code, privacy: .public)")
            }
        }
    }

    private func observeAudioSession() {
        let center = NotificationCenter.default
        let interruptionObserver = center.addObserver(
            forName: AVAudioSession.interruptionNotification,
            object: AVAudioSession.sharedInstance(),
            queue: .main
        ) { [weak self] notification in
            let userInfo = notification.userInfo
            let rawType = userInfo?[AVAudioSessionInterruptionTypeKey] as? UInt
            let rawOptions = (userInfo?[AVAudioSessionInterruptionOptionKey] as? UInt) ?? 0
            MainActor.assumeIsolated {
                guard let self,
                      let rawType,
                      let type = AVAudioSession.InterruptionType(rawValue: rawType) else { return }
                let options = AVAudioSession.InterruptionOptions(rawValue: rawOptions)
                self.handleInterruption(type: type, options: options)
            }
        }

        let routeObserver = center.addObserver(
            forName: AVAudioSession.routeChangeNotification,
            object: AVAudioSession.sharedInstance(),
            queue: .main
        ) { [weak self] notification in
            let rawReason = notification.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt
            MainActor.assumeIsolated {
                guard let self,
                      let rawReason,
                      let reason = AVAudioSession.RouteChangeReason(rawValue: rawReason) else { return }
                self.handleRouteChange(reason: reason)
            }
        }
        audioSessionObservers = [interruptionObserver, routeObserver]
    }

    /// Handled explicitly and exposed internally so unit tests can verify actual AVPlayer state transitions.
    func handleInterruption(type: AVAudioSession.InterruptionType, options: AVAudioSession.InterruptionOptions) {
        switch type {
        case .began:
            let shouldResumeLater = isActive || (!explicitlyPaused && player.currentItem != nil)
            resumeAfterInterruption = shouldResumeLater
            explicitlyPaused = true
            bumpPlaybackIntent()
            firstAudio = nil
            player.pause()
            onExternalPause?()
            refreshState()
        case .ended:
            let shouldResume = resumeAfterInterruption && options.contains(.shouldResume)
            resumeAfterInterruption = false
            if shouldResume {
                play()
            }
        @unknown default:
            break
        }
    }

    func handleRouteChange(reason: AVAudioSession.RouteChangeReason) {
        if reason == .oldDeviceUnavailable {
            resumeAfterInterruption = false
            onExternalPause?()
            pause()
        }
    }

    // MARK: - Artwork & Item Observation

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
                    if item.status == .failed {
                        self.logFailure(item.error)
                        self.pendingStart = 0
                        self.isApplyingPendingStart = false
                        self.explicitlyPaused = true
                        self.bumpPlaybackIntent()
                    }
                    if item.status == .readyToPlay, self.pendingStart > 0, !self.isApplyingPendingStart {
                        let target = self.pendingStart
                        self.isApplyingPendingStart = true
                        self.performSeek(to: target, isPendingStart: true)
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
            ) { [weak self, weak item] _ in
                MainActor.assumeIsolated {
                    guard let self, let item, self.player.currentItem === item else { return }
                    self.explicitlyPaused = true
                    self.bumpPlaybackIntent()
                    self.clock.elapsed = self.duration
                    self.state = .ended
                    self.updateNowPlaying()
                    self.onFinish?()
                }
            },
            NotificationCenter.default.addObserver(
                forName: .AVPlayerItemFailedToPlayToEndTime, object: item, queue: .main
            ) { [weak self, weak item] notification in
                MainActor.assumeIsolated {
                    guard let self, let item, self.player.currentItem === item else { return }
                    let error = notification.userInfo?[AVPlayerItemFailedToPlayToEndTimeErrorKey] as? Error
                    self.logFailure(error)
                    self.pendingStart = 0
                    self.isApplyingPendingStart = false
                    self.explicitlyPaused = true
                    self.bumpPlaybackIntent()
                    self.state = .failed(String(localized: "Playback failed"))
                    self.updateNowPlaying()
                }
            },
        ]
    }

    /// Log domain and code only; never log URLs, surah names, or reciters.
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
            state = .failed(String(localized: "Playback failed"))
            updateNowPlaying()
            return
        }
        if item.status == .unknown {
            state = .preparing
            return
        }
        switch player.timeControlStatus {
        case .playing:
            state = .playing
            explicitlyPaused = false
            if pendingStart <= 0 && !isApplyingPendingStart {
                uncommittedResumeStart = nil
            }
            if let pending = firstAudio {
                pending.end()
                firstAudio = nil
            }
            hasRecordedFirstAudio = true
        case .waitingToPlayAtSpecifiedRate:
            state = .buffering
        case .paused where state != .ended:
            state = .paused
        default:
            break
        }
        updateNowPlaying()
    }

    private func configureRemoteCommands() {
        let commands = MPRemoteCommandCenter.shared()
        commands.playCommand.isEnabled = true
        commands.pauseCommand.isEnabled = true
        commands.togglePlayPauseCommand.isEnabled = true
        commands.nextTrackCommand.isEnabled = false
        commands.previousTrackCommand.isEnabled = false
        commands.changePlaybackPositionCommand.isEnabled = true

        remoteTargets = [
            (commands.playCommand, commands.playCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.handleRemotePlay() }
                return .success
            }),
            (commands.pauseCommand, commands.pauseCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async {
                    self?.onExternalPause?()
                    self?.pause()
                }
                return .success
            }),
            (commands.togglePlayPauseCommand, commands.togglePlayPauseCommand.addTarget { [weak self] _ in
                DispatchQueue.main.async { self?.handleRemoteToggle() }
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

    private func updateNowPlaying() {
        guard registersSystemControls, hasPublishedNowPlaying, let metadata else { return }
        let elapsed: Double
        if pendingStart > 0 || isApplyingPendingStart {
            elapsed = clock.elapsed
        } else {
            let raw = player.currentTime().seconds
            elapsed = raw.isFinite ? max(raw, 0) : 0
        }
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: metadata.title,
            MPMediaItemPropertyArtist: metadata.artist,
            MPMediaItemPropertyAlbumTitle: metadata.album,
            MPMediaItemPropertyPlaybackDuration: duration,
            MPNowPlayingInfoPropertyElapsedPlaybackTime: elapsed,
            MPNowPlayingInfoPropertyPlaybackRate: isPlaying ? 1.0 : 0.0,
        ]
        if let artwork {
            info[MPMediaItemPropertyArtwork] = artwork
        }
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info
    }
}
