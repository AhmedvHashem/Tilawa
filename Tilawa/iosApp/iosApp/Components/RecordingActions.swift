import Shared
import SwiftUI

/// Context and `⋯` menu actions for a recording anywhere in the app.
struct RecordingActions: View {
    let recording: SurahRecording
    var collectionId: String? = nil
    /// The row's own item, for a saved surah the catalog no longer lists.
    var item: QueueItem? = nil
    let play: (() -> Void)?
    var showsPlayAction: Bool = true
    var showsQueueInsertion: Bool = true
    var showsNavigationLinks: Bool = true
    var moveUp: (() -> Void)? = nil
    var moveDown: (() -> Void)? = nil
    var removeFromHistory: (() -> Void)? = nil

    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback

    var body: some View {
        let reciter = catalog.reciter(of: recording)
        let edition = catalog.edition(of: recording)
        let queueItem = item ?? catalog.item(for: recording)

        if showsPlayAction {
            Button {
                play?()
            } label: {
                Label("Play", systemImage: "play")
            }
            .disabled(play == nil)
        }

        if showsQueueInsertion {
            Button {
                if let queueItem { playback.enqueue(queueItem, next: true) }
            } label: {
                Label("Play Next", systemImage: "text.line.first.and.arrowtriangle.forward")
            }
            .disabled(queueItem == nil)

            Button {
                if let queueItem { playback.enqueue(queueItem) }
            } label: {
                Label("Add to Queue", systemImage: "text.badge.plus")
            }
            .disabled(queueItem == nil)
        }

        if (showsPlayAction || showsQueueInsertion) && showsNavigationLinks {
            Divider()
        }

        if showsNavigationLinks {
            Button {
                if let reciter { navigator.openReciter(reciter) }
            } label: {
                Label("Go to Reciter", systemImage: "person")
            }
            .disabled(reciter == nil)

            Button {
                if let edition, let reciter {
                    navigator.openRecording(edition, of: reciter, chapterId: recording.chapterId)
                }
            } label: {
                Label("Go to Recording", systemImage: "music.note")
            }
            .disabled(edition == nil || reciter == nil)
        }

        if showsPlayAction || showsQueueInsertion || showsNavigationLinks {
            Divider()
        }

        let isFav = userLibrary.isFavorite(recording)
        Button {
            userLibrary.toggleFavorite(recording)
        } label: {
            Label(
                isFav ? "Remove from Favorites" : "Add to Favorites",
                systemImage: isFav ? "star.slash" : "star"
            )
        }

        Menu {
            Button {
                navigator.newCollection(adding: recording)
            } label: {
                Label("New Collection…", systemImage: "plus")
            }

            if !userLibrary.userCollections.isEmpty {
                Divider()
                ForEach(userLibrary.userCollections, id: \.id) { collection in
                    let alreadyAdded = userLibrary.contains(recording, in: collection.id)
                    Button {
                        if alreadyAdded {
                            userLibrary.remove(recording, from: collection.id)
                        } else {
                            userLibrary.add(recording, to: collection.id)
                        }
                    } label: {
                        if alreadyAdded {
                            Label {
                                Text(verbatim: collection.name)
                            } icon: {
                                Image(systemName: "checkmark")
                            }
                        } else {
                            Text(verbatim: collection.name)
                        }
                    }
                }
            }
        } label: {
            Label("Add to Collection", systemImage: "rectangle.stack.badge.plus")
        }

        Divider()
        DownloadActions(key: TrackKey(recording))

        if let collectionId, collectionId != userLibrary.favorites.id {
            Divider()
            Button(role: .destructive) {
                userLibrary.remove(recording, from: collectionId)
            } label: {
                Label("Remove from Collection", systemImage: "trash")
            }
        }

        if moveUp != nil || moveDown != nil {
            Divider()
            if let moveUp {
                Button {
                    moveUp()
                } label: {
                    Label("Move Up", systemImage: "arrow.up")
                }
            }
            if let moveDown {
                Button {
                    moveDown()
                } label: {
                    Label("Move Down", systemImage: "arrow.down")
                }
            }
        }

        if let removeFromHistory {
            Divider()
            Button(role: .destructive) {
                removeFromHistory()
            } label: {
                Label("Remove from History", systemImage: "trash")
            }
        }
    }
}
