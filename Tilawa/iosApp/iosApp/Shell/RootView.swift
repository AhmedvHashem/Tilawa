import Shared
import SwiftUI

struct RootView: View {
    let dependencies: AppDependencies
    @ObservedObject var router: AppRouter

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @AppStorage(AppearanceChoice.key) private var appearance = AppearanceChoice.system
    @AppStorage(AccentChoice.key) private var accent = AccentChoice.system
    @AppStorage(Diagnostics.consentKey) private var shareDiagnostics: Bool?
    /// Held without observing, so a drag on Now Playing doesn't re-render the whole shell each frame.
    @State private var playerSheet = PlayerSheetModel()
    @State private var playerCoversScreen = false

    var body: some View {
        let isCompact = horizontalSizeClass != .regular
        Group {
            if isCompact {
                compactShell
            } else {
                regularShell
            }
        }
        .accessibilityHidden(playerCoversScreen)
        // Now Playing slides over everything, tab bar included, out of the mini player.
        .overlay {
            NowPlayingView(sheet: playerSheet)
                .tint(accent.darkStageColor)
        }
        .onChange(of: router.showsNowPlaying) { _, open in playerSheet.settle(open: open) }
        .onReceive(playerSheet.$coversScreen.removeDuplicates()) { playerCoversScreen = $0 }
        .onAppear {
            router.isCompact = isCompact
            if router.showsNowPlaying { playerSheet.settle(open: true) }
        }
        .onChange(of: isCompact) { _, next in router.isCompact = next }
        // The stage is always dark; once it covers the screen the status bar follows it.
        .preferredColorScheme(playerCoversScreen ? .dark : appearance.preferredColorScheme)
        .tint(accent.color)
        .environment(\.tilawaAccent, accent.color)
        .environment(\.tilawaAccentChoice, accent)
        .environmentObject(dependencies.catalog)
        .environmentObject(dependencies.userLibrary)
        .environmentObject(dependencies.history)
        .environmentObject(dependencies.nowPlaying)
        .environmentObject(dependencies.downloads)
        .environmentObject(router)
        .environment(\.navigator, Navigator(router))
        .environment(\.playbackActions, dependencies.playbackActions)
        .environment(\.listeningHistory, dependencies.history)
        .environment(\.surahLengths, dependencies.surahLengths)
        .onChange(of: accent) { _, _ in
            dependencies.player.refreshArtwork()
        }
        .onReceive(dependencies.catalog.$isLoaded.filter { $0 }.first()) { _ in
            dependencies.downloads.attach(dependencies.catalog)
            if dependencies.nowPlaying.current == nil,
               let session = dependencies.history.newestUnfinished(in: dependencies.catalog) {
                dependencies.nowPlaying.restore(session, from: dependencies.catalog)
            }
        }
        .task {
            await dependencies.catalog.load()
        }
        .sheet(isPresented: $router.showsSettings, onDismiss: { router.settingsShowsStorage = false }) {
            SettingsView(showsStorage: router.settingsShowsStorage)
                .environment(\.navigator, Navigator(router))
                .environmentObject(dependencies.downloads)
                .preferredColorScheme(appearance.preferredColorScheme)
                .tint(accent.color)
                .environment(\.tilawaAccent, accent.color)
                .environment(\.tilawaAccentChoice, accent)
        }
        .alert("Share Crash Reports?", isPresented: asksToShare) {
            Button("Share") { answerSharing(true) }
            Button("Don’t Share", role: .cancel) { answerSharing(false) }
        } message: {
            Text("Tilawa can send crash reports, release sessions, and time to first audio, with app and iOS versions and your device’s model, so problems get fixed. They never include what you listen to or search for. You can change this in Settings.")
        }
        .tilawaCollectionNamingAlert(
            router: router,
            userLibrary: dependencies.userLibrary,
            isActiveHost: true
        )
    }

    // MARK: - Compact (iPhone / Compact Width)

