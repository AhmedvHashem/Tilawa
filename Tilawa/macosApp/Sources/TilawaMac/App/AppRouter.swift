import Shared
import SwiftUI

/// Where the window is: the sidebar destination, one navigation stack per
/// destination, and the one naming prompt for creating or renaming a collection.
@MainActor
final class AppRouter: ObservableObject {
    enum Destination: Hashable {
        case home
        case reciters
        case recentlyPlayed
        case collection(String)
    }

    enum Route: Hashable {
        case reciter(Reciter)
    }

    /// A recording to open on its reciter's page, and the surah to show there.
    struct RecordingLink: Equatable {
        let destination: Destination
        let provider: String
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

    @Published var destination: Destination? = .home
    @Published var showsQueue = false
    @Published private var paths: [Destination: [Route]] = [:]
    @Published var recordingLink: RecordingLink?
    @Published var naming: Naming?

    var current: Destination { destination ?? .home }

    /// The stack under the current destination; each destination keeps its own.
    var path: Binding<[Route]> {
        let destination = current
        return Binding(
            get: { self.paths[destination] ?? [] },
            set: { path in
                // A stack torn down by switching destinations writes an empty
                // path on its way out; only the shown stack may change its path.
                guard self.current == destination, self.paths[destination] ?? [] != path else { return }
                self.paths[destination] = path
            }
        )
    }

    func open(_ route: Route) {
        recordingLink = nil
        let stack = path.wrappedValue
        if let index = stack.lastIndex(of: route) {
            if index < stack.count - 1 { path.wrappedValue = Array(stack.prefix(through: index)) }
        } else {
            path.wrappedValue = stack + [route]
        }
    }

    /// The reciter's page at the recording's tab, at the surah when one is given.
    func openRecording(_ edition: RecitationEdition, of reciter: Reciter, chapterId: Int32? = nil) {
        open(.reciter(reciter))
        recordingLink = RecordingLink(destination: current, provider: edition.provider, editionId: edition.id, chapterId: chapterId)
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
            case .recentlyPlayed: return String(localized: "History")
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
}
