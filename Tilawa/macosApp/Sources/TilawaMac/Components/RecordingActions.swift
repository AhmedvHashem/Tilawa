import Shared
import SwiftUI

/// What can be done with one recording, wherever it is listed.
struct RecordingActions: View {
    let recording: SurahRecording
    /// The collection this row belongs to, which offers removal from it.
    var collectionId: String? = nil
    /// The row's own item, for a saved surah the catalog no longer lists.
    var item: QueueItem? = nil
    let play: (() -> Void)?
    var showsQueueInsertion = true

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback

    var body: some View {
        if recording.importId != nil {
            ImportActions(recording: recording, collectionId: collectionId, play: play, showsQueueInsertion: showsQueueInsertion)
        } else {
            catalogActions
        }
    }

    @ViewBuilder
    private var catalogActions: some View {
        let reciter = catalog.reciter(of: recording)
        let edition = catalog.edition(of: recording)
        let item = item ?? catalog.item(for: recording)
        Button("Play") { play?() }.disabled(play == nil)
        if showsQueueInsertion {
            Button("Play Next") {
                if let item { playback.enqueue(item, next: true) }
            }
            .disabled(item == nil)
            Button("Add to Queue") {
                if let item { playback.enqueue(item) }
            }
            .disabled(item == nil)
        }
        Divider()
        Button("Go to Reciter") {
            if let reciter { navigator.open(.reciter(reciter)) }
        }
        .disabled(reciter == nil)
        Button("Go to Recording") {
            if let edition, let reciter { navigator.openRecording(edition, of: reciter, chapterId: recording.chapterId) }
        }
        .disabled(edition == nil || reciter == nil)
        Divider()
        DownloadActions(recording: recording)
        Button(userLibrary.isFavorite(recording) ? "Remove from Favorites" : "Add to Favorites") {
            userLibrary.toggleFavorite(recording)
        }
        Menu("Add to Collection") {
            ForEach(userLibrary.userCollections, id: \.id) { collection in
                Button(collection.name) { userLibrary.add(recording, to: collection.id) }
                    .disabled(userLibrary.contains(recording, in: collection.id))
            }
            if !userLibrary.userCollections.isEmpty { Divider() }
            Button("New Collection…") { navigator.newCollection(adding: recording) }
        }
        if let collectionId, collectionId != userLibrary.favorites.id {
            Divider()
            Button("Remove from Collection") { userLibrary.remove(recording, from: collectionId) }
        }
    }
}