    @ViewBuilder
    private var compactShell: some View {
        let tabs = TabView(selection: $router.tab) {
            NavigationStack(path: $router.homePath) {
                HomeView()
                    .navigationDestination(for: AppRouter.Route.self) { routeDestination($0) }
            }
            .tabItem { Label("Home", systemImage: "house") }
            .tag(AppRouter.Tab.home)

            NavigationStack(path: $router.recitersPath) {
                RecitersView()
                    .navigationDestination(for: AppRouter.Route.self) { routeDestination($0) }
            }
            .tabItem { Label("Reciters", systemImage: "person.2") }
            .tag(AppRouter.Tab.reciters)

            NavigationStack(path: $router.libraryPath) {
                LibraryView()
                    .navigationDestination(for: AppRouter.Route.self) { routeDestination($0) }
            }
            .tabItem { Label("Library", systemImage: "books.vertical") }
            .tag(AppRouter.Tab.library)
        }

        if #available(iOS 26.0, *) {
            tabs
                .tabViewBottomAccessory {
                    MiniPlayerDock(sheet: playerSheet, nowPlaying: dependencies.nowPlaying, usesSystemGlassContainer: true)
                }
        } else {
            tabs.safeAreaInset(edge: .bottom, spacing: 0) {
                MiniPlayerDock(sheet: playerSheet, nowPlaying: dependencies.nowPlaying)
                    .padding(.horizontal, 12)
                    .padding(.bottom, 6)
            }
        }
    }

    // MARK: - Regular (iPad / Wide Layout)

    private var regularShell: some View {
        NavigationSplitView {
            SidebarList(
                userLibrary: dependencies.userLibrary,
                selection: $router.sidebarSelection,
                onNewCollection: { router.newCollection() },
                onRenameCollection: { router.rename($0) },
                onDidDeleteCollection: { router.didDeleteCollection($0) },
                onSettings: { router.showsSettings = true }
            )
        } detail: {
            let current = router.sidebarSelection ?? .home
            NavigationStack(path: router.splitPath(for: current)) {
                regularDetailRoot(for: current)
                    .safeAreaInset(edge: .bottom, spacing: 0) {
                        regularMiniPlayerBar
                    }
                    .navigationDestination(for: AppRouter.Route.self) { route in
                        routeDestination(route)
                            .safeAreaInset(edge: .bottom, spacing: 0) {
                                if case .reciter = route {
                                    regularMiniPlayerBar
                                        .environment(\.colorScheme, .dark)
                                } else {
                                    regularMiniPlayerBar
                                }
                            }
                    }
            }
        }
    }

    private var regularMiniPlayerBar: some View {
        MiniPlayerDock(sheet: playerSheet, nowPlaying: dependencies.nowPlaying)
            .frame(maxWidth: 560)
            .padding(.horizontal, 20)
            .padding(.bottom, 12)
    }

    @ViewBuilder
    private func regularDetailRoot(for destination: AppRouter.SidebarDestination) -> some View {
        switch destination {
        case .home: HomeView()
        case .reciters: RecitersView()
        case .history: HistoryView()
        case .downloads: DownloadsView()
        case .collection(let id): CollectionView(collectionId: id)
        }
    }

    @ViewBuilder
    private func routeDestination(_ route: AppRouter.Route) -> some View {
        switch route {
        case .reciter(let reciter): ReciterDetailView(reciter: reciter)
        case .history: HistoryView()
        case .downloads: DownloadsView()
        case .collection(let id): CollectionView(collectionId: id)
        }
    }

    // MARK: - Consent & Collection Naming

    private var asksToShare: Binding<Bool> {
        Binding(get: { Diagnostics.isAvailable && shareDiagnostics == nil }, set: { _ in })
    }

    private func answerSharing(_ sharing: Bool) {
        shareDiagnostics = sharing
        Diagnostics.apply(sharing: sharing)
    }
}

/// Presents the collection create/rename alert on the currently topmost modal host
/// (Root, Now Playing, or Queue) so alerts are never blocked behind an active sheet.
struct CollectionNamingAlertModifier: ViewModifier {
    @ObservedObject var router: AppRouter
    let userLibrary: UserLibrary
    let isActiveHost: Bool

    private var namingTitle: LocalizedStringKey {
        router.naming?.collectionId == nil ? "New Collection" : "Rename Collection"
    }

    private var isPresented: Binding<Bool> {
        Binding(
            get: { isActiveHost && router.naming != nil },
            set: { if !$0 { router.naming = nil } }
        )
    }

    private var namingText: Binding<String> {
        Binding(
            get: { router.naming?.name ?? "" },
            set: { router.naming?.name = $0 }
        )
    }

    func body(content: Content) -> some View {
        content.alert(namingTitle, isPresented: isPresented) {
            TextField("Name", text: namingText)
            Button(router.naming?.collectionId == nil ? "Create" : "Rename", action: commitNaming)
            Button("Cancel", role: .cancel) { router.naming = nil }
        } message: {
            if router.naming?.collectionId == nil {
                Text("Name the collection. You can rename it later.")
            }
        }
    }

