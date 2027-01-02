import Shared
import SwiftUI

/// Persistent compact player shown above tabs (compact) or at the bottom of the split detail pane (regular).
/// On iPad it is wide: it also seeks, goes to the previous surah, and opens the player at the reader or the queue.
/// Always reflects observed `PlaybackController` + `NowPlaying` state.
struct MiniPlayerBar: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject private var player: PlaybackController
    /// Takes the tab bar accessory's metrics, where the system draws the glass.
    var usesSystemGlassContainer: Bool
    var isWide: Bool
    /// Whether the bar draws its own glass. Off where the system draws it, or where the bar blends into the stage.
    var showsGlass: Bool
    /// Replaces opening Now Playing, for the copy that heads the queue.
    var onOpen: (() -> Void)?
    var openIdentifier: String
    /// Reports the tile's frame in the named space, for the calligraphy that flies from it.
    var tileSpace: String?
    var onTileFrame: ((CGRect) -> Void)?
    var hidesTileGlyph: Bool

    @AppStorage(PlayerPanel.key) private var panel = PlayerPanel.reader
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent

    init(
        nowPlaying: NowPlaying,
        usesSystemGlassContainer: Bool = false,
        isWide: Bool = false,
        showsGlass: Bool? = nil,
        onOpen: (() -> Void)? = nil,
        openIdentifier: String = "mini_player_open",
        tileSpace: String? = nil,
        onTileFrame: ((CGRect) -> Void)? = nil,
        hidesTileGlyph: Bool = false
    ) {
        self.nowPlaying = nowPlaying
        self._player = ObservedObject(wrappedValue: nowPlaying.player)
        self.usesSystemGlassContainer = usesSystemGlassContainer
        self.isWide = isWide
        self.showsGlass = showsGlass ?? !usesSystemGlassContainer
        self.onOpen = onOpen
        self.openIdentifier = openIdentifier
        self.tileSpace = tileSpace
        self.onTileFrame = onTileFrame
        self.hidesTileGlyph = hidesTileGlyph
    }

    var body: some View {
        let content = barContent
            .padding(.leading, usesSystemGlassContainer ? 10 : 8)
            .padding(.trailing, 6)
            .frame(minHeight: usesSystemGlassContainer ? 48 : isWide ? 68 : 54)
            .contentShape(Rectangle())

        if showsGlass {
            content
                .background(Self.underlay(isWide: isWide), in: Capsule())
                .tilawaGlass(in: Capsule())
        } else {
            content
        }
    }

    /// The wide bar spans the whole list, so less of it shows through the glass.
    static func underlay(isWide: Bool) -> Color { Theme.background.opacity(isWide ? 0.72 : 0) }

    /// The wide bar's extra controls need a surah.
    private var showsWideControls: Bool { isWide && nowPlaying.current != nil }

    /// With surahs saved, a surah the network couldn't reach opens the player, where the choices are.
    private var retriesOnTap: Bool { nowPlaying.errorMessage != nil && (nowPlaying.offlineStop?.saved ?? 0) == 0 }

    @ViewBuilder private var barContent: some View {
        if showsWideControls {
            // Beside an open sidebar in portrait there is no room to seek.
            ViewThatFits(in: .horizontal) {
                row(seeks: true)
                row(seeks: false)
            }
        } else {
            row(seeks: false)
        }
    }

    private func row(seeks: Bool) -> some View {
        HStack(spacing: 4) {
            Button {
                if retriesOnTap {
                    TilawaHaptics.impact(.medium)
                    nowPlaying.retry()
                } else if let onOpen {
                    onOpen()
                } else if nowPlaying.current != nil {
                    navigator.openNowPlaying()
                } else {
                    navigator.showTab(.reciters)
                }
            } label: {
                HStack(spacing: 10) {
                    SurahTile(chapterId: nowPlaying.current?.chapter.id, size: isWide ? 46 : 34, radius: isWide ? 12 : 17, showsGlyph: !hidesTileGlyph)
                        .onGeometryChange(for: CGRect.self) { proxy in
                            tileSpace.map { proxy.frame(in: .named($0)) } ?? .zero
                        } action: { frame in
                            onTileFrame?(frame)
                        }

                    VStack(alignment: .leading, spacing: 1) {
                        if let item = nowPlaying.current {
                            Text(item.chapter.displayName)
                                .font(.subheadline.weight(.semibold))
                                .foregroundStyle(.primary)
                                .lineLimit(1)

                            if let stop = nowPlaying.offlineStop, stop.saved > 0 {
                                Text(stop.isOffline ? "You’re offline." : "Could not connect.")
                                    .font(.caption)
                                    .foregroundStyle(Theme.danger)
                                    .lineLimit(1)
                            } else if nowPlaying.errorMessage != nil {
                                Text("Couldn’t play · Tap to retry")
                                    .font(.caption)
                                    .foregroundStyle(Theme.danger)
                                    .lineLimit(1)
                            } else if nowPlaying.showsLens {
                                MiniAyahSubtitle(reciter: item.reciter.displayName, clock: player.clock)
                            } else if seeks {
                                // The times are beside the seek bar.
                                Text(item.reciter.displayName)
                                    .font(.caption)
                                    .foregroundStyle(Theme.labelSecondary)
                                    .lineLimit(1)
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
                    .frame(minWidth: seeks ? 130 : nil, idealWidth: seeks ? 130 : nil, maxWidth: seeks ? 230 : .infinity, alignment: .leading)
                }
                .padding(.leading, isWide ? 8 : 0)
                .frame(minHeight: 44)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier(openIdentifier)
            .accessibilityHint(
                retriesOnTap
                    ? Text("Retry")
                    : (nowPlaying.current != nil ? Text("Open Now Playing") : Text("Choose a reciter to start listening"))
            )

            HStack(spacing: 0) {
                let isLoadingPlayback = (player.isActive && (player.state == .buffering || player.state == .preparing))
                    || (nowPlaying.isLoading && nowPlaying.pendingAutoplay)
                let isActiveIntent = player.isActive || (nowPlaying.isLoading && nowPlaying.pendingAutoplay)
                if showsWideControls {
                    Button {
                        TilawaHaptics.impact(.light)
                        nowPlaying.previousSurah()
                    } label: {
                        Image(systemName: "backward.end.fill")
                            .font(.callout)
                            .foregroundStyle(.primary)
                            .frame(minWidth: 44, minHeight: 44)
                            .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("mini_player_previous")
                    .accessibilityLabel("Previous Surah")
                }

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
                    Image(systemName: isWide ? "forward.end.fill" : "forward.fill")
                        .font(.callout)
                        .foregroundStyle(nowPlaying.nextItem != nil ? .primary : Theme.labelTertiary)
                        .frame(minWidth: 44, minHeight: 44)
                        .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .disabled(nowPlaying.nextItem == nil)
                .accessibilityIdentifier("mini_player_next")
                .accessibilityLabel("Next Surah")

                if seeks, let item = nowPlaying.current {
                    NowPlayingScrubber(
                        clock: player.clock,
                        duration: player.duration,
                        versesCount: item.chapter.versesCount,
                        isInline: true,
                        seek: nowPlaying.seek(to:)
                    )
                    .id(nowPlaying.currentID)
                    .padding(.horizontal, 14)
                    .frame(minWidth: 210, idealWidth: 210, maxWidth: .infinity)
                }
            }
            .environment(\.layoutDirection, .leftToRight)

            if showsWideControls {
                panelButton(.reader, label: "Show Reader") {
                    // `.primary` stays dimmed on the glass after the text loads.
                    ReaderIcon().foregroundStyle(nowPlaying.reader == nil ? Theme.labelTertiary : Color(uiColor: .label))
                }
                .disabled(nowPlaying.reader == nil)
                panelButton(.queue, label: "Queue") { Image(systemName: "list.bullet").font(.body.weight(.medium)) }
                    .padding(.trailing, 8)
            }
        }
    }

    /// Opens Now Playing with this panel beside the controls.
    private func panelButton(_ target: PlayerPanel, label: LocalizedStringKey, @ViewBuilder icon: () -> some View) -> some View {
        Button {
            panel = target
            navigator.openNowPlaying()
        } label: {
            icon()
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("mini_player_\(target.rawValue)")
        .accessibilityLabel(label)
    }
}

/// The resting mini player. It reports where it sits so Now Playing can slide out of it, hides while Now
/// Playing is out, and a vertical drag on it pulls Now Playing up under the finger.
struct MiniPlayerDock: View {
    @ObservedObject var sheet: PlayerSheetModel
    /// Observed so the swipe turns on once a restored session loads after launch.
    @ObservedObject var nowPlaying: NowPlaying
    var usesSystemGlassContainer = false
    var isWide = false

    @EnvironmentObject private var router: AppRouter

    var body: some View {
        let pullsPlayer = nowPlaying.current != nil && nowPlaying.errorMessage == nil
        MiniPlayerBar(nowPlaying: nowPlaying, usesSystemGlassContainer: usesSystemGlassContainer, isWide: isWide)
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .global) } action: { frame in
                sheet.miniFrame = frame
                sheet.miniUsesSystemGlass = usesSystemGlassContainer
                sheet.miniIsWide = isWide
            }
            .opacity(sheet.hidesDock ? 0 : 1)
            .highPriorityGesture(sheet.dragGesture(router: router), including: pullsPlayer && !isWide ? .all : .subviews)
            // Over the wide bar's own seek bar a priority drag would take every seek.
            .simultaneousGesture(sheet.dragGesture(router: router), including: pullsPlayer && isWide ? .all : .subviews)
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
