import Shared
import SwiftUI

typealias CollectionItem = com.hashem.tilawa.domain.model.CollectionItem
typealias FavoriteReciter = com.hashem.tilawa.domain.model.FavoriteReciter
typealias RecitationCollection = com.hashem.tilawa.domain.model.RecitationCollection

/// One surah of one recording, as collections and downloads tell them apart.
struct TrackKey: Hashable {
    let provider: String
    let editionId: Int32
    let chapterId: Int32
}

extension TrackKey {
    init(_ recording: SurahRecording) {
        self.init(provider: recording.provider, editionId: recording.editionId, chapterId: recording.chapterId)
    }

    /// The imported recording this names, as `SurahRecording.importId` reads it.
    var importId: String? {
        let prefix = com.hashem.tilawa.domain.model.IMPORT_PROVIDER
        return provider.hasPrefix(prefix) ? String(provider.dropFirst(prefix.count)) : nil
    }
}

/// Favorites and the user's collections, updated immediately on the main actor
/// and serialized through `LibraryWriteQueue`.
@MainActor
final class UserLibrary: ObservableObject {
    @Published private(set) var collections: [RecitationCollection] = []

    private let library: api.QuranLibrary
    private var collectionsById: [String: RecitationCollection] = [:]
    private var trackKeysByCollection: [String: Set<TrackKey>] = [:]
    private var favoriteReciters: Set<CatalogKey> = []

    init(library: api.QuranLibrary) {
        self.library = library
        let initial = LibraryWriteQueue.sync { library.collections() }
        applyCollections(initial)
    }

    /// Reads the collections again after the core changed them itself, as deleting an import does.
    func reload() { applyCollections(LibraryWriteQueue.sync { library.collections() }) }

