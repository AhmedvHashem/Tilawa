import Shared
import SwiftUI

/// Present on every screen. It shows the observed player state, never the
/// last button pressed.
struct PlayerBar: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject private var player: PlaybackController
    @Environment(\.tilawaAccent) private var accent

    init(nowPlaying: NowPlaying) {
        self.nowPlaying = nowPlaying
        self._player = ObservedObject(wrappedValue: nowPlaying.player)
    }

    static let height: CGFloat = 88

    private var isEmpty: Bool { nowPlaying.current == nil }

    var body: some View {
        HStack(spacing: 16) {
            trackInfo.frame(width: 250, alignment: .leading)
            VStack(spacing: 7) {
                transport
                seekRow.frame(maxWidth: 460)
            }
            // Playback controls and the timeline keep their direction in
            // right-to-left languages, as Apple's playback controls do.
            .environment(\.layoutDirection, .leftToRight)
            .frame(maxWidth: .infinity)
            trailing.frame(width: 250, alignment: .trailing)
        }
        .padding(.horizontal, 16)
        .frame(height: Self.height)
        .surface(.plain, in: Rectangle(), fallback: Theme.playerSurface)
        .overlay(alignment: .top) { Theme.hairline.frame(height: 0.5) }
    }

    private var trackInfo: some View {
        HStack(spacing: 11) {
            ZStack {
                if let chapter = nowPlaying.current?.chapter {
                    TileGlyph(text: chapter.id.formatted(), size: 22)
                        .foregroundStyle(Theme.ornamentBorder)
                } else {
                    Image(systemName: "music.note").foregroundStyle(Theme.labelTertiary)
                }
            }
            .frame(width: 52, height: 52)
            .background(Theme.mushafSurface, in: RoundedRectangle(cornerRadius: 8))
            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.hairline, lineWidth: 0.5))
            .shadow(color: .black.opacity(0.18), radius: 2, y: 1)
            .accessibilityHidden(true)

            VStack(alignment: .leading, spacing: 2) {
                if let item = nowPlaying.current {
                    SurahTitle(title: item.chapter.displayName, arabic: item.chapter.secondaryName, recording: item.recording)
                        .font(.system(size: 13, weight: .semibold))
                    ReciterName(recording: item.recording)
                        .font(.system(size: 11))
                        .foregroundStyle(Theme.labelSecondary)
                } else {
                    Text("Not Playing")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundStyle(Theme.labelSecondary)
                }
                if let error = nowPlaying.errorMessage {
                    Text(error).font(.system(size: 11)).foregroundStyle(.red)
                } else if isEmpty {
                    Text("Choose a reciter to start listening")
                        .font(.system(size: 11))
                        .foregroundStyle(Theme.labelSecondary)
                }
            }
            .lineLimit(1)
        }
        .contextMenu {
            if let item = nowPlaying.current {
                RecordingActions(recording: item.recording, play: player.play)
            }
        }
    }

    private var transport: some View {
        HStack(spacing: 8) {
            transportButton("backward.end.fill", label: "Previous ayah or surah", action: nowPlaying.previous)
                .disabled(isEmpty)

            playButton
                .help(player.isActive ? "Pause" : "Play")
                .accessibilityLabel(player.isActive ? "Pause" : "Play")
                .disabled(!nowPlaying.canPlay)

            transportButton("forward.end.fill", label: "Next ayah or surah", action: nowPlaying.next)
                .disabled(isEmpty)
        }
        .opacity(nowPlaying.canPlay ? 1 : 0.45)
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
            .buttonStyle(.plain)
        }
    }

    private func transportButton(_ symbol: String, label: LocalizedStringKey, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 14))
                .frame(width: 30, height: 30)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .help(label)
        .accessibilityLabel(label)
    }

    /// Only this row and the ayah tag watch the clock, which ticks five times a second.
    private var seekRow: some View {
        Watching(player.clock) { clock in seekRow(elapsed: clock.elapsed) }
    }

    private func seekRow(elapsed: Double) -> some View {
        HStack(spacing: 10) {
            Text(isEmpty ? "" : elapsed.clockTime)
                .frame(width: 44, alignment: .trailing)
            SeekBar(
                progress: nowPlaying.progress,
                markers: nowPlaying.markers,
                onScrub: nowPlaying.seek(toFraction:)
            )
            .frame(height: 14)
            .disabled(isEmpty)
            Text(isEmpty || player.duration == 0 ? "" : player.duration.clockTime)
                .frame(width: 44, alignment: .leading)
        }
        .font(.system(size: 10).monospacedDigit())
        .foregroundStyle(Theme.labelSecondary)
    }

    private var trailing: some View {
        HStack(spacing: 12) {
            if nowPlaying.errorMessage != nil {
                Button("Retry", action: nowPlaying.retry).glassPill().controlSize(.small)
            } else if let chapter = nowPlaying.current?.chapter {
                Watching(player.clock) { clock in
                    if let ayah = clock.ayah {
                        CapsuleTag(title: "Āyah \(ayah) of \(chapter.versesCount)", symbol: "waveform")
                            .accessibilityLabel("Ayah \(ayah) of \(chapter.versesCount)")
                    }
                }
            }

            HStack(spacing: 7) {
                Image(systemName: "speaker.wave.1.fill")
                    .font(.system(size: 10))
                    .foregroundStyle(Theme.labelSecondary)
                    .accessibilityHidden(true)
                Slider(value: $nowPlaying.volume, in: 0...1)
                    .controlSize(.mini)
                    .frame(width: 72)
                    .accessibilityLabel("Volume")
            }
        }
    }
}

/// The surah timeline. Timed recordings carry a tick at every ayah boundary.
private struct SeekBar: View {
    let progress: Double
    let markers: [Double]
    let onScrub: (Double) -> Void
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        GeometryReader { geo in
            let width = geo.size.width
            ZStack(alignment: .leading) {
                Capsule().fill(Theme.segment).frame(height: 4)
                Capsule().fill(accent).frame(width: width * progress, height: 4)
                if markers.count < 120 {
                    ForEach(markers, id: \.self) { marker in
                        RoundedRectangle(cornerRadius: 1)
                            .fill(Theme.labelTertiary)
                            .frame(width: 1.5, height: 6)
                            .offset(x: width * marker)
                    }
                }
                Circle()
                    .fill(.white)
                    .overlay(Circle().strokeBorder(Color.black.opacity(0.12), lineWidth: 0.5))
                    .frame(width: 11, height: 11)
                    .shadow(color: .black.opacity(0.25), radius: 1, y: 1)
                    .offset(x: width * progress - 5.5)
            }
            .frame(maxHeight: .infinity)
            .contentShape(Rectangle())
            .gesture(
                DragGesture(minimumDistance: 0).onEnded { value in
                    onScrub(min(max(value.location.x / width, 0), 0.999))
                }
            )
        }
        .accessibilityElement()
        .accessibilityLabel("Position")
        .accessibilityValue("\(Int(progress * 100)) percent")
        .accessibilityAdjustableAction { direction in
            onScrub(min(max(progress + (direction == .increment ? 0.05 : -0.05), 0), 0.999))
        }
    }
}
