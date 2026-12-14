import Shared
import SwiftUI

/// What can be done with one recording, wherever it is listed.
struct RecordingActions: View {
    let recording: SurahRecording
    /// The collection this row belongs to, which offers removal from it.
    var collectionId: String? = nil
    let play: (() -> Void)?
    var showsQueueInsertion = true

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback

    var body: some View {
        let reciter = catalog.reciter(of: recording)
        let edition = catalog.edition(of: recording)
        Button("Play") { play?() }.disabled(play == nil)
        if showsQueueInsertion {
            let item = catalog.item(for: recording)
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
