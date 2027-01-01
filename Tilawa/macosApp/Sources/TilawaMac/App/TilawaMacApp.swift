import AppKit
import Shared
import SwiftUI

/// Sets the interface language before AppKit first reads it, then runs the app.
@main
enum Launch {
    static func main() {
        LanguageChoice.applyAtLaunch()
        TilawaMacApp.main()
    }
}

struct TilawaMacApp: App {
    // Owned, not observed: an App that observes these re-runs its body on every
    // change, which rebuilt the whole window five times a second during playback.
    // Each view observes only what it shows.
    @State private var router = AppRouter()
    @State private var catalog: Catalog
    @State private var userLibrary: UserLibrary
    @State private var history: ListeningHistory
    @State private var nowPlaying: NowPlaying
    @State private var downloads: Downloads
    @State private var imports: Imports
    @State private var updater = AppUpdater()
    @State private var surahLengths = SurahLengths()
    @State private var keyMonitor: KeyMonitor
    @AppStorage(AppearanceChoice.key) private var appearance = AppearanceChoice.system

    init() {
        Theme.registerBundledFonts()
        // First, so a crash while the library loads is reported too.
        Diagnostics.apply(sharing: UserDefaults.standard.bool(forKey: Diagnostics.consentKey))
        LibraryWriteQueue.install()
        // One shared-core instance for the whole app; features never build their own.
        let library = api.QuranLibrary()
        let userLibrary = UserLibrary(library: library)
        let catalog = Catalog(library: library)
        _catalog = State(initialValue: catalog)
        let history = ListeningHistory(library: library)
        _userLibrary = State(initialValue: userLibrary)
        _history = State(initialValue: history)
        let nowPlaying = NowPlaying(library: library, player: PlaybackController(), history: history)
        _nowPlaying = State(initialValue: nowPlaying)
        let downloads = Downloads(library: library)
        _downloads = State(initialValue: downloads)
        let imports = Imports(library: library, userLibrary: userLibrary, history: history, nowPlaying: nowPlaying)
        _imports = State(initialValue: imports)
        catalog.imports = imports
        // What an offline stop counts as playable without a connection.
        nowPlaying.isSaved = { [weak downloads] item in
            guard let downloads, item.imported == nil else { return item.imported != nil }
            let key = TrackKey(item.recording)
            return item.playsSavedCopy ? downloads.saved[key] != nil : downloads.isSaved(key)
        }
        nowPlaying.isOffline = { [weak downloads] in downloads?.isOffline == true }

        // Space plays and pauses, except while typing. A bare-Space menu
        // shortcut would take the space out of every search and name field.
        _keyMonitor = State(initialValue: KeyMonitor { event in
            guard event.keyCode == 49,
                  event.modifierFlags.intersection(.deviceIndependentFlagsMask).isEmpty,
                  !(NSApp.keyWindow?.firstResponder is NSText),
                  NSApp.keyWindow?.attachedSheet == nil else { return event }
            MainActor.assumeIsolated { nowPlaying.togglePlay() }
            return nil
        })
    }

    var body: some Scene {
        WindowGroup {
            RootView(catalog: catalog, userLibrary: userLibrary, history: history, nowPlaying: nowPlaying, downloads: downloads, imports: imports)
                .environmentObject(router)
                .environmentObject(catalog)
                .environmentObject(userLibrary)
                .environmentObject(history)
                .environmentObject(nowPlaying)
                .environmentObject(downloads)
                .environmentObject(imports)
                .environment(\.navigator, Navigator(router))
                .environment(\.playbackActions, PlaybackActions(nowPlaying))
                .environment(\.listeningHistory, history)
                .environment(\.surahLengths, surahLengths)
                // A constant minimum: one that grew with the queue open made the
                // split view squeeze the queue and overflow the toolbar while the
                // sidebar animated open.
                .frame(minWidth: 960, minHeight: 600)
                .onAppear(perform: applyAppearance)
        }
        .defaultSize(width: 1280, height: 800)

        Settings {
            SettingsView(appearance: $appearance, updater: updater, downloads: downloads, imports: imports, router: router)
                .onAppear(perform: applyAppearance)
                .onChange(of: appearance) { _ in applyAppearance() }
        }
        .commands {
            TilawaCommands(router: router, nowPlaying: nowPlaying, player: nowPlaying.player, updater: updater, imports: imports)
        }
    }

    private func applyAppearance() {
        NSApp.appearance = appearance.appKitAppearance
    }
}

/// Retains the AppKit local event monitor token for the lifetime of the app.
private final class KeyMonitor {
    private var token: Any?

    init(handler: @escaping (NSEvent) -> NSEvent?) {
        token = NSEvent.addLocalMonitorForEvents(matching: .keyDown, handler: handler)
    }

    deinit {
        if let token { NSEvent.removeMonitor(token) }
    }
}
