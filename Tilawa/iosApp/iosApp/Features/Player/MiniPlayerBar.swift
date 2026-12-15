import Shared
import SwiftUI

/// Persistent compact player shown above tabs (compact) or at the bottom of the split detail pane (regular).
/// Always reflects observed `PlaybackController` + `NowPlaying` state.
struct MiniPlayerBar: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject private var player: PlaybackController
    var usesSystemGlassContainer: Bool = false

    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent

    init(nowPlaying: NowPlaying, usesSystemGlassContainer: Bool = false) {
        self.nowPlaying = nowPlaying
        self._player = ObservedObject(wrappedValue: nowPlaying.player)
        self.usesSystemGlassContainer = usesSystemGlassContainer
    }

    var body: some View {
        let content = barContent
            .padding(.leading, usesSystemGlassContainer ? 10 : 8)
            .padding(.trailing, 6)
            .frame(minHeight: usesSystemGlassContainer ? 48 : 54)
            .contentShape(Rectangle())

        if usesSystemGlassContainer {
            content
        } else {
            content
                .tilawaGlass(in: Capsule())
        }
    }

    private var barContent: some View {
        HStack(spacing: 4) {
            Button {
                if nowPlaying.errorMessage != nil {
                    TilawaHaptics.impact(.medium)
                    nowPlaying.retry()
                } else if nowPlaying.current != nil {
                    navigator.openNowPlaying()
                } else {
                    navigator.showTab(.reciters)
                }
            } label: {
                HStack(spacing: 10) {
                    SurahTile(chapterId: nowPlaying.current?.chapter.id, size: 34, radius: 9)

                    VStack(alignment: .leading, spacing: 1) {
                        if let item = nowPlaying.current {
                            Text(item.chapter.displayName)
                                .font(.subheadline.weight(.semibold))
                                .foregroundStyle(.primary)
                                .lineLimit(1)

                            if nowPlaying.errorMessage != nil {
                                Text("Couldn’t play · Tap to retry")
                                    .font(.caption)
                                    .foregroundStyle(Theme.danger)
                                    .lineLimit(1)
                            } else if nowPlaying.showsLens {
                                MiniAyahSubtitle(reciter: item.reciter.displayName, clock: player.clock)
                            } else {
                                MiniTimeSubtitle(reciter: item.reciter.displayName, clock: player.clock, duration: player.duration)
                            }
                        } else {
                            Text("No surah selected")
                                .font(.subheadline.weight(.semibold))
                                .foregroundStyle(.primary)
                                .lineLimit(1)
                            Text("Choose a reciter to start listening")
                                .font(.caption)
                                .foregroundStyle(Theme.labelSecondary)
                                .lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .frame(minHeight: 44)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier("mini_player_open")
            .accessibilityHint(
                nowPlaying.errorMessage != nil
                    ? Text("Retry")
                    : (nowPlaying.current != nil ? Text("Open Now Playing") : Text("Choose a reciter to start listening"))
            )

            HStack(spacing: 0) {
                let isLoadingPlayback = (player.isActive && (player.state == .buffering || player.state == .preparing))
                    || (nowPlaying.isLoading && nowPlaying.pendingAutoplay)
                let isActiveIntent = player.isActive || (nowPlaying.isLoading && nowPlaying.pendingAutoplay)
                Button {
                    TilawaHaptics.impact(.light)
                    nowPlaying.togglePlay()
                } label: {
                    Group {
                        if nowPlaying.errorMessage != nil {
                            Image(systemName: "arrow.clockwise")
                                .font(.callout.weight(.semibold))
                                .foregroundStyle(accent)
                        } else if isLoadingPlayback {
                            ProgressView()
                                .controlSize(.small)
                        } else {
                            Image(systemName: player.isPlaying ? "pause.fill" : "play.fill")
                                .font(.body)
                                .foregroundStyle(nowPlaying.canPlay ? .primary : Theme.labelTertiary)
                        }
                    }
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .disabled(!nowPlaying.canPlay && nowPlaying.errorMessage == nil)
                .accessibilityIdentifier("mini_player_play_pause")
                .accessibilityLabel(
                    nowPlaying.errorMessage != nil
                        ? "Retry"
                        : (isActiveIntent ? "Pause" : "Play")
                )
                .accessibilityValue(
                    nowPlaying.errorMessage != nil
                        ? "Error"
                        : (player.isPlaying ? "Playing" : (isLoadingPlayback ? "Loading" : "Paused"))
                )

                Button {
                    TilawaHaptics.impact(.light)
                    nowPlaying.nextSurah()
                } label: {
                    Image(systemName: "forward.fill")
                        .font(.callout)
                        .foregroundStyle(nowPlaying.nextItem != nil ? .primary : Theme.labelTertiary)
                        .frame(minWidth: 44, minHeight: 44)
                        .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .disabled(nowPlaying.nextItem == nil)
                .accessibilityIdentifier("mini_player_next")
                .accessibilityLabel("Next Surah")
            }
            .environment(\.layoutDirection, .leftToRight)
        }
    }
}

private struct MiniAyahSubtitle: View {
    let reciter: String
    @ObservedObject var clock: PlaybackClock

    var body: some View {
        let label = clock.ayah.map { "\(reciter) · \(String(localized: "Āyah \($0)").localizedDigits)" } ?? reciter
        Text(label)
            .font(.caption.monospacedDigit())
            .foregroundStyle(Theme.labelSecondary)
            .lineLimit(1)
    }
}

private struct MiniTimeSubtitle: View {
    let reciter: String
    @ObservedObject var clock: PlaybackClock
    let duration: Double

    var body: some View {
        let timePart = duration > 0
            ? String(localized: "\(clock.elapsed.clockTime) of \(duration.clockTime)").localizedDigits
            : clock.elapsed.clockTime
        Text(verbatim: "\(reciter) · \(timePart)")
            .font(.caption.monospacedDigit())
            .foregroundStyle(Theme.labelSecondary)
            .lineLimit(1)
    }
}
