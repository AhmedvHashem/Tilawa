import Shared
import SwiftUI

/// What a tablet's player shows beside its controls.
enum PlayerPanel: String {
    case none, reader, queue
    static let key = "player.panel"
}

/// Now Playing on iPad. The reader or the queue stays open beside the controls in landscape and above them in
/// portrait, instead of covering them as on a phone. With neither open, the player stands alone.
extension NowPlayingContent {
    private var isWide: Bool { safeSize.width > safeSize.height && safeSize.width >= 840 }
    private static var closeButtonHeight: CGFloat { 52 }
    private var isPanelOpen: Bool { tabletPanel != .none }
    /// Portrait gives the panel the calligraphy's space, and the calligraphy becomes a tile by the surah name.
    private var showsTile: Bool { isPanelOpen && !isWide }

    var tabletGlow: UnitPoint {
        if !isPanelOpen { return UnitPoint(x: 0.5, y: 0.3) }
        // Right-to-left mirrors it with the controls.
        return isWide ? UnitPoint(x: 0.19, y: 0.34) : UnitPoint(x: 0.5, y: 0.86)
    }

    func tabletStage(item: QueueItem, stageAccent: Color, sheetAlpha: CGFloat) -> some View {
        let e = sheet.expansion
        // While the two swap, the incoming one isn't measured yet and the calligraphy waits where it is.
        let heroFrame = showsTile
            ? heroFrames[.tabletTile] ?? heroFrames[.tabletHero]
            : heroFrames[.tabletHero] ?? heroFrames[.tabletTile]

        return ZStack(alignment: .top) {
            TabletPlayerLayout(isWide: isWide) {
                controls(item: item, stageAccent: stageAccent)
                if isPanelOpen {
                    pane.transition(.move(edge: isWide ? .trailing : .top).combined(with: .opacity))
                }
            }
            .foregroundStyle(.white)
            .opacity(sheetAlpha)

            closeButton
                .opacity(sheetAlpha)

            miniPlayer(isHeader: false, hidesTileGlyph: heroFrame != nil)
                .opacity(Self.unit((1 - e) / 0.4))
                .allowsHitTesting(false)
                .accessibilityHidden(true)

            flyingArt(chapter: item.chapter, from: heroFrame, progress: 1 - e)
        }
        .coordinateSpace(.named(Self.stageSpace))
        .animation(panelAnimation, value: tabletPanel)
    }

    var panelAnimation: Animation? { reduceMotion ? nil : .snappy(duration: 0.4) }

    private func toggle(_ panel: PlayerPanel) {
        tabletPanel = tabletPanel == panel ? .none : panel
    }

    // MARK: - Controls

