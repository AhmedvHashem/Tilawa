import Shared
import SwiftUI

/// Present on every screen. It shows the observed player state, never the
/// last button pressed. The time rule runs along the top and the controls sit
/// in the middle; a timed recording adds the āyah lens along the bottom.
struct PlayerBar: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject private var player: PlaybackController
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.layoutDirection) private var direction

    init(nowPlaying: NowPlaying) {
        self.nowPlaying = nowPlaying
        self._player = ObservedObject(wrappedValue: nowPlaying.player)
    }

    static let lensHeight: CGFloat = 36

    static func height(showsLens: Bool) -> CGFloat { 84 + (showsLens ? lensHeight : 0) }

    private var isEmpty: Bool { nowPlaying.current == nil }

    var body: some View {
        VStack(spacing: 0) {
            TimeRule(
                clock: player.clock,
                duration: player.duration,
                versesCount: nowPlaying.current?.chapter.versesCount ?? 0,
                isEmpty: isEmpty,
                seek: nowPlaying.seek(to:)
            )
            .frame(height: 28)
            .disabled(isEmpty)

            // Equal sides keep the surah at the bar's true centre.
            HStack(spacing: 16) {
                playButton
                    .help(player.isActive ? "Pause" : "Play")
                    .accessibilityLabel(player.isActive ? "Pause" : "Play")
                    .disabled(!nowPlaying.canPlay)
                    .frame(maxWidth: .infinity, alignment: .leading)
                pager
                trailing.frame(maxWidth: .infinity, alignment: .trailing)
            }
            .padding(.horizontal, 16)
            // Centred between the time rule's knob and the lens, which leaves
            // Play and the pager as much room below as above.
            .padding(.bottom, 7)
            .frame(height: 56)

            if let stop = nowPlaying.offlineStop {
                OfflineStopBand(
                    stop: stop, canSkip: nowPlaying.nextItem != nil,
                    retry: nowPlaying.retry, skip: nowPlaying.skip, playDownloaded: nowPlaying.playDownloaded
                )
                .frame(height: Self.lensHeight)
            } else if nowPlaying.showsLens {
                AyahLensBand(
                    clock: player.clock,
                    spans: nowPlaying.spans,
                    duration: player.duration,
                    versesCount: nowPlaying.current?.chapter.versesCount ?? 0,
                    isPlaying: player.isPlaying,
                    seek: nowPlaying.seek(to:),
                    previous: nowPlaying.previousAyah,
                    next: nowPlaying.nextAyah
                )
                .frame(height: Self.lensHeight)
            }
        }
        .frame(height: Self.height(showsLens: nowPlaying.showsLens || nowPlaying.offlineStop != nil), alignment: .top)
        .surface(.plain, in: Rectangle(), fallback: Theme.playerSurface)
        .overlay(alignment: .top) { Theme.hairline.frame(height: 0.5) }
    }

    // MARK: - Centre

    private var title: some View {
        Group {
            if let item = nowPlaying.current {
                // Repeat matches the star's width so calligraphy stays dead-centre
                // and both stay in place as surah names change.
                HStack(spacing: 2) {
                    repeatButton
                    VStack(spacing: 1) {
                        SurahCalligraphyLink(item: item)
                        if let error = nowPlaying.errorMessage {
                            Text(error).foregroundStyle(.red)
                        } else {
                            // The calligraphy names the surah in Arabic, so the Arabic
                            // interface needs only the reciter. An import's title is the line above.
                            HStack(alignment: .firstTextBaseline, spacing: 4) {
                                if !Interface.isArabic, item.imported == nil {
                                    SurahTitle(title: item.chapter.displayName, recording: item.recording)
                                    Text(verbatim: "·")
                                }
                                ReciterName(recording: item.recording)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity)
                    FavoriteButton(recording: item.recording, name: item.chapter.displayName, glyphSize: 12, width: 24)
                }
            } else {
                VStack(spacing: 1) {
                    Text("No surah selected")
                        .font(.system(size: 13, weight: .semibold))
                    Text("Choose a reciter to start listening")
                }
            }
        }
        .font(.system(size: 11))
        .foregroundStyle(Theme.labelSecondary)
        .lineLimit(1)
        .contextMenu {
            if let item = nowPlaying.current {
                RecordingActions(recording: item.recording, play: player.play)
            }
        }
    }

    /// Repeat Surah, opposite the star: tertiary while off, the accent while on.
    private var repeatButton: some View {
        let isOn = nowPlaying.repeatsSurah
        return Button { nowPlaying.repeatsSurah.toggle() } label: {
            Image(systemName: "repeat.1")
                .font(.system(size: 12))
                .foregroundStyle(isOn ? accent : Theme.labelTertiary)
                .frame(width: 24, height: 28)
                .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.favorite))
        .help("Repeat Surah")
        .accessibilityLabel("Repeat Surah")
        .accessibilityAddTraits(isOn ? .isSelected : [])
    }

    // MARK: - Pager

    /// The previous surah, the current one and the next in one capsule. Fixed
    /// slots keep the current surah centred and ⏮ ⏭ in place as names change.
    /// ⏮ restarts the surah after its first three seconds; the āyah lens has
    /// its own buttons.
    private var pager: some View {
        HStack(spacing: 0) {
            NeighbourButton(
                item: nowPlaying.previousItem, edge: .leading, label: "Previous Surah",
                action: nowPlaying.previousSurah
            )
            .disabled(isEmpty)
            title
                .environment(\.layoutDirection, direction)
                .padding(.horizontal, 4)
                .frame(width: 224)
            NeighbourButton(
                item: nowPlaying.nextItem, edge: .trailing, label: "Next Surah",
                action: nowPlaying.nextSurah
            )
            .disabled(nowPlaying.nextItem == nil)
        }
        .padding(.horizontal, 4)
        .frame(height: 48)
        .surface(.plain, in: Capsule(), fallback: Theme.card)
        .overlay(Capsule().strokeBorder(Theme.hairline, lineWidth: 0.5))
        // Playback controls keep their direction in right-to-left languages,
        // as Apple's playback controls do.
        .environment(\.layoutDirection, .leftToRight)
    }

    /// The accent circle: prominent Liquid Glass on macOS 26, a flat fill below.
    @ViewBuilder
    private var playButton: some View {
        let glyph = ZStack {
            if player.state == .buffering || player.state == .preparing || nowPlaying.isLoading {
                ProgressView().controlSize(.small).tint(.white)
            } else {
                Image(systemName: player.isPlaying ? "pause.fill" : "play.fill").font(.system(size: 16))
            }
        }
        .foregroundStyle(.white)
        if #available(macOS 26, *) {
            Button(action: nowPlaying.togglePlay) { glyph.frame(width: 26, height: 26) }
                .buttonStyle(.glassProminent)
                .opacity(nowPlaying.canPlay ? 1 : 0.45)
                .buttonBorderShape(.circle)
                .controlSize(.large)
        } else {
            Button(action: nowPlaying.togglePlay) {
                glyph
                    .frame(width: 40, height: 40)
                    .background(accent, in: Circle())
                    .shadow(color: accent.opacity(0.35), radius: 4, y: 2)
                    .contentShape(Circle())
            }
            .buttonStyle(PressFeedback(.primary))
        }
    }

    // MARK: - Trailing

    private var trailing: some View {
        HStack(spacing: 8) {
            if nowPlaying.errorMessage != nil {
                Button("Retry", action: nowPlaying.retry).glassPill().controlSize(.small)
            }
            VolumeButton(volume: $nowPlaying.volume)
        }
    }
}

