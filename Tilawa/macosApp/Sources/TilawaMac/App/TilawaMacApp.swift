import AppKit
import Shared
import SwiftUI

struct TilawaMacApp: App {
    // Owned, not observed: an App that observes these re-runs its body on every
    // change, which rebuilt the whole window five times a second during playback.
    // Each view observes only what it shows.
    @State private var router = AppRouter()
    @State private var catalog: Catalog
    @State private var userLibrary: UserLibrary
    @State private var history: ListeningHistory
    @State private var nowPlaying: NowPlaying
    @State private var updater = AppUpdater()
    @AppStorage(AppearanceChoice.key) private var appearance = AppearanceChoice.system

    init() {
        Theme.registerBundledFonts()
        // First, so a crash while the library loads is reported too.
        Diagnostics.apply(sharing: UserDefaults.standard.bool(forKey: Diagnostics.consentKey))
        // One shared-core instance for the whole app; features never build their own.
        let library = QuranLibrary()
        let userLibrary = UserLibrary(library: library)
        _catalog = State(initialValue: Catalog(library: library))
        let history = ListeningHistory(library: library)
        _userLibrary = State(initialValue: userLibrary)
        _history = State(initialValue: history)
        let nowPlaying = NowPlaying(library: library, player: PlaybackController(), history: history)
        _nowPlaying = State(initialValue: nowPlaying)

        // Space plays and pauses, except while typing. A bare-Space menu
        // shortcut would take the space out of every search and name field.
        _ = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            guard event.keyCode == 49,
                  event.modifierFlags.intersection(.deviceIndependentFlagsMask).isEmpty,
                  !(NSApp.keyWindow?.firstResponder is NSText),
                  NSApp.keyWindow?.attachedSheet == nil else { return event }
            MainActor.assumeIsolated { nowPlaying.togglePlay() }
            return nil
        }
    }

    var body: some Scene {
        WindowGroup {
            RootView(catalog: catalog, userLibrary: userLibrary, nowPlaying: nowPlaying)
                .environmentObject(router)
                .environmentObject(catalog)
                .environmentObject(userLibrary)
                .environmentObject(history)
                .environmentObject(nowPlaying)
                // A constant minimum: one that grew with the queue open made the
                // split view squeeze the queue and overflow the toolbar while the
                // sidebar animated open.
                .frame(minWidth: 960, minHeight: 600)
                .onAppear(perform: applyAppearance)
        }
        .defaultSize(width: 1280, height: 800)

        Settings {
            SettingsView(appearance: $appearance, updater: updater)
                .onAppear(perform: applyAppearance)
                .onChange(of: appearance) { _ in applyAppearance() }
        }
        .commands {
            TilawaCommands(router: router, nowPlaying: nowPlaying, player: nowPlaying.player, updater: updater)
        }
    }

    private func applyAppearance() {
        NSApp.appearance = appearance.appKitAppearance
    }
}

/// The menu bar's commands. They observe the router and player themselves, so
/// a change re-evaluates only the menus.
private struct TilawaCommands: Commands {
    @ObservedObject var router: AppRouter
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject var player: PlaybackController
    @ObservedObject var updater: AppUpdater

    var body: some Commands {
        if updater.isAvailable {
            CommandGroup(after: .appInfo) {
                Button("Check for Updates…", action: updater.checkForUpdates)
                    .disabled(!updater.canCheckForUpdates)
            }
        }
        CommandGroup(replacing: .newItem) {
            Button("New Collection…") { router.newCollection() }
                .keyboardShortcut("n", modifiers: .command)
        }
        CommandGroup(after: .textEditing) {
            Button("Find…") { focusToolbarSearch() }
                .keyboardShortcut("f", modifiers: .command)
        }
        CommandMenu("Playback") {
            Button(player.isActive ? "Pause" : "Play", action: nowPlaying.togglePlay)
                .disabled(!nowPlaying.canPlay)
            Button("Previous Surah", action: nowPlaying.previousSurah)
                .keyboardShortcut(.leftArrow, modifiers: [.command])
                .disabled(nowPlaying.current == nil)
            Button("Next Surah", action: nowPlaying.nextSurah)
                .keyboardShortcut(.rightArrow, modifiers: [.command])
                .disabled(nowPlaying.upcoming.isEmpty)
            Button("Previous Ayah", action: nowPlaying.previousAyah)
                .keyboardShortcut(.leftArrow, modifiers: [.command, .option])
                .disabled(!nowPlaying.hasTiming)
            Button("Next Ayah", action: nowPlaying.nextAyah)
                .keyboardShortcut(.rightArrow, modifiers: [.command, .option])
                .disabled(!nowPlaying.hasTiming)
            Button(router.showsQueue ? "Hide Queue" : "Show Queue") { router.showsQueue.toggle() }
            Divider()
            Button("Go to Reciter") {
                if let item = nowPlaying.current { router.open(.reciter(item.reciter)) }
            }
            .disabled(nowPlaying.current == nil)
            Button("Go to Recording") {
                if let item = nowPlaying.current { router.openRecording(item.edition, chapterId: item.chapter.id) }
            }
            .disabled(nowPlaying.current == nil)
        }
    }
}