    private func controls(item: QueueItem, stageAccent: Color) -> some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: 0) {
                if !showsTile {
                    Spacer(minLength: 0)
                    hero(chapter: item.chapter)
                    Spacer(minLength: 0)
                }

                VStack(spacing: 0) {
                    HStack(spacing: 14) {
                        if showsTile { tile(chapter: item.chapter) }
                        metadataHeader(item: item)
                    }

                    scrubber(item: item)
                        .padding(.top, 4)

                    if let message = nowPlaying.errorMessage {
                        errorBanner(message: message)
                            .padding(.top, 12)
                    }

                    transportControls(item: item, stageAccent: stageAccent, compact: false)
                        .padding(.top, 14)

                    if nowPlaying.showsLens {
                        ayahLens(item: item)
                            .padding(.top, 10)
                    }
                }
                .frame(maxWidth: isWide ? 520 : 640)
                .padding(.leading, isWide && isPanelOpen ? 40 : 28)
                .padding(.trailing, isWide && isPanelOpen ? 34 : 28)

                bottomUtilityBar(item: item, panel: tabletPanel, toggle: toggle)
                    .padding(.horizontal, 44)
                    .padding(.top, 14)
                    .padding(.bottom, 22)
            }
            .padding(.top, showsTile ? 18 : 0)
            .frame(minHeight: showsTile ? nil : safeSize.height - Self.closeButtonHeight)
        }
        .scrollBounceBehavior(.basedOnSize)
        // Simultaneous, because a plain parent gesture only receives the drag once the finger lifts.
        .simultaneousGesture(sheet.dragGesture(router: router))
        // Below the close button, not behind it: a scroll view there takes its taps.
        .padding(.top, showsTile ? 0 : Self.closeButtonHeight)
    }

    /// Reserves the calligraphy's place, which `flyingArt` draws.
    private func hero(chapter: Chapter) -> some View {
        let size = isWide
            ? (isPanelOpen ? CGSize(width: 300, height: 230) : CGSize(width: 460, height: 320))
            : CGSize(width: 480, height: 420)
        return heroArt(chapter: chapter)
            .frame(maxWidth: size.width, minHeight: 110, maxHeight: size.height)
            .opacity(heroFrames[.tabletHero] == nil || tileFrame == .zero ? 1 : 0)
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(Self.stageSpace)) } action: { place(.tabletHero, at: $0) }
            .padding(.horizontal, 24)
            .accessibilityHidden(true)
    }

    private func tile(chapter: Chapter) -> some View {
        SurahTile(chapterId: chapter.id, size: 52, radius: 14, showsGlyph: heroFrames[.tabletTile] == nil || tileFrame == .zero)
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(Self.stageSpace)) } action: { place(.tabletTile, at: $0) }
            .transition(.opacity)
    }

    /// The calligraphy moves with its place as a panel opens, and stays on it while the controls scroll.
    private func place(_ place: HeroPlace, at frame: CGRect) {
        let resizes = heroFrames[place]?.size != frame.size
        withAnimation(resizes && sheet.expansion == 1 ? panelAnimation : nil) { heroFrames[place] = frame }
    }

    private var closeButton: some View {
        Button(action: collapse) {
            Image(systemName: "chevron.down")
                .font(.body.weight(.semibold))
                .foregroundStyle(.white)
                .frame(width: 44, height: 44)
                .background(Color.white.opacity(0.12), in: Circle())
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Dismiss Now Playing")
        .clearsWindowControls()
        .padding(.leading, 20)
        .padding(.top, 8)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    // MARK: - Panel

    private var pane: some View {
        let shape = RoundedRectangle(cornerRadius: 30, style: .continuous)
        return ZStack {
            if tabletPanel == .queue {
                VStack(spacing: 0) {
                    Text(verbatim: nowPlaying.queueName)
                        .font(.headline)
                        .lineLimit(1)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 40)
                        .padding(.top, 24)
                        .padding(.bottom, 8)
                        .accessibilityAddTraits(.isHeader)
                    QueueList()
                }
                .transition(.opacity)
            } else {
                ReaderView(explainsGaps: true)
                    .overlay(alignment: .topTrailing) {
                        if nowPlaying.reader != nil {
                            ReaderTextMenu()
                                .background(Theme.stageTop.opacity(0.9), in: Circle())
                                .padding(10)
                        }
                    }
                    .transition(.opacity)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(Theme.stageTop, in: shape)
        .clipShape(shape)
        .overlay(shape.strokeBorder(Color.white.opacity(0.1), lineWidth: 0.5))
        .accessibilityElement(children: .contain)
    }
}

private extension View {
    /// Moves past the close, minimize and resize buttons iPadOS puts in a window's top corner.
    @ViewBuilder func clearsWindowControls() -> some View {
        if #available(iOS 26.0, *) { containerCornerOffset(.leading) } else { self }
    }
}

/// Places the controls and, when open, the panel: beside them when wide, above them otherwise. One layout for
/// both, so turning the iPad keeps the panel's scroll position.
private struct TabletPlayerLayout: Layout {
    let isWide: Bool

    private static let columnWidth: CGFloat = 474
    private static let margin: CGFloat = 14
    /// Clears the close button above the panel in portrait.
    private static let paneTop: CGFloat = 62
    private static let paneMinHeight: CGFloat = 160

    func sizeThatFits(proposal: ProposedViewSize, subviews _: Subviews, cache _: inout ()) -> CGSize {
        proposal.replacingUnspecifiedDimensions()
    }

    func placeSubviews(in bounds: CGRect, proposal _: ProposedViewSize, subviews: Subviews, cache _: inout ()) {
        guard let controls = subviews.first else { return }
        guard subviews.count > 1 else {
            controls.place(at: bounds.origin, proposal: ProposedViewSize(bounds.size))
            return
        }
        let controlsFrame: CGRect, paneFrame: CGRect
        if isWide {
            controlsFrame = CGRect(x: bounds.minX, y: bounds.minY, width: Self.columnWidth, height: bounds.height)
            paneFrame = CGRect(
                x: controlsFrame.maxX, y: bounds.minY + 10,
                width: bounds.width - Self.columnWidth - Self.margin, height: bounds.height - 20
            )
        } else {
            let ideal = controls.sizeThatFits(ProposedViewSize(width: bounds.width, height: nil)).height
            let height = min(ideal, max(bounds.height - Self.paneTop - Self.paneMinHeight, 0))
            controlsFrame = CGRect(x: bounds.minX, y: bounds.maxY - height, width: bounds.width, height: height)
            paneFrame = CGRect(
                x: bounds.minX + Self.margin, y: bounds.minY + Self.paneTop,
                width: bounds.width - 2 * Self.margin, height: bounds.height - height - Self.paneTop
            )
        }
        controls.place(at: controlsFrame.origin, proposal: ProposedViewSize(controlsFrame.size))
        subviews[1].place(at: paneFrame.origin, proposal: ProposedViewSize(paneFrame.size))
    }
}