/// The surah's name in calligraphy, which opens its recording.
private struct SurahCalligraphyLink: View {
    let item: QueueItem
    @Environment(\.navigator) private var navigator

    var body: some View {
        Button {
            // An import lives in Imports, and a saved copy the catalog no longer lists in Downloads.
            if item.imported != nil {
                navigator.show(.imports)
            } else if item.playsSavedCopy {
                navigator.show(.downloads)
            } else {
                navigator.openRecording(item.edition, of: item.reciter, chapterId: item.chapter.id)
            }
        } label: {
            Group {
                if let bounds = SurahCalligraphy.glyphPath(for: item.chapter.id)?.bounds {
                    SurahGlyph(chapterId: item.chapter.id, widthFill: 1, heightFill: 1)
                        .fill(Theme.ornamentTitle)
                        .frame(width: 22 * bounds.width / bounds.height, height: 22)
                } else {
                    Text(item.chapter.displayName)
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundStyle(.primary)
                }
            }
            .padding(.top, 3)
            // The whole row, not only the strokes, takes the click.
            .frame(maxWidth: .infinity)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.link))
        .linkPointer()
        .help(item.chapter.displayName)
        .accessibilityLabel(item.chapter.displayName)
        .accessibilityHint(item.imported == nil ? "Show this surah in its recording" : "Show Imports")
        .accessibilityAddTraits(.isLink)
    }
}

