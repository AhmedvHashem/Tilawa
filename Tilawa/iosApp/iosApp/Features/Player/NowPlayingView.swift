import AVKit
import Shared
import SwiftUI

/// Drives Now Playing as a sheet that slides out of the mini player.
@MainActor
final class PlayerSheetModel: ObservableObject {
    /// 0 rests on the mini player, 1 shows Now Playing.
    @Published var expansion: CGFloat = 0
    /// Now Playing stays mounted until it settles back on the mini player.
    @Published private(set) var isMounted = false
    /// Hides the resting mini player while the container carries its copy. It returns just before the copy
    /// goes, so the hand-back never shows an empty slot.
    @Published private(set) var hidesDock = false
    /// True only while Now Playing rests over the whole screen, so the app beneath can take its dark look.
    @Published private(set) var coversScreen = false
    /// Where the resting mini player sits, in global coordinates.
    @Published var miniFrame: CGRect = .zero
    var miniUsesSystemGlass = false
    /// How far the sheet travels between the mini player and the top of the screen.
    private(set) var travel: CGFloat = 600
    private var reduceMotion = false
    /// Decided on a drag's first move: only a mostly vertical drag moves the sheet.
    private var isTracking: Bool?
    /// The screen's own corner radius, for the sheet's top corners. Read once, outside a view update,
    /// because the probe makes UIKit lay out.
    private(set) var screenCorner: CGFloat?
    private var didReadScreenCorner = false

    /// Resolves UIKit's container-concentric corners (iOS 26 and later) on a full-window view.
    private func readScreenCorner() {
        guard !didReadScreenCorner else { return }
        didReadScreenCorner = true
        guard #available(iOS 26.0, *),
              let window = UIApplication.shared.connectedScenes
                .compactMap({ $0 as? UIWindowScene })
                .flatMap(\.windows)
                .first(where: \.isKeyWindow)
        else { return }
        let probe = UIView(frame: window.bounds)
        probe.cornerConfiguration = .corners(radius: .containerConcentric())
        window.addSubview(probe)
        probe.layoutIfNeeded()
        let radius = probe.effectiveRadius(corner: .topLeft)
        probe.removeFromSuperview()
        screenCorner = radius > 0 ? radius : nil
    }

    func update(travel: CGFloat, reduceMotion: Bool) {
        self.travel = travel
        self.reduceMotion = reduceMotion
    }

    func settle(open: Bool) {
        readScreenCorner()
        mount()
        if !open, coversScreen { coversScreen = false }
        withAnimation(reduceMotion ? nil : .snappy(duration: 0.42)) {
            expansion = open ? 1 : 0
        } completion: { [weak self] in
            guard let self else { return }
            if open, expansion == 1 {
                coversScreen = true
            } else if !open, expansion == 0 {
                hidesDock = false
                Task { @MainActor [weak self] in
                    try? await Task.sleep(for: .milliseconds(150))
                    guard let self, !hidesDock, expansion == 0 else { return }
                    isMounted = false
                }
            }
        }
    }

    private func mount() {
        if !isMounted { isMounted = true }
        if !hidesDock { hidesDock = true }
    }

    /// Tracks the finger from the mini player up, or from Now Playing down, and settles on release.
    func dragGesture(router: AppRouter) -> some Gesture {
        DragGesture(minimumDistance: 10, coordinateSpace: .global)
            .onChanged { [self] value in
                if isTracking == nil {
                    isTracking = abs(value.translation.height) >= abs(value.translation.width)
                }
                guard isTracking == true else { return }
                readScreenCorner()
                mount()
                if coversScreen { coversScreen = false }
                let base: CGFloat = router.showsNowPlaying ? 1 : 0
                expansion = min(max(base - value.translation.height / travel, 0), 1)
            }
            .onEnded { [self] value in
                defer { isTracking = nil }
                guard isTracking == true else { return }
                let wasOpen = router.showsNowPlaying
                let projected = (wasOpen ? 1 : 0) - value.predictedEndTranslation.height / travel
                let open = wasOpen ? projected > 0.75 : projected > 0.3
                // A change of route settles the sheet through RootView; staying put settles it here.
                if open == wasOpen { settle(open: open) } else { router.showsNowPlaying = open }
            }
    }
}