    private func commitNaming() {
        guard let naming = router.naming else { return }
        router.naming = nil
        if let id = naming.collectionId {
            userLibrary.rename(id, to: naming.name)
        } else if let created = userLibrary.create(named: naming.name) {
            if let recording = naming.adding {
                userLibrary.add(recording, to: created.id)
            } else {
                router.openCollection(created.id)
            }
        }
    }
}

extension View {
    func tilawaCollectionNamingAlert(router: AppRouter, userLibrary: UserLibrary, isActiveHost: Bool) -> some View {
        modifier(CollectionNamingAlertModifier(router: router, userLibrary: userLibrary, isActiveHost: isActiveHost))
    }
}

private struct SidebarList: View {
    @ObservedObject var userLibrary: UserLibrary
    @Binding var selection: AppRouter.SidebarDestination?
    let onNewCollection: () -> Void
    let onRenameCollection: (RecitationCollection) -> Void
    let onDidDeleteCollection: (String) -> Void
    let onSettings: () -> Void

    @EnvironmentObject private var downloads: Downloads
    @State private var deletingCollection: RecitationCollection?

    var body: some View {
        let favorites = userLibrary.favorites
        let favoritesCount = favorites.items.count + favorites.reciters.count
        let userCollections = Array(userLibrary.userCollections)

        List(selection: $selection) {
            Label("Home", systemImage: "house")
                .tag(AppRouter.SidebarDestination.home)
            Label("Reciters", systemImage: "person.2")
                .tag(AppRouter.SidebarDestination.reciters)
            Label("History", systemImage: "clock")
                .tag(AppRouter.SidebarDestination.history)

            Section {
                HStack {
                    Label("Favorites", systemImage: "star.fill")
                    Spacer(minLength: 8)
                    Text(favoritesCount.localizedString)
                        .font(.subheadline.monospacedDigit())
                        .foregroundStyle(Theme.labelSecondary)
                }
                .tag(AppRouter.SidebarDestination.collection(favorites.id))

                HStack {
                    Label("Downloads", systemImage: "arrow.down.circle")
                    Spacer(minLength: 8)
                    Text(downloads.saved.count.localizedString)
                        .font(.subheadline.monospacedDigit())
                        .foregroundStyle(Theme.labelSecondary)
                }
                .tag(AppRouter.SidebarDestination.downloads)

                ForEach(userCollections, id: \.id) { collection in
                    HStack {
                        Label {
                            Text(verbatim: collection.name)
                        } icon: {
                            Image(systemName: "rectangle.stack")
                        }
                        Spacer(minLength: 8)
                        Text(collection.items.count.localizedString)
                            .font(.subheadline.monospacedDigit())
                            .foregroundStyle(Theme.labelSecondary)
                    }
                    .tag(AppRouter.SidebarDestination.collection(collection.id))
                    .contentShape(.dragPreview, RoundedRectangle(cornerRadius: 24, style: .continuous))
                    .contextMenu {
                        Button {
                            onRenameCollection(collection)
                        } label: {
                            Label("Rename…", systemImage: "pencil")
                        }
                        Divider()
                        Button(role: .destructive) {
                            deletingCollection = collection
                        } label: {
                            Label("Delete…", systemImage: "trash")
                        }
                    }
                }
                .onMove { source, destination in
                    userLibrary.moveCollection(in: userCollections, fromOffsets: source, toOffset: destination)
                }
            } header: {
                HStack {
                    Text("Library")
                    Spacer()
                    Button(action: onNewCollection) {
                        Image(systemName: "plus")
                            .frame(minWidth: 44, minHeight: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("New Collection")
                }
            }
        }
        .navigationTitle("Tilawa")
        .toolbar {
            if userCollections.count > 1 {
                ToolbarItem(placement: .topBarTrailing) {
                    EditButton().tint(.primary)
                }
            }
            ToolbarItem(placement: .primaryAction) {
                Button(action: onSettings) {
                    Label("Settings", systemImage: "gearshape")
                }
                .tint(.primary)
            }
        }
        .alert(
            "Delete “\(deletingCollection?.name ?? "")”?",
            isPresented: Binding(
                get: { deletingCollection != nil },
                set: { if !$0 { deletingCollection = nil } }
            ),
            presenting: deletingCollection
        ) { target in
            Button("Cancel", role: .cancel) { deletingCollection = nil }
            Button("Delete Collection", role: .destructive) {
                let id = target.id
                deletingCollection = nil
                userLibrary.delete(id)
                onDidDeleteCollection(id)
            }
        } message: { target in
            Text(String(localized: "Its \(target.items.count) recitations stay in History and Favorites. This can’t be undone.").localizedDigits)
        }
    }
}
