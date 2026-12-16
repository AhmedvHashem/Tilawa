import AVKit
import Shared
import SwiftUI

/// Full-screen obsidian stage displaying unboxed surah calligraphy, scrubber, transport controls,
/// optional Āyah Lens (for timed recordings), AirPlay picker, and Queue sheet trigger.
struct NowPlayingView: View {
    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var nowPlaying: NowPlaying
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var router: AppRouter
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playbackActions
    @Environment(\.listeningHistory) private var listeningHistory
    @Environment(\.surahLengths) private var surahLengths
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.dismiss) private var dismiss
    @AppStorage(AppearanceChoice.key) private var appearance = AppearanceChoice.system

    var body: some View {
        NowPlayingContent(
            nowPlaying: nowPlaying,
            player: nowPlaying.player,
            dismiss: { dismiss() },
            openQueue: { router.showsQueue = true }
        )
        .sheet(isPresented: $router.showsQueue) {
            QueueSheet()
                .preferredColorScheme(appearance.preferredColorScheme)
                .environmentObject(catalog)
                .environmentObject(nowPlaying)
                .environmentObject(userLibrary)
                .environmentObject(router)
                .environment(\.navigator, navigator)
                .environment(\.playbackActions, playbackActions)
                .environment(\.listeningHistory, listeningHistory)
                .environment(\.surahLengths, surahLengths)
                .environment(\.tilawaAccent, accentChoice.color)
                .environment(\.tilawaAccentChoice, accentChoice)
                .tint(accentChoice.color)
        }
        .tilawaCollectionNamingAlert(router: router, userLibrary: userLibrary, isActiveHost: !router.showsQueue)
    }
}

