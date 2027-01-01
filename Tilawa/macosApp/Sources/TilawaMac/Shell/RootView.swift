import AppKit
import Shared
import SwiftUI

struct RootView: View {
    // Held, not observed: the root rebuilds the navigation stack, so it
    // re-renders only for navigation.
    let catalog: Catalog
    let userLibrary: UserLibrary
    let history: ListeningHistory
    let nowPlaying: NowPlaying
    let downloads: Downloads
    let imports: Imports
    @EnvironmentObject private var router: AppRouter
    @Environment(\.layoutDirection) private var layoutDirection

    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @AppStorage(Diagnostics.consentKey) private var shareDiagnostics: Bool?
    /// Follows the bar, which grows by the āyah lens for a timed recording.
    @State private var barHeight = PlayerBar.height(showsLens: false)

    @State private var columns: NavigationSplitViewVisibility = .all
    @State private var restoreSidebar = false

    var body: some View {
        adaptiveShell
            .alert("Share Crash Reports?", isPresented: asksToShare) {
                // Neither answer is the default: Return shouldn't share.
                Button("Share") { answerSharing(true) }
                    .keyboardShortcut(nil)
                Button("Don’t Share", role: .cancel) { answerSharing(false) }
            } message: {
                Text("Tilawa can send crash reports and anonymous launch counts, with your Mac’s model and macOS version, so problems get fixed. They never include what you listen to or search for. You can change this in Settings.")
            }
            .presentsImports(imports)
            .sheet(isPresented: Binding(get: { router.downloading != nil }, set: { if !$0 { router.downloading = nil } })) {
                if let reciter = router.downloading { ReciterDownloadSheet(reciter: reciter) }
            }
            .tint(accent.color)
            .environment(\.tilawaAccent, accent.color)
            .onChange(of: accent) { _ in nowPlaying.player.refreshArtwork() }
            .onReceive(catalog.$isLoaded.filter { $0 }.first()) { _ in
                // The session Continue offers, so the player and the card agree.
                if let session = history.newestUnfinished(in: catalog) {
                    nowPlaying.restore(session, from: catalog)
                }
                // Transfers a quit interrupted pick up their surahs again.
                downloads.attach(catalog)
            }
            // The offline stop takes the lens's slot, so the bar is as tall for either.
            .onReceive(
                nowPlaying.$showsLens.combineLatest(nowPlaying.$offlineStop).map { $0 || $1 != nil }.removeDuplicates()
            ) { barHeight = PlayerBar.height(showsLens: $0) }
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

    private var adaptiveShell: some View {
        GeometryReader { proxy in
            // Measure the window proposal before the split view applies its column minimums.
            // Sidebar minimum + room for History and its toolbar + queue minimum.
            let compact = proxy.size.width < 190 + 700 + 270
            shell
                .frame(width: proxy.size.width, height: proxy.size.height)
                .onAppear { arrangePanels(compact: compact) }
                .onChange(of: compact) { arrangePanels(compact: $0) }
                .onChange(of: router.showsPanel) { _ in arrangePanels(compact: compact) }
                .onChange(of: columns) { visibility in
                    if compact, visibility != .detailOnly, router.showsPanel {
                        restoreSidebar = false
                        router.closePanel()
                    }
                }
        }
    }

    private func arrangePanels(compact: Bool) {
        if compact && router.showsPanel {
            if columns != .detailOnly {
                restoreSidebar = true
                columns = .detailOnly
            }
        } else if restoreSidebar {
            restoreSidebar = false
            columns = .all
        }
    }

    /// On macOS 26 the player bar floats over the window and content scrolls
    /// under its glass; below that there is no glass, so it sits under the content.
    @ViewBuilder
    private var shell: some View {
        if #available(macOS 26, *) {
            split
                .playerBarClearance(barHeight)
                .background(FloatingPlayerBar(height: barHeight, makeContent: makePlayerBarHost))
        } else {
            VStack(spacing: 0) {
                split
                makePlayerBarHost()
            }
        }
    }

    /// Constructed once for the floating host so `updateNSView` never reassigns `rootView`.
    private func makePlayerBarHost() -> PlayerBarHost {
        PlayerBarHost(
            catalog: catalog,
            userLibrary: userLibrary,
            history: history,
            nowPlaying: nowPlaying,
            downloads: downloads,
            imports: imports,
            navigator: Navigator(router),
            playback: PlaybackActions(nowPlaying)
        )
    }

