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
    var miniIsWide = false
    /// How far the sheet travels between the mini player and the top of the screen.
    private(set) var travel: CGFloat = 600
    private var reduceMotion = false
    static let dragThreshold: CGFloat = 10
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
        DragGesture(minimumDistance: Self.dragThreshold, coordinateSpace: .global)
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
struct NowPlayingContent: View {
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
    /// What a tablet shows beside the controls. It stays from one opening to the next.
    @AppStorage(PlayerPanel.key) var tabletPanel = PlayerPanel.reader
    /// Where the calligraphy rests in each layout. During rotation the outgoing hero can report after the incoming one.
    enum HeroPlace { case portrait, landscape, tabletHero, tabletTile }
    @State var heroFrames: [HeroPlace: CGRect] = [:]
    @State var tileFrame: CGRect = .zero
    @Environment(\.accessibilityReduceMotion) var reduceMotion

    static let stageSpace = "nowPlayingStage"
    /// How much of the collapsed queue shows above the home indicator.
    private static let peekHeight: CGFloat = 46
    static func unit(_ x: CGFloat) -> CGFloat { min(max(x, 0), 1) }

    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject var router: AppRouter
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.verticalSizeClass) private var verticalSizeClass
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass

    var body: some View {
        let stageAccent = accentChoice.darkStageColor
        let isCompactHeight = verticalSizeClass == .compact
        let isTablet = horizontalSizeClass == .regular && !isCompactHeight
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
                MiniPlayerBar.underlay(isWide: sheet.miniIsWide)
                    .tilawaGlass(in: shape)
                    .environment(\.colorScheme, appColorScheme)
            }
            NowPlayingStageBackground(glow: isTablet ? tabletGlow : NowPlayingStageBackground.centerGlow)
                .animation(panelAnimation, value: tabletPanel)
                .opacity(sheetAlpha)

            Group {
            if let item = nowPlaying.current, isTablet {
                tabletStage(item: item, stageAccent: stageAccent, sheetAlpha: sheetAlpha)
            } else if let item = nowPlaying.current {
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
            if panelOpen, !isTablet { closePanel() } else { collapse() }
        }
        .onChange(of: nowPlaying.errorMessage) { _, message in
            if let message, !message.isEmpty {
                AccessibilityNotification.Announcement(message).post()
            }
        }
    }

    func collapse() {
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
            let heroFrame = heroFrames[isCompactHeight ? .landscape : .portrait]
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

                miniPlayer(isHeader: p > 0, hidesTileGlyph: heroFrame != nil)
                    .opacity(barAlpha)
                    .allowsHitTesting(barAlpha > 0.01)
                    .accessibilityHidden(!panelOpen)

                flyingArt(chapter: item.chapter, from: heroFrame, progress: art)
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

                    scrubber(item: item)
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
                        ayahLens(item: item)
                            .padding(.top, 10)
                    } else {
                        Spacer().frame(height: 16)
                    }

                    bottomUtilityBar(item: item, toggle: togglePanel)
                        .simultaneousGesture(queueDragGesture)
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

                    scrubber(item: item)

                    if let message = nowPlaying.errorMessage {
                        errorBanner(message: message)
                    }

                    transportControls(item: item, stageAccent: stageAccent, compact: true)

                    if nowPlaying.showsLens {
                        ayahLens(item: item)
                    }

                    bottomUtilityBar(item: item, toggle: togglePanel)
                        .simultaneousGesture(queueDragGesture)
                        .padding(.horizontal, 12)
                }
                .padding(.trailing, 24)
                .padding(.vertical, 8)
            }
        }
        .padding(.bottom, 8)
    }

    func scrubber(item: QueueItem) -> some View {
        NowPlayingScrubber(
            clock: player.clock,
            duration: player.duration,
            versesCount: item.chapter.versesCount,
            seek: nowPlaying.seek(to:)
        )
        .id(nowPlaying.currentID)
    }

    func ayahLens(item: QueueItem) -> some View {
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

    private func togglePanel(_ panel: PlayerPanel) {
        if panel == .reader { toggleReader() } else { toggleQueue() }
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
    func miniPlayer(isHeader: Bool, hidesTileGlyph: Bool) -> some View {
        MiniPlayerBar(
            nowPlaying: nowPlaying,
            usesSystemGlassContainer: sheet.miniUsesSystemGlass,
            isWide: sheet.miniIsWide,
            // The container draws the glass, so the mini player sits inside it rather than on top of it.
            showsGlass: false,
            onOpen: { if panelOpen { closePanel() } else { router.showsNowPlaying = true } },
            openIdentifier: "now_playing_queue_header",
            tileSpace: Self.stageSpace,
            onTileFrame: { tileFrame = $0 },
            hidesTileGlyph: hidesTileGlyph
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
    func flyingArt(chapter: Chapter, from heroFrame: CGRect?, progress p: CGFloat) -> some View {
        if let heroFrame, tileFrame != .zero {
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
        let place: HeroPlace = isCompactHeight ? .landscape : .portrait
        return heroArt(chapter: chapter)
            .frame(
                maxWidth: isCompactHeight ? 240 : 300,
                minHeight: isCompactHeight ? 110 : 160,
                maxHeight: isCompactHeight ? 200 : 260
            )
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(Self.stageSpace)) } action: { heroFrames[place] = $0 }
            .opacity(heroFrames[place] == nil || tileFrame == .zero ? 1 : 0)
            .padding(.horizontal, isCompactHeight ? 8 : 24)
            .accessibilityHidden(true)
    }

    @ViewBuilder
    func heroArt(chapter: Chapter) -> some View {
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

    func metadataHeader(item: QueueItem) -> some View {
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
    func errorBanner(message: String) -> some View {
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
    func transportControls(item: QueueItem, stageAccent: Color, compact: Bool) -> some View {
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

    /// The last row: more actions, the audio output, the reader and the queue. `panel` is the one open beside
    /// it on a tablet; on a phone an open panel covers the row.
    func bottomUtilityBar(item: QueueItem, panel: PlayerPanel = .none, toggle: @escaping (PlayerPanel) -> Void) -> some View {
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

            // Only a recording with verified text has a reader. An open one can always be closed.
            let hasReader = nowPlaying.reader != nil || panel == .reader
            Button { toggle(.reader) } label: {
                ReaderIcon()
                    .foregroundStyle(panelTint(isOpen: panel == .reader).opacity(hasReader ? 1 : 0.41))
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .disabled(!hasReader)
            .accessibilityIdentifier("now_playing_reader_button")
            .accessibilityLabel(panel == .reader ? "Hide Reader" : "Show Reader")

            Spacer()

            Button { toggle(.queue) } label: {
                Image(systemName: "list.bullet")
                    .font(.title3.weight(.medium))
                    .foregroundStyle(panelTint(isOpen: panel == .queue))
                    .frame(minWidth: 44, minHeight: 44)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("now_playing_queue_button")
            .accessibilityLabel("Queue")
            .accessibilityAddTraits(panel == .queue ? .isSelected : [])
        }
        .contentShape(Rectangle())
    }

    private func panelTint(isOpen: Bool) -> Color {
        isOpen ? accentChoice.darkStageColor : Color.white.opacity(0.78)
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