private struct NowPlayingContent: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject var player: PlaybackController
    let dismiss: () -> Void
    let openQueue: () -> Void

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.verticalSizeClass) private var verticalSizeClass
    @Environment(\.dynamicTypeSize) private var dynamicTypeSize

    var body: some View {
        let stageAccent = accentChoice.darkStageColor
        let isCompactHeight = verticalSizeClass == .compact

        ZStack {
            NowPlayingStageBackground()

            VStack(spacing: 0) {
                topBar(compact: isCompactHeight)

                if let item = nowPlaying.current {
                    if isCompactHeight {
                        compactLandscapeBody(item: item, stageAccent: stageAccent)
                    } else {
                        portraitBody(item: item, stageAccent: stageAccent)
                    }
                } else {
                    Spacer()
                    StateMessage(symbol: "music.note", title: "No surah selected", message: "Choose a reciter to start listening")
                        .foregroundStyle(.white)
                    Spacer()
                }
            }
            .foregroundStyle(.white)
        }
        .preferredColorScheme(.dark)
        .environment(\.colorScheme, .dark)
        .onChange(of: nowPlaying.errorMessage) { _, message in
            if let message, !message.isEmpty {
                AccessibilityNotification.Announcement(message).post()
            }
        }
    }

    private func portraitBody(item: QueueItem, stageAccent: Color) -> some View {
        GeometryReader { proxy in
            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 0) {
                    Spacer(minLength: 8)
                    calligraphyHero(chapter: item.chapter, isCompactHeight: false)
                    Spacer(minLength: 8)

                    metadataHeader(item: item, stageAccent: stageAccent)
                        .padding(.horizontal, 28)

                    NowPlayingScrubber(
                        clock: player.clock,
                        duration: player.duration,
                        versesCount: item.chapter.versesCount,
                        seek: nowPlaying.seek(to:)
                    )
                    .id(nowPlaying.currentID)
                    .padding(.horizontal, 28)
                    .padding(.top, 4)

                    if let message = nowPlaying.errorMessage {
                        errorBanner(message: message)
                            .padding(.horizontal, 24)
                            .padding(.top, 12)
                    }

                    transportControls(compact: false)
                        .padding(.top, nowPlaying.errorMessage != nil ? 12 : 16)

                    if nowPlaying.showsLens {
                        AyahLensBand(
                            clock: player.clock,
                            spans: nowPlaying.spans,
                            duration: player.duration,
                            versesCount: item.chapter.versesCount,
                            isPlaying: player.isPlaying,
                            seek: nowPlaying.seek(to:),
                            previous: nowPlaying.previousAyah,
                            next: nowPlaying.nextAyah
                        )
                        .id(nowPlaying.currentID)
                        .padding(.top, 10)
                    } else {
                        Spacer().frame(height: 16)
                    }

                    bottomUtilityBar(item: item)
                        .padding(.horizontal, 44)
                        .padding(.top, 14)
                        .padding(.bottom, 22)
                }
                .frame(minHeight: proxy.size.height)
            }
        }
    }

    private func compactLandscapeBody(item: QueueItem, stageAccent: Color) -> some View {
        HStack(alignment: .center, spacing: 20) {
            calligraphyHero(chapter: item.chapter, isCompactHeight: true)
                .frame(maxWidth: 260, maxHeight: .infinity)
                .padding(.leading, 16)

            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 10) {
                    metadataHeader(item: item, stageAccent: stageAccent)

                    NowPlayingScrubber(
                        clock: player.clock,
                        duration: player.duration,
                        versesCount: item.chapter.versesCount,
                        seek: nowPlaying.seek(to:)
                    )
                    .id(nowPlaying.currentID)

                    if let message = nowPlaying.errorMessage {
                        errorBanner(message: message)
                    }

                    transportControls(compact: true)

                    if nowPlaying.showsLens {
                        AyahLensBand(
                            clock: player.clock,
                            spans: nowPlaying.spans,
                            duration: player.duration,
                            versesCount: item.chapter.versesCount,
                            isPlaying: player.isPlaying,
                            seek: nowPlaying.seek(to:),
                            previous: nowPlaying.previousAyah,
                            next: nowPlaying.nextAyah
                        )
                        .id(nowPlaying.currentID)
                    }

                    bottomUtilityBar(item: item)
                        .padding(.horizontal, 12)
                }
                .padding(.trailing, 24)
                .padding(.vertical, 8)
            }
        }
        .padding(.bottom, 8)
    }

    private func topBar(compact: Bool) -> some View {
        HStack {
            Button {
                dismiss()
            } label: {
                Image(systemName: "chevron.down")
                    .font(.body.weight(.semibold))
                    .foregroundStyle(Theme.stageSecondaryLabel)
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .accessibilityLabel("Dismiss Now Playing")

            Spacer()

            Capsule()
                .fill(Color.white.opacity(0.32))
                .frame(width: 38, height: 5)
                .allowsHitTesting(false)
                .accessibilityHidden(true)

            Spacer()

            Color.clear.frame(width: 44, height: 44)
        }
        .padding(.horizontal, 12)
        .padding(.top, compact ? 2 : 8)
        .gesture(
            DragGesture(minimumDistance: 24)
                .onEnded { value in
                    if value.translation.height > 60 && abs(value.translation.width) < 60 {
                        dismiss()
                    }
                }
        )
    }

    @ViewBuilder
    private func calligraphyHero(chapter: Chapter, isCompactHeight: Bool) -> some View {
        ZStack {
            if SurahCalligraphy.glyphPath(for: chapter.id) != nil {
                SurahGlyph(chapterId: chapter.id, widthFill: 0.78, heightFill: 0.62)
                    .fill(Theme.goldLeafGradient)
                    .frame(
                        maxWidth: isCompactHeight ? 240 : 300,
                        minHeight: isCompactHeight ? 110 : 160,
                        maxHeight: isCompactHeight ? 200 : 260
                    )
            } else {
                Text(chapter.arabicName)
                    .font(.largeTitle.weight(.bold))
                    .minimumScaleFactor(0.5)
                    .foregroundStyle(Theme.goldLeafInk)
            }
        }
        .padding(.horizontal, isCompactHeight ? 8 : 24)
        .contentShape(Rectangle())
        .simultaneousGesture(
            DragGesture(minimumDistance: 36)
                .onEnded { value in
                    if !isCompactHeight && !dynamicTypeSize.isAccessibilitySize && value.translation.height > 90 && abs(value.translation.width) < 60 {
                        dismiss()
                    }
                },
            including: (!isCompactHeight && !dynamicTypeSize.isAccessibilitySize) ? .all : .none
        )
        .accessibilityHidden(true)
    }

    private func metadataHeader(item: QueueItem, stageAccent: Color) -> some View {
        HStack(alignment: .center, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text(item.chapter.displayName)
                        .font(.title2.weight(.bold))
                        .foregroundStyle(.white)
                        .lineLimit(1)
                        .layoutPriority(1)
                        .accessibilityAddTraits(.isHeader)
                    if let arabic = item.chapter.secondaryName {
                        Text(arabic)
                            .arabic(18, relativeTo: .title3)
                            .foregroundStyle(Theme.stageSecondaryLabel)
                            .lineLimit(1)
                    }
                }

                Button {
                    navigator.openRecording(item.edition, of: item.reciter, chapterId: item.chapter.id)
                } label: {
                    Text(verbatim: "\(item.reciter.displayName) · \(item.edition.recordingName) · \(item.edition.riwayahShortName)")
                        .font(.subheadline)
                        .foregroundStyle(Theme.stageSecondaryLabel)
                        .lineLimit(1)
                }
                .buttonStyle(.plain)
                .accessibilityHint("Show this surah in its recording")
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            let isFav = userLibrary.isFavorite(item.recording)
            Button {
                TilawaHaptics.impact(.light)
                userLibrary.toggleFavorite(item.recording)
            } label: {
                Image(systemName: isFav ? "star.fill" : "star")
                    .font(.title3)
                    .foregroundStyle(isFav ? stageAccent : Theme.stageSecondaryLabel)
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel(isFav ? "Remove from Favorites" : "Add to Favorites")
        }
    }

    private func errorBanner(message: String) -> some View {
        HStack(spacing: 10) {
            Image(systemName: "exclamationmark.triangle")
                .font(.body.weight(.medium))
            Text(message)
                .font(.footnote)
                .frame(maxWidth: .infinity, alignment: .leading)
            Button {
                TilawaHaptics.impact(.medium)
                nowPlaying.retry()
            } label: {
                Text("Retry")
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(Color(hex: 0x121315))
                    .padding(.horizontal, 14)
                    .padding(.vertical, 6)
                    .background(.white, in: Capsule())
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
        }
        .foregroundStyle(Color(hex: 0xFFB0AA))
        .padding(.vertical, 4)
        .padding(.leading, 14)
        .padding(.trailing, 6)
        .background(Color(hex: 0xFF6961).opacity(0.18), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
    }

    private func transportControls(compact: Bool) -> some View {
        let playSize: CGFloat = compact ? 58 : 72
        return HStack(spacing: compact ? 28 : 42) {
            Button {
                TilawaHaptics.impact(.light)
                nowPlaying.previousSurah()
            } label: {
                Image(systemName: "backward.end.fill")
                    .font(compact ? .title3 : .title2)
                    .foregroundStyle(.white)
                    .frame(minWidth: 48, minHeight: 48)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .disabled(!nowPlaying.canPlay)
            .accessibilityLabel("Previous Surah")

            Button {
                TilawaHaptics.impact(.medium)
                nowPlaying.togglePlay()
            } label: {
                ZStack {
                    let isLoadingPlayback = (player.isActive && (player.state == .buffering || player.state == .preparing))
                        || (nowPlaying.isLoading && nowPlaying.pendingAutoplay)
                    if isLoadingPlayback {
                        ProgressView()
                            .tint(Color(hex: 0x121315))
                    } else {
                        Image(systemName: player.isPlaying ? "pause.fill" : "play.fill")
                            .font(compact ? .title2 : .title)
                            .foregroundStyle(Color(hex: 0x121315))
                    }
                }
                .frame(width: playSize, height: playSize)
                .background(.white, in: Circle())
                .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .disabled(!nowPlaying.canPlay && nowPlaying.errorMessage == nil)
            .accessibilityLabel(player.isActive || (nowPlaying.isLoading && nowPlaying.pendingAutoplay) ? "Pause" : "Play")

            Button {
                TilawaHaptics.impact(.light)
                nowPlaying.nextSurah()
            } label: {
                Image(systemName: "forward.end.fill")
                    .font(compact ? .title3 : .title2)
                    .foregroundStyle(nowPlaying.nextItem != nil ? .white : .white.opacity(0.32))
                    .frame(minWidth: 48, minHeight: 48)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .disabled(nowPlaying.nextItem == nil)
            .accessibilityLabel("Next Surah")
        }
        .environment(\.layoutDirection, .leftToRight)
    }

    private func bottomUtilityBar(item: QueueItem) -> some View {
        HStack {
            Menu {
                RecordingActions(
                    recording: item.recording,
                    play: { nowPlaying.resumeOrPlay() },
                    showsPlayAction: false,
                    showsQueueInsertion: false
                )
            } label: {
                Image(systemName: "ellipsis.circle")
                    .font(.title3)
                    .foregroundStyle(Color.white.opacity(0.78))
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .accessibilityLabel("More actions")

            Spacer()

            AirPlayRoutePicker()
                .frame(width: 44, height: 44)
                .accessibilityLabel("Audio Output")

            Spacer()

            Button {
                openQueue()
            } label: {
                Image(systemName: "list.bullet")
                    .font(.title3.weight(.medium))
                    .foregroundStyle(Color.white.opacity(0.78))
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("now_playing_queue_button")
            .accessibilityLabel("Queue")
        }
    }
}

private struct NowPlayingScrubber: View {
    @ObservedObject var clock: PlaybackClock
    let duration: Double
    let versesCount: Int32
    let seek: (Double) -> Void

    @GestureState private var dragScrub: Double?
    @StateObject private var hold = SeekHold()

    var body: some View {
        let safeDuration = max(duration, 0)
        let isEnabled = safeDuration > 0
        let isScrubbing = dragScrub != nil
        let time = isEnabled
            ? min(max(dragScrub ?? hold.time ?? clock.elapsed, 0), safeDuration)
            : max(clock.elapsed, 0)
        let remaining = max(safeDuration - time, 0)
        let progress = isEnabled ? min(max(time / safeDuration, 0), 1) : 0

        VStack(spacing: 0) {
            GeometryReader { geo in
                let width = geo.size.width
                let trackHeight: CGFloat = isScrubbing ? 11 : 7

                VStack(spacing: 0) {
                    Spacer(minLength: 0)
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(Color.white.opacity(isEnabled ? (isScrubbing ? 0.28 : 0.20) : 0.14))
                        Capsule()
                            .fill(Color.white.opacity(isScrubbing ? 1.0 : 0.88))
                            .frame(width: max(0, width * progress))
                    }
                    .frame(height: trackHeight)
                    .clipShape(Capsule())
                    .frame(height: 12, alignment: .center)
                    .padding(.bottom, 6)
                }
                .animation(.snappy(duration: 0.16), value: isScrubbing)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .contentShape(Rectangle())
                .highPriorityGesture(
                    DragGesture(minimumDistance: 0, coordinateSpace: .local)
                        .updating($dragScrub) { value, state, _ in
                            guard isEnabled else { return }
                            state = targetTime(for: value.location.x, width: width)
                        }
                        .onEnded { value in
                            guard isEnabled else { return }
                            seekHeld(targetTime(for: value.location.x, width: width))
                        },
                    including: isEnabled ? .all : .none
                )
            }
            .frame(height: 40)
            .accessibilityElement()
            .accessibilityIdentifier("now_playing_scrubber")
            .accessibilityLabel("Position")
            .accessibilityValue(positionAccessibilityValue(time: time))
            .accessibilityAdjustableAction { direction in
                guard isEnabled else { return }
                let step = min(max(safeDuration * 0.05, 5), 30)
                seekHeld(time + (direction == .increment ? step : -step))
            }

            HStack {
                Text(isEnabled || clock.elapsed > 0 ? time.clockTime : "--:--")
                Spacer()
                Text(isEnabled ? String(localized: "−\(remaining.clockTime)").localizedDigits : "--:--")
            }
            .font(.caption.monospacedDigit())
            .foregroundStyle(isScrubbing ? .white : Theme.stageSecondaryLabel)
            .animation(.easeOut(duration: 0.15), value: isScrubbing)
        }
        .environment(\.layoutDirection, .leftToRight)
        .onChange(of: clock.elapsed) { _, elapsed in
            hold.update(elapsed)
        }
    }

    private func targetTime(for x: CGFloat, width: CGFloat) -> Double {
        guard duration > 0, width > 0 else { return 0 }
        let fraction = min(max(Double(x / width), 0), 1)
        return fraction * duration
    }

    private func seekHeld(_ target: Double) {
        guard duration > 0 else { return }
        let upperBound = duration > 1 ? duration - 0.25 : duration * 0.99
        let clamped = min(max(target, 0), upperBound)
        hold.start(clamped)
        seek(clamped)
    }

    private func positionAccessibilityValue(time: Double) -> String {
        if let ayah = clock.ayah {
            return "\(String(localized: "Āyah \(ayah) of \(versesCount)").localizedDigits), \(time.clockTime)"
        }
        return time.clockTime
    }
}

private struct AirPlayRoutePicker: UIViewRepresentable {
    func makeUIView(context: Context) -> AVRoutePickerView {
        let view = AVRoutePickerView()
        view.tintColor = UIColor.white.withAlphaComponent(0.78)
        view.activeTintColor = UIColor.white
        view.prioritizesVideoDevices = false
        return view
    }

    func updateUIView(_ uiView: AVRoutePickerView, context: Context) {}
}