/// Where the queue waits at a surah that isn't on this Mac, in the āyah lens's place: what
/// happened, and the three ways on. Nothing here changes the queue's order.
private struct OfflineStopBand: View {
    let stop: NowPlaying.OfflineStop
    let canSkip: Bool
    let retry: () -> Void
    let skip: () -> Void
    let playDownloaded: () -> Void

    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "wifi.slash").foregroundStyle(Theme.labelSecondary)
            Text("\(stop.title) isn’t downloaded").fontWeight(.semibold)
            (Text(stop.isOffline ? "You’re offline." : "Could not connect.")
                + Text(verbatim: " ")
                + Text("\(stop.saved) of \(stop.total) surahs in this queue are saved on this Mac."))
                .foregroundStyle(Theme.labelSecondary)
                .truncationMode(.tail)
            Spacer(minLength: 8)
            Button("Retry", action: retry)
            Button("Skip", action: skip).disabled(!canSkip)
            Button("Play Downloaded", action: playDownloaded).disabled(stop.saved == 0)
        }
        .font(.system(size: 11.5))
        .lineLimit(1)
        .controlSize(.small)
        .padding(.horizontal, 16)
        .frame(maxHeight: .infinity)
        .overlay(alignment: .top) { Theme.hairline.frame(height: 0.5) }
        .accessibilityElement(children: .contain)
    }
}

/// ⏮ or ⏭ in the pager, with the queued surah it leads to in faded
/// calligraphy. The name comes up under the pointer.
private struct NeighbourButton: View {
    let item: QueueItem?
    let edge: HorizontalEdge
    let label: LocalizedStringKey
    let action: () -> Void

    @State private var isHovered = false
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            HStack(spacing: 7) {
                if edge == .leading { glyph; name } else { name; glyph }
            }
            .padding(.horizontal, 11)
            .frame(width: 108, height: 38, alignment: edge == .leading ? .leading : .trailing)
            .contentShape(Capsule())
        }
        .buttonStyle(PressFeedback(.icon))
        .onHover { isHovered = $0 }
        .help(item.map { Text(verbatim: $0.chapter.displayName) } ?? Text(label))
        .accessibilityLabel(label)
        .accessibilityValue(item?.chapter.displayName ?? "")
    }

    private var glyph: some View {
        Image(systemName: edge == .leading ? "backward.end.fill" : "forward.end.fill")
            .font(.system(size: 13))
            .foregroundStyle(.primary)
    }

    /// At 15 pt, or smaller when a long name would overflow its slot.
    @ViewBuilder
    private var name: some View {
        if let item, let bounds = SurahCalligraphy.glyphPath(for: item.chapter.id)?.bounds {
            let height = min(15, 62 * bounds.height / bounds.width)
            SurahGlyph(chapterId: item.chapter.id, widthFill: 1, heightFill: 1)
                .fill(Theme.ornamentTitle)
                .frame(width: height * bounds.width / bounds.height, height: height)
                .opacity(isHovered && isEnabled ? 1 : 0.62)
                .animation(.easeOut(duration: 0.12), value: isHovered)
        }
    }
}

// MARK: - Time rule

/// Elapsed time, the whole surah and its duration: the same plain rule for
/// every recording, timed or not.
private struct TimeRule: View {
    @ObservedObject var clock: PlaybackClock
    let duration: Double
    let versesCount: Int32
    let isEmpty: Bool
    let seek: (Double) -> Void

    @State private var scrub: Double?
    @State private var isDragging = false
    @StateObject private var hold = SeekHold()
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let time = scrub ?? hold.time ?? clock.elapsed
        HStack(spacing: 8) {
            Text(isEmpty ? "" : time.clockTime)
                .frame(width: 42, alignment: .leading)
            // The system slider: dragging previews the time and seeks on release;
            // a key or VoiceOver step seeks at once.
            Slider(
                value: Binding(get: { min(time, duration) }, set: { value in
                    if isDragging { scrub = value } else { seekHeld(value) }
                }),
                in: 0...max(duration, 1),
                onEditingChanged: { editing in
                    isDragging = editing
                    if !editing, let target = scrub {
                        seekHeld(target)
                        scrub = nil
                    }
                }
            )
            .controlSize(.small)
            .tint(accent)
            .noFocusRing()
            .accessibilityLabel("Position")
            .accessibilityValue(positionValue)
            .accessibilityAdjustableAction { direction in
                seekHeld(clock.elapsed + (direction == .increment ? 5 : -5))
            }
            Text(isEmpty || duration == 0 ? "" : duration.clockTime)
                .frame(width: 42, alignment: .trailing)
        }
        .font(.system(size: 10).monospacedDigit())
        .foregroundStyle(Theme.labelSecondary)
        .padding(.horizontal, 16)
        // The timeline keeps its direction in right-to-left languages.
        .environment(\.layoutDirection, .leftToRight)
        .onChange(of: clock.elapsed) { hold.update($0) }
    }

    private func seekHeld(_ target: Double) {
        let target = min(max(target, 0), duration * 0.999)
        hold.start(target)
        seek(target)
    }

    private var positionValue: Text {
        let time = Text(verbatim: clock.elapsed.clockTime)
        guard let ayah = clock.ayah else { return time }
        return Text("Ayah \(ayah) of \(versesCount)") + Text(verbatim: ", ") + time
    }
}

