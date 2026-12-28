import Shared
import SwiftUI

/// Where the window is: the sidebar destination, one navigation stack per
/// destination, and the one naming prompt for creating or renaming a collection.
@MainActor
final class AppRouter: ObservableObject {
    enum Destination: Hashable {
        case home
        case reciters
        case history
        case downloads
        case imports
        case collection(String)
    }

    enum Route: Hashable {
        case reciter(Reciter)
    }

    /// A recording to open on its reciter's page, and the surah to show there.
    struct RecordingLink: Equatable {
        let destination: Destination
        let provider: String
        let reciterId: Int32
        let editionId: Int32
        let chapterId: Int32?
        private let id = UUID()
    }

    /// Names a new collection, optionally adding a recording to it, or renames one.
    struct Naming {
        var collectionId: String?
        var adding: SurahRecording?
        var name = ""
    }

    @Published var destination: Destination? = .home {
        didSet {
            let previous = oldValue ?? .home
            let next = current
            guard previous != next else { return }
            switchGeneration &+= 1
            let generation = switchGeneration
            if paths[next]?.isEmpty == false {
                suppressPopFor = next
                DispatchQueue.main.async { [weak self] in
                    guard let self, self.switchGeneration == generation else { return }
                    self.suppressPopFor = nil
                }
            } else {
                suppressPopFor = nil
            }
        }
    }
    /// The queue and the reader share one side panel, so opening either closes the other.
    @Published var showsQueue = false { didSet { if showsQueue { showsReader = false } } }
    @Published var showsReader = false { didSet { if showsReader { showsQueue = false } } }
    var showsPanel: Bool { showsQueue || showsReader }

    func closePanel() {
        showsQueue = false
        showsReader = false
    }
    @Published private var paths: [Destination: [Route]] = [:]
    @Published var recordingLink: RecordingLink?
    @Published var naming: Naming?
    /// The reciter whose card asked to download a recording.
    @Published var downloading: Reciter?
    private var suppressPopFor: Destination?
    private var switchGeneration: UInt64 = 0

    var current: Destination { destination ?? .home }

    /// The stack under the current destination; each destination keeps its own.
    var path: Binding<[Route]> {
        let destination = current
        return Binding(
            get: { self.paths[destination] ?? [] },
            set: { path in
                // Switching sidebar rows triggers NavigationSplitView's automatic
                // detail pop-to-root in the same transaction; keep each destination's
                // saved chain and re-sync the stack if SwiftUI cleared it.
                if path.isEmpty, self.suppressPopFor == destination,
                   let saved = self.paths[destination], !saved.isEmpty {
                    self.suppressPopFor = nil
                    self.objectWillChange.send()
                    return
                }
                // A stack torn down by switching destinations writes an empty
                // path on its way out; only the shown stack may change its path.
                guard self.current == destination, self.paths[destination] ?? [] != path else { return }
                self.paths[destination] = path
            }
        )
    }

    func open(_ route: Route) {
        switchGeneration &+= 1
        suppressPopFor = nil
        recordingLink = nil
        let stack = path.wrappedValue
        if let index = stack.lastIndex(of: route) {
            if index < stack.count - 1 { path.wrappedValue = Array(stack.prefix(through: index)) }
        } else {
            path.wrappedValue = stack + [route]
        }
    }

    /// Returns the shown destination to its root page.
    func popToRoot() {
        switchGeneration &+= 1
        suppressPopFor = nil
        recordingLink = nil
        guard !(paths[current]?.isEmpty ?? true) else { return }
        paths[current] = []
    }

    /// The reciter's page at the recording's tab, at the surah when one is given.
    func openRecording(_ edition: RecitationEdition, of reciter: Reciter, chapterId: Int32? = nil) {
        open(.reciter(reciter))
        recordingLink = RecordingLink(destination: current, provider: edition.provider, reciterId: reciter.id, editionId: edition.id, chapterId: chapterId)
    }

    /// Where Back leads, named like the design's "‹ Al-Husary": the previous
    /// page, or the sidebar destination the stack started from.
    func backTitle(collectionName: (String) -> String?) -> String {
        switch path.wrappedValue.dropLast().last {
        case .reciter(let reciter): return reciter.shortName
        case nil:
            switch current {
            case .home: return String(localized: "Home")
            case .reciters: return String(localized: "Reciters")
            case .history: return String(localized: "History")
            case .downloads: return String(localized: "Downloads")
            case .imports: return String(localized: "Imports")
            case .collection(let id): return collectionName(id) ?? String(localized: "Back")

            }
        }
    }

    func newCollection(adding recording: SurahRecording? = nil) {
        naming = Naming(adding: recording)
    }

    func rename(_ collection: RecitationCollection) {
        naming = Naming(collectionId: collection.id, name: collection.name)
    }

    func clearPath(for destination: Destination) {
        if suppressPopFor == destination {
            switchGeneration &+= 1
            suppressPopFor = nil
        }
        paths.removeValue(forKey: destination)
    }
}

/// Imperative navigation wrapper injected via environment so rows and player links
/// can trigger routes without subscribing to `AppRouter.objectWillChange`.
struct Navigator {
    private weak var router: AppRouter?

    nonisolated init(_ router: AppRouter? = nil) {
        self.router = router
    }

    @MainActor func open(_ route: AppRouter.Route) {
        router?.open(route)
    }

    @MainActor func openRecording(_ edition: RecitationEdition, of reciter: Reciter, chapterId: Int32? = nil) {
        router?.openRecording(edition, of: reciter, chapterId: chapterId)
    }

    @MainActor func newCollection(adding recording: SurahRecording? = nil) {
        router?.newCollection(adding: recording)
    }

    @MainActor func rename(_ collection: RecitationCollection) {
        router?.rename(collection)
    }

    @MainActor func show(_ destination: AppRouter.Destination) {
        router?.destination = destination
    }

    @MainActor func download(_ reciter: Reciter) {
        router?.downloading = reciter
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

/// Preserves each sidebar destination's search text while a single hoisted
/// toolbar search field switches between destinations.
@MainActor
final class DestinationSearchStore: ObservableObject {
    @Published private var queries: [AppRouter.Destination: String] = [:]

    func query(for destination: AppRouter.Destination) -> String {
        queries[destination] ?? ""
    }

    func binding(for destination: AppRouter.Destination) -> Binding<String> {
        Binding(
            get: { self.queries[destination] ?? "" },
            set: { value in
                let current = self.queries[destination] ?? ""
                guard current != value else { return }
                self.queries[destination] = value.isEmpty ? nil : value
            }
        )
    }

    func clear(_ destination: AppRouter.Destination) {
        queries.removeValue(forKey: destination)
    }
}
