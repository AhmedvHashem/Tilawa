import Shared
import SwiftUI

/// Owns navigation state for both compact (`TabView`) and regular-width (`NavigationSplitView`) layouts,
/// plus modal sheets (`NowPlaying`, `Queue`, `Settings`, and collection naming prompts).
@MainActor
final class AppRouter: ObservableObject {
    enum Tab: Hashable, CaseIterable {
        case home
        case reciters
        case library
    }

    enum SidebarDestination: Hashable {
        case home
        case reciters
        case history
        case downloads
        case collection(String)
    }

    enum Route: Hashable {
        case reciter(Reciter)
        case history
        case downloads
        case collection(String)
    }

    struct RecordingLink: Equatable {
        let provider: String
        let reciterId: Int32
        let editionId: Int32
        let chapterId: Int32?
        private let id = UUID()
    }

    struct Naming {
        var collectionId: String?
        var adding: SurahRecording?
        var name = ""
    }

    @Published var tab: Tab = .home
    @Published var homePath: [Route] = []
    @Published var recitersPath: [Route] = []
    @Published var libraryPath: [Route] = []

    @Published var sidebarSelection: SidebarDestination? = .home
    @Published var splitPaths: [SidebarDestination: [Route]] = [:]

    @Published var recordingLink: RecordingLink?
    @Published var showsNowPlaying = false
    @Published var showsSettings = false
    /// Settings opens at its Storage section, for a download that ran out of room.
    var settingsShowsStorage = false
    @Published var naming: Naming?

    var isCompact = true

    func splitPath(for destination: SidebarDestination) -> Binding<[Route]> {
        Binding(
            get: { self.splitPaths[destination] ?? [] },
            set: { self.splitPaths[destination] = $0 }
        )
    }

    func openReciter(_ reciter: Reciter) {
        dismissModals()
        recordingLink = nil
        push(.reciter(reciter))
    }

    func openRecording(_ edition: RecitationEdition, of reciter: Reciter, chapterId: Int32? = nil) {
        dismissModals()
        push(.reciter(reciter))
        recordingLink = RecordingLink(
            provider: edition.provider,
            reciterId: reciter.id,
            editionId: edition.id,
            chapterId: chapterId
        )
    }

    func openHistory() {
        dismissModals()
        if isCompact {
            push(.history)
        } else {
            sidebarSelection = .history
        }
    }

    func openDownloads() {
        dismissModals()
        if isCompact {
            push(.downloads)
        } else {
            sidebarSelection = .downloads
        }
    }

    func openCollection(_ id: String) {
        dismissModals()
        if isCompact {
            push(.collection(id))
        } else {
            sidebarSelection = .collection(id)
        }
    }

    func showTab(_ target: Tab) {
        dismissModals()
        if isCompact {
            tab = target
        } else {
            switch target {
            case .home: sidebarSelection = .home
            case .reciters: sidebarSelection = .reciters
            case .library: sidebarSelection = .history
            }
        }
    }

    func didDeleteCollection(_ id: String) {
        homePath.removeAll { $0 == .collection(id) }
        recitersPath.removeAll { $0 == .collection(id) }
        libraryPath.removeAll { $0 == .collection(id) }
        splitPaths.removeValue(forKey: .collection(id))
        if sidebarSelection == .collection(id) {
            sidebarSelection = .home
        }
    }

    func newCollection(adding recording: SurahRecording? = nil) {
        naming = Naming(adding: recording)
    }

    func rename(_ collection: RecitationCollection) {
        naming = Naming(collectionId: collection.id, name: collection.name)
    }

    private func dismissModals() {
        showsNowPlaying = false
        showsSettings = false
    }

    private func push(_ route: Route) {
        if isCompact {
            switch tab {
            case .home: pushUnique(route, onto: &homePath)
            case .reciters: pushUnique(route, onto: &recitersPath)
            case .library: pushUnique(route, onto: &libraryPath)
            }
        } else {
            let current = sidebarSelection ?? .home
            if current == .history, case .history = route { return }
            if current == .downloads, case .downloads = route { return }
            if case .collection(let currentId) = current, case .collection(let targetId) = route, currentId == targetId { return }
            var stack = splitPaths[current] ?? []
            pushUnique(route, onto: &stack)
            splitPaths[current] = stack
        }
    }

    private func pushUnique(_ route: Route, onto stack: inout [Route]) {
        if let existing = stack.lastIndex(of: route) {
            if existing < stack.count - 1 {
                stack = Array(stack.prefix(through: existing))
            }
        } else {
            stack.append(route)
        }
    }
}

/// Imperative navigation wrapper injected via environment so rows and player links
/// can trigger routes without subscribing to `AppRouter.objectWillChange`.
struct Navigator {
    private weak var router: AppRouter?

    nonisolated init(_ router: AppRouter? = nil) {
        self.router = router
    }

    @MainActor func openReciter(_ reciter: Reciter) {
        router?.openReciter(reciter)
    }

    @MainActor func openRecording(_ edition: RecitationEdition, of reciter: Reciter, chapterId: Int32? = nil) {
        router?.openRecording(edition, of: reciter, chapterId: chapterId)
    }

    @MainActor func openHistory() {
        router?.openHistory()
    }

    @MainActor func openCollection(_ id: String) {
        router?.openCollection(id)
    }

    @MainActor func showTab(_ tab: AppRouter.Tab) {
        router?.showTab(tab)
    }

    @MainActor func openNowPlaying() {
        router?.showsNowPlaying = true
    }

    @MainActor func openDownloads() {
        router?.openDownloads()
    }

    @MainActor func openSettings(storage: Bool = false) {
        router?.settingsShowsStorage = storage
        router?.showsSettings = true
    }

    @MainActor func newCollection(adding recording: SurahRecording? = nil) {
        router?.newCollection(adding: recording)
    }

    @MainActor func rename(_ collection: RecitationCollection) {
        router?.rename(collection)
    }

    @MainActor func didDeleteCollection(_ id: String) {
        router?.didDeleteCollection(id)
    }
}

private struct NavigatorKey: EnvironmentKey {
    static let defaultValue = Navigator()
}

extension EnvironmentValues {
    var navigator: Navigator {
        get { self[NavigatorKey.self] }
        set { self[NavigatorKey.self] = newValue }
    }
}