    private func applyCollections(_ raw: [RecitationCollection]) {
        let fav = raw.first { $0.isFavorites }
            ?? RecitationCollection(id: RecitationCollection.Companion.shared.FAVORITES_ID, name: "Favorites", items: [], updatedAtMs: 0, reciters: [])
        let updated = [fav] + raw.filter { !$0.isFavorites }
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

    private func updateCollection(id: String, userOnly: Bool = false, _ change: (RecitationCollection) -> RecitationCollection) {
        if userOnly && id == RecitationCollection.Companion.shared.FAVORITES_ID { return }
        guard let current = collectionsById[id] else { return }
        let updated = change(current)
        guard updated != current else { return }
        applyCollections(collections.map { $0.id == id ? updated : $0 })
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
        let now = nowMs
        if isFavorite(reciter) {
            updateCollection(id: favorites.id) { fav in
                fav.copy(
                    id: fav.id,
                    name: fav.name,
                    items: fav.items,
                    updatedAtMs: now,
                    reciters: fav.reciters.filter { !($0.provider == reciter.provider && $0.reciterId == reciter.id) }
                )
            }
            LibraryWriteQueue.async {
                _ = self.library.removeFavoriteReciter(provider: reciter.provider, reciterId: reciter.id, nowMs: now)
            }
        } else {
            updateCollection(id: favorites.id) { fav in
                if fav.reciters.contains(where: { $0.provider == reciter.provider && $0.reciterId == reciter.id }) {
                    return fav
                }
                let entry = FavoriteReciter(
                    reciterId: reciter.id,
                    name: reciter.name,
                    addedAtMs: now,
                    provider: reciter.provider,
                    arabicName: reciter.arabicName
                )
                return fav.copy(
                    id: fav.id,
                    name: fav.name,
                    items: fav.items,
                    updatedAtMs: now,
                    reciters: fav.reciters + [entry]
                )
            }
            LibraryWriteQueue.async {
                _ = self.library.addFavoriteReciter(
                    provider: reciter.provider,
                    reciterId: reciter.id,
                    name: reciter.name,
                    arabicName: reciter.arabicName,
                    nowMs: now
                )
            }
        }
    }

    /// Removes by provider and id, which works for a reciter that has left the catalog too.
    func removeFavoriteReciter(_ favorite: FavoriteReciter) {
        let now = nowMs
        updateCollection(id: favorites.id) { fav in
            fav.copy(
                id: fav.id,
                name: fav.name,
                items: fav.items,
                updatedAtMs: now,
                reciters: fav.reciters.filter { !($0.provider == favorite.provider && $0.reciterId == favorite.reciterId) }
            )
        }
        LibraryWriteQueue.async {
            _ = self.library.removeFavoriteReciter(provider: favorite.provider, reciterId: favorite.reciterId, nowMs: now)
        }
    }

    @discardableResult
    func create(named name: String) -> RecitationCollection? {
        let now = nowMs
        guard let created = LibraryWriteQueue.sync({ self.library.createCollection(name: name, nowMs: now) }) else {
            return nil
        }
        applyCollections(collections + [created])
        return created
    }

    func rename(_ id: String, to name: String) {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, id != RecitationCollection.Companion.shared.FAVORITES_ID else { return }
        let now = nowMs
        updateCollection(id: id, userOnly: true) {
            $0.copy(id: $0.id, name: trimmed, items: $0.items, updatedAtMs: now, reciters: $0.reciters)
        }
        LibraryWriteQueue.async {
            _ = self.library.renameCollection(id: id, name: name, nowMs: now)
        }
    }

    func delete(_ id: String) {
        guard id != RecitationCollection.Companion.shared.FAVORITES_ID, collectionsById[id] != nil else { return }
        applyCollections(collections.filter { $0.id != id })
        LibraryWriteQueue.async {
            _ = self.library.deleteCollection(id: id)
        }
    }

    func move(_ id: String, toIndex index: Int) {
        var users = collections.filter { !$0.isFavorites }
        guard let from = users.firstIndex(where: { $0.id == id }) else { return }
        let moved = users.remove(at: from)
        users.insert(moved, at: min(max(index, 0), users.count))
        applyCollections([favorites] + users)
        LibraryWriteQueue.async {
            _ = self.library.moveCollection(id: id, toIndex: Int32(index))
        }
    }

    func add(_ recording: SurahRecording, to id: String) {
        let now = nowMs
        updateCollection(id: id) { collection in
            if collection.items.contains(where: { $0.recording.sameTrack(other: recording) }) {
                return collection
            }
            let item = CollectionItem(recording: recording, addedAtMs: now)
            return collection.copy(
                id: collection.id,
                name: collection.name,
                items: collection.items + [item],
                updatedAtMs: now,
                reciters: collection.reciters
            )
        }
        LibraryWriteQueue.async {
            _ = self.library.addToCollection(id: id, recording: recording, nowMs: now)
        }
    }

    func remove(_ recording: SurahRecording, from id: String) {
        let now = nowMs
        updateCollection(id: id) { collection in
            collection.copy(
                id: collection.id,
                name: collection.name,
                items: collection.items.filter { !$0.recording.sameTrack(other: recording) },
                updatedAtMs: now,
                reciters: collection.reciters
            )
        }
        LibraryWriteQueue.async {
            _ = self.library.removeFromCollection(id: id, recording: recording, nowMs: now)
        }
    }

    func moveItem(in id: String, from: Int, to: Int) {
        let now = nowMs
        updateCollection(id: id) { collection in
            guard collection.items.indices.contains(from) else { return collection }
            var items = collection.items
            let moved = items.remove(at: from)
            items.insert(moved, at: min(max(to, 0), items.count))
            return collection.copy(
                id: collection.id,
                name: collection.name,
                items: items,
                updatedAtMs: now,
                reciters: collection.reciters
            )
        }
        LibraryWriteQueue.async {
            _ = self.library.moveCollectionItem(id: id, fromIndex: Int32(from), toIndex: Int32(to), nowMs: now)
        }
    }
}

extension RecitationCollection {
    /// The name to show. Favorites is named in the interface language; the
    /// stored name is used only for collections the listener named.
    var title: String { isFavorites ? String(localized: "Favorites") : name }
}