/// Holds a seek's target on screen until the player reports it, so a control
/// doesn't jump back to the old position while a streamed seek completes.
@MainActor
final class SeekHold: ObservableObject {
    @Published private(set) var time: Double?
    private var until = Date.distantPast

    func start(_ target: Double) {
        time = target
        until = Date().addingTimeInterval(3)
    }

    func update(_ elapsed: Double) {
        guard let time else { return }
        if abs(elapsed - time) < 0.75 || Date() > until { self.time = nil }
    }
}

// MARK: - Volume

/// The speaker opens a slider in a capsule that grows over the buttons beside
/// it, as in Music. It closes when the pointer leaves it, on Escape, or from
/// the speaker again.
private struct VolumeButton: View {
    @Binding var volume: Float

    @State private var isOpen = false
    @State private var closing: Task<Void, Never>?
    @FocusState private var sliderFocused: Bool

    var body: some View {
        speaker(label: "Volume") { setOpen(true) }
            .opacity(isOpen ? 0 : 1)
            .overlay(alignment: .trailing) {
                if isOpen { capsule.transition(.opacity) }
            }
    }

    private var capsule: some View {
        HStack(spacing: 10) {
            Slider(value: $volume, in: 0...1)
                .controlSize(.small)
                .frame(width: 110)
                .focused($sliderFocused)
                .noFocusRing()
                .accessibilityLabel("Volume")
            speaker(label: "Close Volume", glass: false) { setOpen(false) }
        }
        .padding(.leading, 16)
        .padding(.trailing, 5)
        .frame(height: 40)
        .surface(.plain, in: Capsule(), fallback: Theme.card)
        .overlay(Capsule().strokeBorder(Theme.hairline, lineWidth: 0.5))
        .shadow(color: .black.opacity(0.14), radius: 8, y: 3)
        // The capsule's speaker sits over the one that opened it.
        .alignmentGuide(.trailing) { $0[.trailing] - 5 }
        .onHover { inside in inside ? closing?.cancel() : closeSoon(after: 1.2) }
        .onChange(of: volume) { _ in closeSoon(after: 2) }
        .onExitCommand { setOpen(false) }
    }

    /// A glass circle on macOS 26, Play's quieter sibling. Its waves show the
    /// level, as the menu bar's speaker does, and a slash shows it muted.
    @ViewBuilder
    private func speaker(label: LocalizedStringKey, glass: Bool = true, action: @escaping () -> Void) -> some View {
        let symbol = Image(systemName: volume > 0 ? "speaker.wave.3.fill" : "speaker.slash.fill", variableValue: Double(volume))
            .font(.system(size: 13))
        Group {
            if #available(macOS 26, *), glass {
                Button(action: action) { symbol.frame(width: 18, height: 18) }
                    .buttonStyle(.glass)
                    .buttonBorderShape(.circle)
                    .controlSize(.large)
                    .tint(nil)
            } else {
                Button(action: action) { symbol.frame(width: 30, height: 30).contentShape(Circle()) }
                    .buttonStyle(PressFeedback(.icon))
            }
        }
        .help(label)
        .accessibilityLabel(label)
    }

    private func setOpen(_ open: Bool) {
        closing?.cancel()
        withAnimation(.easeOut(duration: 0.15)) { isOpen = open }
        sliderFocused = open
        // In case the pointer never enters the capsule.
        if open { closeSoon(after: 3) }
    }

    private func closeSoon(after seconds: Double) {
        closing?.cancel()
        closing = Task { @MainActor in
            try? await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
            if !Task.isCancelled { setOpen(false) }
        }
    }
}