/// Hosts Now Playing over the whole app while it is out, and measures how far it travels.
struct NowPlayingView: View {
    @ObservedObject var sheet: PlayerSheetModel
    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        GeometryReader { proxy in
            let safe = proxy.frame(in: .global)
            let travel = sheet.miniFrame.height > 0
                ? max(sheet.miniFrame.minY - safe.minY, 1)
                : proxy.size.height * 0.8
            let _ = sheet.update(travel: travel, reduceMotion: reduceMotion)
            if sheet.isMounted {
                NowPlayingContent(
                    nowPlaying: nowPlaying,
                    player: nowPlaying.player,
                    sheet: sheet,
                    safeOrigin: safe.origin,
                    safeSize: proxy.size,
                    insets: proxy.safeAreaInsets,
                    travel: travel
                )
            }
        }
    }
}

/// Now Playing as a container that grows out of the mini player's own glass to fill the screen, carrying the
/// mini player inside its top edge. In player mode the mini player fades out at the top; it returns there,
/// blended into the stage, as the header of the queue or the reader. The calligraphy is the one shared
/// element: it flies from the mini player's tile to the hero, and back to the tile as a panel opens.
private struct NowPlayingContent: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject var player: PlaybackController
    @ObservedObject var sheet: PlayerSheetModel
    /// The safe area's origin in global space, where the sheet's stage starts.
    let safeOrigin: CGPoint
    let safeSize: CGSize
    let insets: EdgeInsets
    let travel: CGFloat

    /// The queue is a panel inside the stage. Swiping its handle up tracks the finger: the panel rises,
    /// the calligraphy flies into the mini player's tile, and the surah name and controls lift and fade.
    @State private var queueOpen = false
    /// The reader is a second panel, which rises over the queue's from below the screen. Only one is open at a
    /// time.
    @State private var readerOpen = false
    private var panelOpen: Bool { queueOpen || readerOpen }
    @GestureState(resetTransaction: Transaction(animation: .snappy(duration: 0.35))) private var queueDrag: CGFloat = 0
    /// Keyed by layout: during rotation the outgoing hero can report after the incoming one.
    @State private var heroFrames: [Bool: CGRect] = [:]
    @State private var tileFrame: CGRect = .zero
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private static let stageSpace = "nowPlayingStage"
    /// How much of the collapsed queue shows above the home indicator.
    private static let peekHeight: CGFloat = 46
    private static func unit(_ x: CGFloat) -> CGFloat { min(max(x, 0), 1) }

    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var router: AppRouter
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.verticalSizeClass) private var verticalSizeClass

    var body: some View {
        let stageAccent = accentChoice.darkStageColor
        let isCompactHeight = verticalSizeClass == .compact
        let e = sheet.expansion
        // The stage shows only once the container has grown a little past the mini player, and on the way
        // back it is gone before the container shrinks into the mini player.
        let sheetAlpha = Self.unit((e - 0.1) / 0.25)
        let container = containerFrame(expansion: e)
        let restRadius = container.rest.height / 2
        let radius = restRadius + ((sheet.screenCorner ?? 0) - restRadius) * container.spread
        let shape = PositionedRoundedRectangle(rect: container.now, radius: radius)

        ZStack(alignment: .topLeading) {
            // The mini player's own glass, which the stage covers as it fades in.
            if sheetAlpha < 1 {
                Color.clear
                    .tilawaGlass(in: shape)
                    .environment(\.colorScheme, appColorScheme)
            }
            NowPlayingStageBackground()
                .opacity(sheetAlpha)

            Group {
            if let item = nowPlaying.current {
                stage(item: item, stageAccent: stageAccent, isCompactHeight: isCompactHeight, sheetAlpha: sheetAlpha)
            } else {
                VStack(spacing: 0) {
                    grabber(compact: isCompactHeight)
                    Spacer()
                    StateMessage(symbol: "music.note", title: "No surah selected", message: "Choose a reciter to start listening")
                    Spacer()
                }
                .foregroundStyle(.white)
                .opacity(sheetAlpha)
            }
            }
            .offset(y: (1 - e) * travel)
        }
        .clipShape(shape)
        .environment(\.colorScheme, .dark)
        .accessibilityAction(.escape) {
            if panelOpen { closePanel() } else { collapse() }
        }
        .onChange(of: nowPlaying.errorMessage) { _, message in
            if let message, !message.isEmpty {
                AccessibilityNotification.Announcement(message).post()
            }
        }
    }

    private func collapse() {
        router.showsNowPlaying = false
    }

    /// The container at rest (the mini player's frame) and at this expansion, between that and the whole screen,
    /// in the safe area's coordinates. Its top follows the finger; its sides and bottom spread to the screen's
    /// edges within the first third, so it covers the tab bar early and holds the mini player inside it.
    private func containerFrame(expansion e: CGFloat) -> (rest: CGRect, now: CGRect, spread: CGFloat) {
        let mini = sheet.miniFrame
        let rest = mini.width > 0
            ? CGRect(x: mini.minX - safeOrigin.x, y: travel, width: mini.width, height: mini.height)
            : CGRect(x: 0, y: travel, width: safeSize.width, height: 48)
        let screen = CGRect(
            x: -insets.leading, y: -insets.top,
            width: safeSize.width + insets.leading + insets.trailing,
            height: safeSize.height + insets.top + insets.bottom
        )
        let spread = Self.unit(e / 0.35)
        let top = rest.minY + (screen.minY - rest.minY) * e
        let bottom = rest.maxY + (screen.maxY - rest.maxY) * spread
        let now = CGRect(
            x: rest.minX + (screen.minX - rest.minX) * spread,
            y: top,
            width: rest.width + (screen.width - rest.width) * spread,
            height: bottom - top
        )
        return (rest, now, spread)
    }

    /// Layers the player, the two panels and the mini player by two progress values: the sheet's expansion,
    /// and the open panel's (0 is the player, 1 the open queue or reader). Dragging sets them continuously;
    /// release settles.
    private func stage(item: QueueItem, stageAccent: Color, isCompactHeight: Bool, sheetAlpha: CGFloat) -> some View {
        GeometryReader { proxy in
            let barHeight = max(sheet.miniFrame.height, 48)
            let headerHeight = barHeight + 8
            let collapsedTop = proxy.size.height - (isCompactHeight ? 0 : Self.peekHeight)
            let queueTravel = max(collapsedTop - headerHeight, 1)
            let p = min(max((panelOpen ? 1 : 0) - queueDrag / queueTravel, 0), 1)
            // The drag moves the reader while it is open, and the queue otherwise.
            let (queueProgress, readerProgress) = readerOpen ? (0, p) : (p, 0)
            let e = sheet.expansion
            // Where the calligraphy is: 0 in the hero, 1 in the mini player's tile.
            let art = 1 - e * (1 - p)
            let barAlpha = max(Self.unit((1 - e) / 0.4), Self.unit((p - 0.55) / 0.45))

            ZStack(alignment: .top) {
                VStack(spacing: 0) {
                    Color.clear.frame(height: Self.grabberHeight(compact: isCompactHeight))
                    if isCompactHeight {
                        compactLandscapeBody(item: item, stageAccent: stageAccent)
                    } else {
                        portraitBody(item: item, stageAccent: stageAccent)
                            .padding(.bottom, Self.peekHeight)
                    }
                }
                .foregroundStyle(.white)
                .offset(y: -140 * p)
                .opacity(Self.unit(1 - 1.8 * p) * sheetAlpha)
                .allowsHitTesting(p == 0)
                .accessibilityHidden(p > 0.5)
                // Simultaneous, because a plain parent gesture only receives the drag once the finger lifts.
                .simultaneousGesture(sheet.dragGesture(router: router))

                grabber(compact: isCompactHeight)
                    .opacity(Self.unit(1 - 1.6 * p) * sheetAlpha)
                    .allowsHitTesting(p == 0)
                    .accessibilityHidden(p > 0.5)

                queuePanel(height: proxy.size.height - headerHeight, progress: queueProgress)
                    .foregroundStyle(.white)
                    .offset(y: collapsedTop + (headerHeight - collapsedTop) * queueProgress)
                    .opacity((isCompactHeight && queueProgress == 0 ? 0 : 1) * sheetAlpha)

                // Closed, it rests wholly below the screen, past the home indicator.
                let readerRest = proxy.size.height + insets.bottom
                readerPanel(height: proxy.size.height - headerHeight)
                    .foregroundStyle(.white)
                    .offset(y: readerRest + (headerHeight - readerRest) * readerProgress)
                    .opacity(sheetAlpha)

                miniPlayer(isHeader: p > 0, isCompactHeight: isCompactHeight)
                    .opacity(barAlpha)
                    .allowsHitTesting(barAlpha > 0.01)
                    .accessibilityHidden(!panelOpen)

                flyingArt(chapter: item.chapter, isCompactHeight: isCompactHeight, progress: art)
            }
            .coordinateSpace(.named(Self.stageSpace))
        }
    }

    private func portraitBody(item: QueueItem, stageAccent: Color) -> some View {
        GeometryReader { proxy in
            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 0) {
                    Spacer(minLength: 8)
                    calligraphyHero(chapter: item.chapter, isCompactHeight: false)
                    Spacer(minLength: 8)

                    metadataHeader(item: item)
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

                    transportControls(item: item, stageAccent: stageAccent, compact: false)
                        .padding(.horizontal, 28)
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
            .scrollBounceBehavior(.basedOnSize)
        }
    }

    private func compactLandscapeBody(item: QueueItem, stageAccent: Color) -> some View {
        HStack(alignment: .center, spacing: 20) {
            calligraphyHero(chapter: item.chapter, isCompactHeight: true)
                .frame(maxWidth: 260, maxHeight: .infinity)
                .padding(.leading, 16)

            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 10) {
                    metadataHeader(item: item)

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

                    transportControls(item: item, stageAccent: stageAccent, compact: true)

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

    private func toggleQueue() {
        withAnimation(reduceMotion ? nil : .snappy(duration: 0.4)) {
            queueOpen.toggle()
            readerOpen = false
        }
    }

    private func toggleReader() {
        withAnimation(reduceMotion ? nil : .snappy(duration: 0.4)) {
            readerOpen.toggle()
            queueOpen = false
        }
    }

    private func closePanel() {
        if readerOpen { toggleReader() } else { toggleQueue() }
    }

    /// Tracks a vertical drag in global space (the panel moves under the finger) and settles on release,
    /// honoring a flick past 120 pt either way.
    private var queueDragGesture: some Gesture {
        DragGesture(minimumDistance: 8, coordinateSpace: .global)
            .updating($queueDrag) { value, state, _ in
                state = value.translation.height
            }
            .onEnded { value in
                let flick = value.predictedEndTranslation.height
                // The reader opens from its button alone, so a drag only closes it.
                if readerOpen {
                    if flick >= 120 { toggleReader() }
                    return
                }
                let open = queueOpen ? flick < 120 : flick < -120
                if open != queueOpen {
                    withAnimation(.snappy(duration: 0.35)) { queueOpen = open }
                }
            }
    }

    /// The mini player itself, where it rests over the tabs. It rides the sheet's top edge and, over a panel,
    /// sheds its glass to blend into the stage as the header. Tapping it there returns to the player.
    private func miniPlayer(isHeader: Bool, isCompactHeight: Bool) -> some View {
        MiniPlayerBar(
            nowPlaying: nowPlaying,
            usesSystemGlassContainer: sheet.miniUsesSystemGlass,
            // The container draws the glass, so the mini player sits inside it rather than on top of it.
            showsGlass: false,
            onOpen: { if panelOpen { closePanel() } else { router.showsNowPlaying = true } },
            openIdentifier: "now_playing_queue_header",
            tileSpace: Self.stageSpace,
            onTileFrame: { tileFrame = $0 },
            hidesTileGlyph: heroFrames[isCompactHeight] != nil
        )
        .environment(\.layoutDirection, layoutDirection)
        // Over a panel it sits on the dark stage; elsewhere it keeps the app's look, like the one it covers.
        .environment(\.colorScheme, isHeader ? .dark : appColorScheme)
        .frame(width: sheet.miniFrame.width, height: sheet.miniFrame.height)
        .frame(maxWidth: .infinity)
        .offset(x: sheet.miniFrame.midX - safeOrigin.x - safeSize.width / 2)
        .environment(\.layoutDirection, .leftToRight)
        .highPriorityGesture(queueDragGesture, including: panelOpen ? .all : .subviews)
        .highPriorityGesture(sheet.dragGesture(router: router), including: panelOpen ? .subviews : .all)
    }

    @Environment(\.layoutDirection) private var layoutDirection
    @Environment(\.colorScheme) private var appColorScheme

    /// Draws the calligraphy in every state, flying between the hero's measured frame and the mini player's tile.
    @ViewBuilder
    private func flyingArt(chapter: Chapter, isCompactHeight: Bool, progress p: CGFloat) -> some View {
        if let heroFrame = heroFrames[isCompactHeight], tileFrame != .zero {
            // By area, so a wide hero doesn't shrink the calligraphy below the tile's own.
            let tileScale = sqrt((tileFrame.width * tileFrame.height) / (heroFrame.width * heroFrame.height))
            heroArt(chapter: chapter)
                .frame(width: heroFrame.width, height: heroFrame.height)
                .scaleEffect(1 + (tileScale - 1) * p)
                .position(
                    x: heroFrame.midX + (tileFrame.midX - heroFrame.midX) * p,
                    y: heroFrame.midY + (tileFrame.midY - heroFrame.midY) * p
                )
                // The measured frames already include the interface direction.
                .environment(\.layoutDirection, .leftToRight)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
    }

    private func queuePanel(height: CGFloat, progress p: CGFloat) -> some View {
        VStack(spacing: 0) {
            VStack(spacing: 10) {
                Capsule()
                    .fill(Color.white.opacity(0.32))
                    .frame(width: 36, height: 5)
                Text(verbatim: nowPlaying.queueName)
                    .font(.subheadline.weight(.semibold))
                    .lineLimit(1)
                    .padding(.horizontal, 20)
            }
            .padding(.top, 8)
            .frame(maxWidth: .infinity, minHeight: 64, alignment: .top)
            .contentShape(Rectangle())
            .onTapGesture(perform: toggleQueue)
            .gesture(queueDragGesture)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel("Queue")
            .accessibilityValue(Text(verbatim: nowPlaying.queueName))
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { toggleQueue() }
            .accessibilityIdentifier("now_playing_queue_handle")
            .accessibilityHidden(panelOpen)

            QueueList()
                .opacity(Self.unit(p * 5))
                .accessibilityHidden(!queueOpen)
        }
        .frame(height: height, alignment: .top)
        .background(alignment: .top) { panelFill(height: height) }
    }

    /// The reader's panel: a handle that closes it, the text menu over its trailing end, and the text. The text
    /// is mounted only while the panel is open, so it follows the recitation only when it shows.
    private func readerPanel(height: CGFloat) -> some View {
        VStack(spacing: 0) {
            ZStack(alignment: .top) {
                Capsule()
                    .fill(Color.white.opacity(0.32))
                    .frame(width: 36, height: 5)
                    .padding(.top, 8)
                    .frame(maxWidth: .infinity, minHeight: 52, alignment: .top)
                    .contentShape(Rectangle())
                    .onTapGesture(perform: toggleReader)
                    .gesture(queueDragGesture)
                    .accessibilityElement()
                    .accessibilityLabel("Hide Reader")
                    .accessibilityAddTraits(.isButton)
                    .accessibilityAction { toggleReader() }
                ReaderTextMenu()
                    .padding(.horizontal, 8)
                    .frame(maxWidth: .infinity, alignment: .trailing)
            }

            if readerOpen { ReaderView() }
        }
        .frame(height: height, alignment: .top)
        .background(alignment: .top) { panelFill(height: height) }
        .accessibilityHidden(!readerOpen)
    }

    /// A panel's fill, taller than the panel so it runs under the home indicator.
    private func panelFill(height: CGFloat) -> some View {
        let shape = UnevenRoundedRectangle(topLeadingRadius: 22, topTrailingRadius: 22, style: .continuous)
        return shape
            .fill(Theme.stageTop)
            .overlay(shape.stroke(Color.white.opacity(0.08), lineWidth: 0.5))
            .frame(height: height + 120)
    }

    /// Only a recording with verified text has a reader, so the button is disabled for any other.
    private var readerButton: some View {
        Button(action: toggleReader) {
            ReaderIcon()
                .foregroundStyle(Color.white.opacity(nowPlaying.reader == nil ? 0.32 : 0.78))
                .frame(minWidth: 44, minHeight: 44)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .disabled(nowPlaying.reader == nil)
        .accessibilityIdentifier("now_playing_reader_button")
        .accessibilityLabel("Show Reader")
    }

    private var queueButton: some View {
        Button(action: toggleQueue) {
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

    private static func grabberHeight(compact: Bool) -> CGFloat { compact ? 46 : 52 }

    /// The drag indicator at the top of the player. Tapping it collapses Now Playing; dragging it down
    /// slides the sheet back toward the mini player under the finger.
    private func grabber(compact: Bool) -> some View {
        Capsule()
            .fill(Color.white.opacity(0.32))
            .frame(width: 38, height: 5)
            .frame(width: 120, height: 44)
            .contentShape(Rectangle())
            .onTapGesture(perform: collapse)
            .gesture(sheet.dragGesture(router: router))
            .accessibilityElement()
            .accessibilityLabel("Dismiss Now Playing")
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { collapse() }
            .frame(maxWidth: .infinity)
            .padding(.top, Self.grabberHeight(compact: compact) - 44)
    }

    /// Reserves the hero's place and reports its frame; `flyingArt` draws it (falls back to drawing in place until measured).
    private func calligraphyHero(chapter: Chapter, isCompactHeight: Bool) -> some View {
        heroArt(chapter: chapter)
            .frame(
                maxWidth: isCompactHeight ? 240 : 300,
                minHeight: isCompactHeight ? 110 : 160,
                maxHeight: isCompactHeight ? 200 : 260
            )
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(Self.stageSpace)) } action: { heroFrames[isCompactHeight] = $0 }
            .opacity(heroFrames[isCompactHeight] == nil || tileFrame == .zero ? 1 : 0)
            .padding(.horizontal, isCompactHeight ? 8 : 24)
            .accessibilityHidden(true)
    }

    @ViewBuilder
    private func heroArt(chapter: Chapter) -> some View {
        if SurahCalligraphy.glyphPath(for: chapter.id) != nil {
            SurahGlyph(chapterId: chapter.id, widthFill: 0.78, heightFill: 0.62)
                .fill(Theme.goldLeafGradient)
        } else {
            Text(chapter.arabicName)
                .font(.largeTitle.weight(.bold))
                .minimumScaleFactor(0.5)
                .foregroundStyle(Theme.goldLeafInk)
        }
    }

    private func metadataHeader(item: QueueItem) -> some View {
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

        }
    }

    /// Why playback stopped, with Retry. At a surah that isn't saved and couldn't be streamed it
    /// also says how much of the queue is saved, and offers to skip it or carry on with those.
    private func errorBanner(message: String) -> some View {
        let stop = nowPlaying.offlineStop
        return VStack(alignment: .trailing, spacing: 0) {
            HStack(spacing: 10) {
                Image(systemName: stop == nil ? "exclamationmark.triangle" : "wifi.slash")
                    .font(.body.weight(.medium))
                Text(verbatim: stop.map(Self.words) ?? message)
                    .font(.footnote)
                    .frame(maxWidth: .infinity, alignment: .leading)
                if stop == nil { bannerButton("Retry", action: nowPlaying.retry) }
            }
            if let stop {
                HStack(spacing: 8) {
                    bannerButton("Retry", action: nowPlaying.retry)
                    if nowPlaying.nextItem != nil { bannerButton("Skip", action: nowPlaying.nextSurah) }
                    if stop.saved > 0 { bannerButton("Play Downloaded", action: nowPlaying.playDownloaded) }
                }
            }
        }
        .accessibilityElement(children: .contain)
        .foregroundStyle(Color(hex: 0xFFB0AA))
        .padding(.vertical, 4)
        .padding(.leading, 14)
        .padding(.trailing, 6)
        .background(Color(hex: 0xFF6961).opacity(0.18), in: RoundedRectangle(cornerRadius: 16, style: .continuous))
    }

    private static func words(_ stop: NowPlaying.OfflineStop) -> String {
        [
            String(localized: "\(stop.title) isn’t downloaded"),
            (stop.isOffline ? String(localized: "You’re offline.") : String(localized: "Could not connect.")) + " "
                + String(localized: "\(stop.saved) of \(stop.total) surahs in this queue are saved on this device.").localizedDigits,
        ].joined(separator: " · ")
    }

    private func bannerButton(_ title: LocalizedStringKey, action: @escaping () -> Void) -> some View {
        Button {
            TilawaHaptics.impact(.medium)
            action()
        } label: {
            Text(title)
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

    /// Repeat by Previous and the star by Next flank the transport, in secondary weight.
    private func transportControls(item: QueueItem, stageAccent: Color, compact: Bool) -> some View {
        let playSize: CGFloat = compact ? 58 : 72
        let isFav = userLibrary.isFavorite(item.recording)
        return HStack(spacing: 0) {
            Button {
                TilawaHaptics.impact(.light)
                nowPlaying.repeatsSurah.toggle()
            } label: {
                Image(systemName: "repeat.1")
                    .font(compact ? .body : .title3)
                    .foregroundStyle(nowPlaying.repeatsSurah ? stageAccent : Theme.stageSecondaryLabel)
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Repeat Surah")
            .accessibilityAddTraits(nowPlaying.repeatsSurah ? .isSelected : [])

            Spacer(minLength: 8)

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

            Spacer(minLength: 8)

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

            Spacer(minLength: 8)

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

            Spacer(minLength: 8)

            Button {
                TilawaHaptics.impact(.light)
                userLibrary.toggleFavorite(item.recording)
            } label: {
                Image(systemName: isFav ? "star.fill" : "star")
                    .font(compact ? .body : .title3)
                    .foregroundStyle(isFav ? stageAccent : Theme.stageSecondaryLabel)
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel(isFav ? "Remove from Favorites" : "Add to Favorites")
        }
        .frame(maxWidth: compact ? 340 : 420)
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
                Image(systemName: "ellipsis")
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

            readerButton

            Spacer()

            queueButton
        }
        .contentShape(Rectangle())
        .simultaneousGesture(queueDragGesture)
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

/// A rounded rectangle at a fixed place in its view's coordinates, for clipping a view to a container that
/// moves inside it.
private struct PositionedRoundedRectangle: InsettableShape {
    var rect: CGRect
    var radius: CGFloat
    var inset: CGFloat = 0

    func path(in _: CGRect) -> Path {
        let r = rect.insetBy(dx: inset, dy: inset)
        return RoundedRectangle(cornerRadius: max(radius - inset, 0), style: .continuous).path(in: r)
    }

    func inset(by amount: CGFloat) -> Self {
        var copy = self
        copy.inset += amount
        return copy
    }
}
