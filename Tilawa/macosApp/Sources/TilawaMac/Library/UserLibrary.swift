import Shared
import SwiftUI

/// Listening history. The shared core owns the document and its rules; this
/// republishes it for SwiftUI after every change. Apart from the collections
/// because playback saves progress every 10 seconds, and only History
/// shows it: every row's heart and menu watch the collections.
@MainActor
final class ListeningHistory: ObservableObject {
    @Published private(set) var sessions: [ListeningSession] = []

    private let library: QuranLibrary

    init(library: QuranLibrary) {
        self.library = library
        sessions = library.sessions()
    }

    func record(_ recording: SurahRecording, positionMs: Int64, durationMs: Int64, ayah: Int32?) {
        library.recordSession(
            recording: recording,
            positionMs: positionMs,
            durationMs: durationMs,
            ayah: ayah.map { KotlinInt(int: $0) },
            playedAtMs: Int64(Date().timeIntervalSince1970 * 1000)
        )
        sessions = library.sessions()
    }

    func remove(_ session: ListeningSession) {
        library.removeSession(recording: session.recording)
        sessions = library.sessions()
    }

    func clearHistory() {
        library.clearHistory()
        sessions = []
    }
}

private struct TrackKey: Hashable {
    let provider: String
    let editionId: Int32
    let chapterId: Int32

    init(_ recording: SurahRecording) {
        self.provider = recording.provider
        self.editionId = recording.editionId
        self.chapterId = recording.chapterId
    }
}

/// Favorites and the user's collections, republished for SwiftUI after every change.
@MainActor
final class UserLibrary: ObservableObject {
    @Published private(set) var collections: [RecitationCollection] = []

    private let library: QuranLibrary
    private var collectionsById: [String: RecitationCollection] = [:]
    private var trackKeysByCollection: [String: Set<TrackKey>] = [:]
    private var favoriteReciters: Set<CatalogKey> = []

    init(library: QuranLibrary) {
        self.library = library
        reload()
    }

    private func reload() {
        let updated = library.collections()
        var byId: [String: RecitationCollection] = [:]
        var tracks: [String: Set<TrackKey>] = [:]
        byId.reserveCapacity(updated.count)
        tracks.reserveCapacity(updated.count)
        for collection in updated {
            byId[collection.id] = collection
            tracks[collection.id] = Set(collection.items.map { TrackKey($0.recording) })
        }
        collectionsById = byId
        trackKeysByCollection = tracks
        favoriteReciters = Set((updated.first?.reciters ?? []).map {
            CatalogKey(provider: $0.provider, id: $0.reciterId)
        })
        collections = updated
    }

    private var nowMs: Int64 { Int64(Date().timeIntervalSince1970 * 1000) }

    var favorites: RecitationCollection { collections[0] }
    var userCollections: ArraySlice<RecitationCollection> { collections.dropFirst() }

    func collection(_ id: String) -> RecitationCollection? { collectionsById[id] }

    func contains(_ recording: SurahRecording, in collectionId: String) -> Bool {
        trackKeysByCollection[collectionId]?.contains(TrackKey(recording)) ?? false
    }

    func isFavorite(_ recording: SurahRecording) -> Bool { contains(recording, in: favorites.id) }

    func toggleFavorite(_ recording: SurahRecording) {
        isFavorite(recording) ? remove(recording, from: favorites.id) : add(recording, to: favorites.id)
    }

    /// Favorites also keeps reciters.
    func isFavorite(_ reciter: Reciter) -> Bool {
        favoriteReciters.contains(CatalogKey(provider: reciter.provider, id: reciter.id))
    }

    func toggleFavorite(_ reciter: Reciter) {
        if isFavorite(reciter) {
            library.removeFavoriteReciter(provider: reciter.provider, reciterId: reciter.id, nowMs: nowMs)
        } else {
            library.addFavoriteReciter(provider: reciter.provider, reciterId: reciter.id, name: reciter.name, arabicName: reciter.arabicName, nowMs: nowMs)
        }
        reload()
    }

    /// Removes by provider and id, which works for a reciter that has left the catalog too.
    func removeFavoriteReciter(_ favorite: FavoriteReciter) {
        library.removeFavoriteReciter(provider: favorite.provider, reciterId: favorite.reciterId, nowMs: nowMs)
        reload()
    }

    @discardableResult
    func create(named name: String) -> RecitationCollection? {
        defer { reload() }
        return library.createCollection(name: name, nowMs: nowMs)
    }

    func rename(_ id: String, to name: String) {
        library.renameCollection(id: id, name: name, nowMs: nowMs)
        reload()
    }

    func delete(_ id: String) {
        library.deleteCollection(id: id)
        reload()
    }

    func move(_ id: String, toIndex index: Int) {
        library.moveCollection(id: id, toIndex: Int32(index))
        reload()
    }

    func add(_ recording: SurahRecording, to id: String) {
        library.addToCollection(id: id, recording: recording, nowMs: nowMs)
        reload()
    }

    func remove(_ recording: SurahRecording, from id: String) {
        library.removeFromCollection(id: id, recording: recording, nowMs: nowMs)
        reload()
    }

    func moveItem(in id: String, from: Int, to: Int) {
        library.moveCollectionItem(id: id, fromIndex: Int32(from), toIndex: Int32(to), nowMs: nowMs)
        reload()
    }
}

extension RecitationCollection {
    /// The name to show. Favorites is named in the interface language; the
    /// stored name is used only for collections the listener named.
    var title: String { isFavorites ? String(localized: "Favorites") : name }
}