private struct RootView: View {
    // Held, not observed: the root rebuilds the navigation stack, so it
    // re-renders only for navigation.
    let catalog: Catalog
    let userLibrary: UserLibrary
    let nowPlaying: NowPlaying
    @EnvironmentObject private var router: AppRouter
    @Environment(\.layoutDirection) private var layoutDirection

    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @AppStorage(Diagnostics.consentKey) private var shareDiagnostics: Bool?
    /// Follows the bar, which grows by the āyah lens for a timed recording.
    @State private var barHeight = PlayerBar.height(showsLens: false)

    var body: some View {
        shell
            .alert("Share Crash Reports?", isPresented: asksToShare) {
                // Neither answer is the default: Return shouldn't share.
                Button("Share") { answerSharing(true) }
                    .keyboardShortcut(nil)
                Button("Don’t Share", role: .cancel) { answerSharing(false) }
            } message: {
                Text("Tilawa can send crash reports and anonymous launch counts, with your Mac’s model and macOS version, so problems get fixed. They never include what you listen to or search for. You can change this in Settings.")
            }
            .tint(accent.color)
            .environment(\.tilawaAccent, accent.color)
            .onChange(of: accent) { _ in nowPlaying.player.refreshArtwork() }
            .onReceive(nowPlaying.$showsLens.removeDuplicates()) { barHeight = PlayerBar.height(showsLens: $0) }
            .task {
                if Bundle.main.object(forInfoDictionaryKey: "CFBundleIconFile") == nil,
                   let url = Bundle.module.url(forResource: "AppIcon", withExtension: "icns") {
                    NSApp.applicationIconImage = NSImage(contentsOf: url)
                }
                await catalog.load()
            }
            .alert(namingTitle, isPresented: isNaming) {
                TextField("Name", text: namingText)
                Button(router.naming?.collectionId == nil ? "Create" : "Rename", action: commitNaming)
                Button("Cancel", role: .cancel) { router.naming = nil }
            }
    }

    /// On macOS 26 the player bar floats over the window and content scrolls
    /// under its glass; below that there is no glass, so it sits under the content.
    @ViewBuilder
    private var shell: some View {
        if #available(macOS 26, *) {
            split
                .playerBarClearance(barHeight)
                .background(FloatingPlayerBar(height: barHeight, content: playerBar))
        } else {
            VStack(spacing: 0) {
                split
                playerBar
            }
        }
    }

    /// The bar carries its own environment: as the floating bar it is hosted
    /// outside this view tree.
    private var playerBar: some View {
        PlayerBar(nowPlaying: nowPlaying)
            .environmentObject(router)
            .environmentObject(catalog)
            .environmentObject(userLibrary)
            .environmentObject(nowPlaying)
            .tint(accent.color)
            .environment(\.tilawaAccent, accent.color)
    }

    @ViewBuilder
    private var split: some View {
        if #available(macOS 14, *) {
            navigationSplit
                .inspector(isPresented: $router.showsQueue) {
                    PlaylistQueueView()
                        .inspectorColumnWidth(min: 270, ideal: 310, max: 420)
                        .toolbar {
                            // Open, the button keeps to the queue's inner edge,
                            // as the sidebar's does.
                            ToolbarItem(placement: .primaryAction) {
                                queueToggleButton
                            }
                        }
                }
        } else {
            HStack(spacing: 0) {
                navigationSplit
                if router.showsQueue {
                    Divider()
                    PlaylistQueueView()
                        .frame(width: 290)
                        .background(.regularMaterial)
                }
            }
            .toolbar {
                ToolbarItem(placement: .primaryAction) {
                    queueToggleButton
                }
            }
        }
    }

    private var queueToggleButton: some View {
        let title: LocalizedStringKey = router.showsQueue ? "Hide Queue" : "Show Queue"
        return Button { router.showsQueue.toggle() } label: {
            Label(title, systemImage: layoutDirection == .rightToLeft ? "sidebar.left" : "sidebar.right")
        }
        .help(title)
    }

    private var navigationSplit: some View {
        NavigationSplitView {
            Sidebar()
                .navigationSplitViewColumnWidth(min: 190, ideal: 220, max: 300)
        } detail: {
            NavigationStack(path: router.path) {
                root(router.current)
                    .navigationDestination(for: AppRouter.Route.self) { route in
                        Group {
                            switch route {
                            case .reciter(let reciter): ReciterDetailView(reciter: reciter)
                            case .edition(let edition): EditionView(edition: edition)
                            }
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        // Resizing the inspector can leave earlier pages visible behind the destination.
                        .background(Theme.content)
                    }
            }
            .id(router.current)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Theme.content)
        }
    }

    @ViewBuilder
    private func root(_ destination: AppRouter.Destination) -> some View {
        switch destination {
        case .home: HomeView()
        case .reciters: ReciterGridView()
        case .recentlyPlayed: RecentlyPlayedView()
        case .collection(let id): CollectionView(collectionId: id)
        }
    }

    /// Asked once, on the first launch of a build that can send reports.
    private var asksToShare: Binding<Bool> {
        Binding(get: { Diagnostics.isAvailable && shareDiagnostics == nil }, set: { _ in })
    }

    private func answerSharing(_ sharing: Bool) {
        shareDiagnostics = sharing
        Diagnostics.apply(sharing: sharing)
    }

    private var namingTitle: LocalizedStringKey { router.naming?.collectionId == nil ? "New Collection" : "Rename Collection" }


    private var isNaming: Binding<Bool> {
        Binding(get: { router.naming != nil }, set: { if !$0 { router.naming = nil } })
    }

    private var namingText: Binding<String> {
        Binding(get: { router.naming?.name ?? "" }, set: { router.naming?.name = $0 })
    }

    private func commitNaming() {
        guard let naming = router.naming else { return }
        router.naming = nil
        if let id = naming.collectionId {
            userLibrary.rename(id, to: naming.name)
        } else if let created = userLibrary.create(named: naming.name) {
            // Adding from a row's menu keeps you where you are.
            if let recording = naming.adding {
                userLibrary.add(recording, to: created.id)
            } else {
                router.destination = .collection(created.id)
            }
        }
    }
}