    @ViewBuilder
    private var split: some View {
        if #available(macOS 14, *) {
            navigationSplit
                .inspector(isPresented: panelPresented) {
                    Group {
                        if router.showsReader { ReaderView() } else { QueueView(isPresented: router.showsQueue) }
                    }
                    .inspectorColumnWidth(min: 270, ideal: 310, max: 420)
                    .toolbar {
                        // Open, the buttons keep to the panel's inner edge, as the sidebar's does,
                        // and the reader's text button to its outer edge.
                        ToolbarItemGroup(placement: .primaryAction) {
                            ReaderToggleButton(nowPlaying: nowPlaying, router: router)
                            queueToggleButton
                        }
                        if router.showsReader {
                            ToolbarItem(placement: .primaryAction) { Spacer() }
                            ToolbarItem(placement: .primaryAction) { ReaderTextMenu() }
                        }
                    }
                }
        } else {
            HStack(spacing: 0) {
                navigationSplit
                if router.showsQueue {
                    Divider()
                    QueueView()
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

    private var panelPresented: Binding<Bool> {
        Binding(get: { router.showsPanel }, set: { if !$0 { router.closePanel() } })
    }

    private var queueToggleButton: some View {
        let title: LocalizedStringKey = router.showsQueue ? "Hide Queue" : "Show Queue"
        return Button { router.showsQueue.toggle() } label: {
            Label(title, systemImage: layoutDirection == .rightToLeft ? "sidebar.left" : "sidebar.right")
        }
        .help(title)
    }

    private var navigationSplit: some View {
        NavigationSplitView(columnVisibility: $columns) {
            Sidebar()
                .navigationSplitViewColumnWidth(min: 190, ideal: 220, max: 300)
        } detail: {
            NavigationStack(path: router.path) {
                DetailRoot(
                    destination: router.current,
                    isCovered: !router.path.wrappedValue.isEmpty,
                    userLibrary: userLibrary,
                    history: history
                ) { collectionId in
                    if router.destination == .collection(collectionId) {
                        router.destination = .home
                    }
                    userLibrary.delete(collectionId)
                    router.clearPath(for: .collection(collectionId))
                }
                .navigationDestination(for: AppRouter.Route.self) { route in
                    Group {
                        switch route {
                        case .reciter(let reciter): ReciterDetailView(reciter: reciter)
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    // Resizing the inspector can leave earlier pages visible behind the destination.
                    .background(Theme.content)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Theme.content)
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

/// Hosts the player bar with its own environment and accent storage so the
/// floating `NSHostingView` is created once without `rootView` churn.
private struct PlayerBarHost: View {
    let catalog: Catalog
    let userLibrary: UserLibrary
    let history: ListeningHistory
    let nowPlaying: NowPlaying
    let downloads: Downloads
    let imports: Imports
    let navigator: Navigator
    let playback: PlaybackActions

    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system

    var body: some View {
        PlayerBar(nowPlaying: nowPlaying)
            .environmentObject(catalog)
            .environmentObject(userLibrary)
            .environmentObject(history)
            .environmentObject(nowPlaying)
            .environmentObject(downloads)
            .environmentObject(imports)
            .environment(\.navigator, navigator)
            .environment(\.playbackActions, playback)
            .environment(\.listeningHistory, history)
            .tint(accent.color)
            .environment(\.tilawaAccent, accent.color)
    }
}

/// Persistent detail root inside `NavigationStack`: keeps Home, Reciters, and History
/// alive across sidebar switches while hoisting the single toolbar and navigation title.
private struct DetailRoot: View {
    let destination: AppRouter.Destination
    let isCovered: Bool
    let userLibrary: UserLibrary
    let history: ListeningHistory
    let onDeleteCollection: (String) -> Void

    @Environment(\.navigator) private var navigator
    @State private var visited: Set<AppRouter.Destination> = [.home]
    @StateObject private var searchStore = DestinationSearchStore()
    @State private var activeCollection: RecitationCollection?
    @State private var isHistoryEmpty = true
    @State private var isConfirmingClearHistory = false
    @State private var confirmingDeleteCollection: RecitationCollection?

    private var currentCollection: RecitationCollection? {
        guard case .collection(let id) = destination else { return nil }
        if let cached = activeCollection, cached.id == id { return cached }
        return userLibrary.collection(id)
    }

    private var confirmingDeleteBinding: Binding<Bool> {
        Binding(
            get: { confirmingDeleteCollection != nil },
            set: { if !$0 { confirmingDeleteCollection = nil } }
        )
    }

    @ViewBuilder
    private var detailStack: some View {
        ZStack {
            if visited.contains(.home) || destination == .home {
                HomeView(isActive: destination == .home)
                    .persistentDestination(isActive: destination == .home)
            }
            if visited.contains(.reciters) || destination == .reciters {
                RecitersView(
                    isActive: destination == .reciters,
                    query: searchStore.query(for: .reciters),
                    clearQuery: { searchStore.clear(.reciters) }
                )
                .persistentDestination(isActive: destination == .reciters)
            }
            if visited.contains(.history) || destination == .history {
                HistoryView(
                    isActive: destination == .history,
                    query: searchStore.query(for: .history)
                )
                .persistentDestination(isActive: destination == .history)
            }
            if visited.contains(.downloads) || destination == .downloads {
                DownloadsView().persistentDestination(isActive: destination == .downloads)
            }
            if visited.contains(.imports) || destination == .imports {
                ImportsView(query: searchStore.query(for: .imports), clearSearch: { searchStore.clear(.imports) })
                    .persistentDestination(isActive: destination == .imports)
            }
            if case .collection(let id) = destination {
                CollectionView(
                    collectionId: id,
                    query: searchStore.query(for: .collection(id))
                )
                .id(id)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(Theme.content)
                .zIndex(2)
            }
        }
    }

    var body: some View {
        let collection = currentCollection
        let historyEmptyNow = destination == .history ? history.sessions.isEmpty : isHistoryEmpty

        detailStack
            .modifier(FreezeSize(hidden: isCovered))
            .navigationTitle(navigationTitle(currentCollection: collection))
            .toolbar {
                toolbarContent(currentCollection: collection, historyEmpty: historyEmptyNow)
            }
            .confirmationDialog("Clear all listening history?", isPresented: $isConfirmingClearHistory) {
                Button("Clear History", role: .destructive) { history.clearHistory() }
            } message: {
                Text("Every resume point on this Mac is removed.")
            }
            .confirmationDialog(
                "Delete “\(confirmingDeleteCollection?.name ?? "")”?",
                isPresented: confirmingDeleteBinding,
                presenting: confirmingDeleteCollection
            ) { target in
                Button("Delete Collection", role: .destructive) {
                    searchStore.clear(.collection(target.id))
                    onDeleteCollection(target.id)
                }
            } message: { _ in
                Text("The collection is removed. The recitations in it stay in the catalog.")
            }
            .onAppear {
                syncForDestination(destination)
            }
            .onChange(of: destination) { next in
                syncForDestination(next)
            }
            .onReceive(userLibrary.$collections) { _ in
                guard case .collection(let id) = destination else { return }
                let latest = userLibrary.collection(id)
                if activeCollection?.id != latest?.id ||
                    activeCollection?.name != latest?.name ||
                    activeCollection?.isFavorites != latest?.isFavorites {
                    activeCollection = latest
                }
            }
            .onReceive(history.$sessions) { sessions in
                guard destination == .history else { return }
                let empty = sessions.isEmpty
                if isHistoryEmpty != empty { isHistoryEmpty = empty }
            }
    }

    private func syncForDestination(_ next: AppRouter.Destination) {
        visited.insert(next)
        if case .collection(let id) = next {
            activeCollection = userLibrary.collection(id)
        } else {
            activeCollection = nil
        }
        if next == .history {
            isHistoryEmpty = history.sessions.isEmpty
        }
    }

    private func navigationTitle(currentCollection: RecitationCollection?) -> String {
        switch destination {
        case .home: String(localized: "Home")
        case .reciters: String(localized: "Reciters")
        case .history: String(localized: "History")
        case .downloads: String(localized: "Downloads")
        case .imports: String(localized: "Imports")
        case .collection: currentCollection?.title ?? ""
        }
    }

    @ToolbarContentBuilder
    private func toolbarContent(
        currentCollection: RecitationCollection?,
        historyEmpty: Bool
    ) -> some ToolbarContent {
        if destination == .reciters {
            ToolbarSearchItem(
                text: searchStore.binding(for: .reciters),
                prompt: "Search reciters"
            )
        }
        if destination == .history {
            historyToolbar(historyEmpty: historyEmpty)
        }
        if destination == .imports {
            ToolbarSearchItem(text: searchStore.binding(for: .imports), prompt: "Search imports")
        }
        if case .collection(let id) = destination, let currentCollection {
            collectionToolbar(id: id, collection: currentCollection)
        }
    }

    @ToolbarContentBuilder
    private func historyToolbar(historyEmpty: Bool) -> some ToolbarContent {
        ToolbarItem(placement: .primaryAction) {
            Button("Clear History") { isConfirmingClearHistory = true }
                .disabled(historyEmpty)
        }
        ToolbarSearchItem(
            text: searchStore.binding(for: .history),
            prompt: "Search history",
            separated: true
        )
    }

    @ToolbarContentBuilder
    private func collectionToolbar(id: String, collection: RecitationCollection) -> some ToolbarContent {
        if !collection.isFavorites {
            ToolbarItem(placement: .primaryAction) {
                collectionActionsMenu(collection)
            }
        }
        if collection.isFavorites {
            ToolbarSearchItem(
                text: searchStore.binding(for: .collection(id)),
                prompt: "Search favorites",
                separated: false
            )
        } else {
            ToolbarSearchItem(
                text: searchStore.binding(for: .collection(id)),
                prompt: "Filter in collection",
                separated: true
            )
        }
    }

    private func collectionActionsMenu(_ collection: RecitationCollection) -> some View {
        Menu {
            Button("Rename…") { navigator.rename(collection) }
            Button("Delete…") { confirmingDeleteCollection = collection }
        } label: {
            Label("Collection actions", systemImage: "ellipsis")
        }
        .menuIndicator(.hidden)
        .help("Rename or delete this collection")
    }
}

private extension View {
    func persistentDestination(isActive: Bool) -> some View {
        modifier(PersistentDestination(isActive: isActive))
    }
}

/// A destination kept alive out of sight keeps the appearance and accent it was last shown in,
/// so changing either re-renders only what is on screen. It catches up when shown again.
private struct PersistentDestination: ViewModifier {
    let isActive: Bool
    @Environment(\.colorScheme) private var colorScheme
    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @State private var hiddenLook: (scheme: ColorScheme, accent: AccentChoice)?

    func body(content: Content) -> some View {
        let look = isActive ? nil : hiddenLook
        content
            .modifier(FreezeSize(hidden: !isActive))
            .background(Theme.content)
            .opacity(isActive ? 1 : 0)
            .allowsHitTesting(isActive)
            .disabled(!isActive)
            .accessibilityHidden(!isActive)
            .tint((look?.accent ?? accent).color)
            .environment(\.tilawaAccent, (look?.accent ?? accent).color)
            .environment(\.colorScheme, look?.scheme ?? colorScheme)
            .zIndex(isActive ? 1 : 0)
            .onChange(of: isActive) { active in hiddenLook = active ? nil : (colorScheme, accent) }
    }
}

/// Keep the scroll view at its last visible size without giving the window a new minimum.
/// Recording each size in a reference avoids invalidating the page on every resize tick.
private struct FreezeSize: ViewModifier {
    let hidden: Bool
    private final class LastSize { var value: CGSize? }
    @State private var lastSize = LastSize()

    func body(content: Content) -> some View {
        let frozen = hidden ? lastSize.value : nil
        content
            .frame(width: frozen?.width, height: frozen?.height)
            .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity)
            .onGeometryChange(for: CGSize?.self) { [hidden] proxy in
                hidden ? nil : proxy.size
            } action: { size in
                if let size, size.width > 0, size.height > 0 { lastSize.value = size }
            }
    }
}

/// Opens the reader in the queue's slot. Only a compatible Hafs recording has text, so the button is
/// disabled for any other.
private struct ReaderToggleButton: View {
    @ObservedObject var nowPlaying: NowPlaying
    @ObservedObject var router: AppRouter

    var body: some View {
        let title: LocalizedStringKey = router.showsReader ? "Hide Reader" : "Show Reader"
        Button { router.showsReader.toggle() } label: {
            Label { Text(title) } icon: { Image.reader() }
        }
        .help(title)
        .disabled(nowPlaying.reader == nil && !router.showsReader)
    }
}