/// Focuses the visible toolbar search field in the key window on ⌘F.
@MainActor
private func focusToolbarSearch() {
    guard let window = NSApp.keyWindow, let root = window.contentView?.superview else { return }
    func findSearchField(in view: NSView) -> NSSearchField? {
        if let field = view as? NSSearchField, !field.isHiddenOrHasHiddenAncestor { return field }
        for subview in view.subviews {
            if let field = findSearchField(in: subview) { return field }
        }
        return nil
    }
    if let field = findSearchField(in: root) { window.makeFirstResponder(field) }
}

/// Floats the player bar in its own AppKit view, added to the window above the
/// content view. The split view's columns are AppKit views stacked over anything
/// SwiftUI draws on top of them, so a bar floated by SwiftUI let clicks through
/// to the rows beneath and was covered by pushed pages. As a later sibling of
/// the content view, this one is on top for drawing and for clicks alike.
private struct FloatingPlayerBar<Content: View>: NSViewRepresentable {
    let height: CGFloat
    let content: Content

    final class Coordinator {
        var bar: NSHostingView<Content>?
        var heightConstraint: NSLayoutConstraint?
        var height: CGFloat
        var content: Content

        init(height: CGFloat, content: Content) {
            self.height = height
            self.content = content
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(height: height, content: content) }

    func makeNSView(context: Context) -> NSView {
        let anchor = WindowAnchor()
        anchor.onWindow = { [coordinator = context.coordinator] window in
            guard coordinator.bar == nil,
                  let page = window.contentView,
                  let frame = page.superview else { return }
            let bar = NSHostingView(rootView: coordinator.content)
            // The constraints below fix the bar's size. Without this the bar
            // also publishes its SwiftUI min, ideal and max sizes as constraints
            // and re-dirties the window's constraints on every content change,
            // five times a second while the clock ticks.
            bar.sizingOptions = []
            bar.translatesAutoresizingMaskIntoConstraints = false
            frame.addSubview(bar, positioned: .above, relativeTo: page)
            let height = bar.heightAnchor.constraint(equalToConstant: coordinator.height)
            NSLayoutConstraint.activate([
                bar.leadingAnchor.constraint(equalTo: page.leadingAnchor),
                bar.trailingAnchor.constraint(equalTo: page.trailingAnchor),
                bar.bottomAnchor.constraint(equalTo: page.bottomAnchor),
                height,
            ])
            coordinator.bar = bar
            coordinator.heightConstraint = height
        }
        return anchor
    }

    func updateNSView(_ view: NSView, context: Context) {
        context.coordinator.content = content
        context.coordinator.bar?.rootView = content
        context.coordinator.height = height
        if context.coordinator.heightConstraint?.constant != height {
            context.coordinator.heightConstraint?.constant = height
        }
    }

    static func dismantleNSView(_ view: NSView, coordinator: Coordinator) {
        coordinator.bar?.removeFromSuperview()
    }
}

/// Reports the window it lands in.
private final class WindowAnchor: NSView {
    var onWindow: ((NSWindow) -> Void)?

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        if let window { onWindow?(window) }
    }
}
