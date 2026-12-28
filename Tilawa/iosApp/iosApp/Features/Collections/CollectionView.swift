import Shared
import SwiftUI

/// Displays Favorites or a user-created collection, supporting playback, search filter,
/// swipe/menu removal, drag reordering, rename, and deletion.
struct CollectionView: View {
    let collectionId: String

    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent

    @State private var query = ""
    @State private var currentRecording: SurahRecording?
    @State private var confirmingDelete = false
    @State private var isReordering = false

    var body: some View {
        let activeCurrent = currentRecording ?? playback.currentRecordingValue
        Group {
            if let collection = userLibrary.collection(collectionId) {
                collectionBody(collection, activeCurrent: activeCurrent)
            } else {
                StateMessage(symbol: "questionmark.folder", title: "This collection no longer exists")
            }
        }
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }

    private func collectionBody(_ collection: RecitationCollection, activeCurrent: SurahRecording?) -> some View {
        let displayedItems = collection.isFavorites ? Array(collection.items.reversed()) : collection.items
        let playable = displayedItems.compactMap { catalog.item(for: $0.recording) }
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let reciters = collection.reciters.reversed().filter { catalog.matches($0, queryKey: queryKey) }
        let shownItems = displayedItems.enumerated().filter {
            catalog.matches($0.element.recording, queryKey: queryKey, queryNumber: queryNumber)
        }

        return List {
            if catalog.failure != nil {
                Section {
                    OfflineBanner()
                }
                .listRowInsets(EdgeInsets())
                .listRowBackground(Color.clear)
            }

            Section {
                heroHeader(collection, playable: playable)
            }
            .listRowInsets(EdgeInsets())
            .listRowBackground(Color.clear)

            if displayedItems.isEmpty && collection.reciters.isEmpty {
                Section {
                    StateMessage(
                        symbol: collection.isFavorites ? "star" : "rectangle.stack",
                        title: collection.isFavorites ? "No favorites yet" : "This collection is empty",
                        message: collection.isFavorites
                            ? "Use the star on a surah or a reciter to keep it here."
                            : "Add a surah from its ⋯ menu with Add to Collection."
                    )
                    .frame(minHeight: 240)
                }
                .listRowBackground(Color.clear)
            } else {
                if !reciters.isEmpty {
                    reciterSection {
                        FavoriteReciterStrip(reciters: reciters)
                    } header: {
                        Text("Reciters")
                    }
                }

                if shownItems.isEmpty && !query.isEmpty && reciters.isEmpty {
                    Section {
                        StateMessage(
                            symbol: "magnifyingglass",
                            title: collection.isFavorites ? "No favorite matches “\(query)”" : "No recitation matches “\(query)”"
                        )
                        .frame(minHeight: 200)
                    }
                    .listRowBackground(Color.clear)
                } else if !shownItems.isEmpty {
                    Section {
                        ForEach(shownItems, id: \.element.recording) { offset, entry in
                            collectionSurahRow(
                                entry: entry,
                                offset: offset,
                                displayedItems: displayedItems,
                                collection: collection,
                                playable: playable,
                                activeCurrent: activeCurrent
                            )
                            .moveDisabled(!query.isEmpty)
                            .deleteDisabled(isReordering)
                            .swipeActions(edge: .trailing) {
                                Button(role: .destructive) {
                                    userLibrary.remove(entry.recording, from: collection.id)
                                } label: {
                                    Label("Remove", systemImage: "trash")
                                }
                                .tint(.red)
                            }
                        }
                        .onMove { source, destination in
                            guard query.isEmpty, let from = source.first else { return }
                            let target = destination > from ? destination - 1 : destination
                            guard displayedItems.indices.contains(from), displayedItems.indices.contains(target),
                                  from != target else { return }
                            move(displayedItems[from].recording, to: displayedItems[target].recording, in: collection.id)
                        }
                    } header: {
                        if collection.isFavorites || (query.isEmpty && displayedItems.count > 1) {
                            HStack {
                                if collection.isFavorites { Text("Surahs") }
                                Spacer()
                                if query.isEmpty && displayedItems.count > 1 {
                                    Button(isReordering ? "Done" : "Edit") {
                                        isReordering.toggle()
                                    }
                                    .textCase(nil)
                                }
                            }
                        }
                    }
                }
            }
        }
        .listStyle(.insetGrouped)
        .scrollContentBackground(.hidden)
        .background(Theme.background)
        .navigationTitle("")
        .navigationBarTitleDisplayMode(.inline)
        .searchable(
            text: $query,
            prompt: collection.isFavorites ? "Search favorites" : "Filter in collection"
        )
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                DownloadButton(
                    title: "Download this collection", detail: collection.title, items: playable,
                    unavailable: catalog.isLoaded ? collection.items.count - playable.count : 0
                ) { isComplete, open in
                    Button(
                        isComplete ? "Downloaded" : "Download",
                        systemImage: isComplete ? "checkmark.circle.fill" : "arrow.down.circle", action: open
                    )
                    .tint(isComplete ? accent : .primary)
                }
            }
            if !collection.isFavorites {
                ToolbarItem(placement: .topBarTrailing) {
                    Menu {
                        Button {
                            navigator.rename(collection)
                        } label: {
                            Label("Rename…", systemImage: "pencil")
                        }
                        Divider()
                        Button(role: .destructive) {
                            confirmingDelete = true
                        } label: {
                            Label("Delete…", systemImage: "trash")
                        }
                    } label: {
                        Image(systemName: "ellipsis")
                    }
                    .tint(.primary)
                    .accessibilityLabel("Collection actions")
                }
            }
        }
        .alert("Delete “\(collection.name)”?", isPresented: $confirmingDelete) {
            Button("Cancel", role: .cancel) {}
            Button("Delete Collection", role: .destructive) {
                let id = collection.id
                userLibrary.delete(id)
                navigator.didDeleteCollection(id)
            }
        } message: {
            Text(String(localized: "Its \(collection.items.count) recitations stay in History and Favorites. This can’t be undone.").localizedDigits)
        }
    }

    private func heroHeader(_ collection: RecitationCollection, playable: [QueueItem]) -> some View {
        VStack(spacing: 8) {
            OrnamentTile(surface: accent.opacity(0.10), ink: accent, size: 96) {
                Image(systemName: collection.isFavorites ? "star.fill" : "rectangle.stack")
                    .font(.largeTitle)
                    .foregroundStyle(accent)
            }

            if !collection.isFavorites {
                Text("Collection")
                    .font(.caption2.weight(.semibold))
                    .textCase(.uppercase)
                    .tracking(0.6)
                    .foregroundStyle(Theme.labelSecondary)
                    .padding(.top, 6)
            }
            Text(verbatim: collection.title)
                .font(.title.weight(.bold))
                .multilineTextAlignment(.center)
                .accessibilityAddTraits(.isHeader)

            Text(metadataText(collection))
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .multilineTextAlignment(.center)

            PillButton(title: "Play All", symbol: "play.fill", isPrimary: true) {
                playback.play(playable, title: collection.title)
            }
            .disabled(playable.isEmpty)
            .padding(.top, 8)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 10)
    }

    private func metadataText(_ collection: RecitationCollection) -> String {
        let count = collection.items.count
        let reciters = collection.isFavorites
            ? collection.reciters.count
            : Set(collection.items.map { CatalogKey(provider: $0.recording.provider, id: $0.recording.reciterId) }).count
        var parts = [
            String(localized: "\(count) recitations").localizedDigits,
            String(localized: "\(reciters) reciters").localizedDigits,
        ]
        if !collection.isFavorites && collection.updatedAtMs > 0 {
            parts.append(HistoryTimeFormatting.updatedLabel(milliseconds: collection.updatedAtMs))
        }
        return parts.joined(separator: " · ")
    }

    private func collectionSurahRow(
        entry: CollectionItem,
        offset: Int,
        displayedItems: [CollectionItem],
        collection: RecitationCollection,
        playable: [QueueItem],
        activeCurrent: SurahRecording?
    ) -> some View {
        let item = catalog.item(for: entry.recording)
        let isUnavailable = catalog.isLoaded && item == nil
        let play = { () -> Void in
            guard let item, let start = playable.firstIndex(of: item) else { return }
            playback.play(playable, startingAt: start, title: collection.title)
        }

        return SurahRow(
            recording: entry.recording,
            chapter: catalog.chapter(entry.recording.chapterId),
            subtitle: isUnavailable
                ? "\(String(localized: "Unavailable")) · \(entry.recording.displayReciterName)"
                : "\(catalog.reciterName(of: entry.recording)) · \(entry.recording.displayStyle)",
            isCurrent: activeCurrent.map { $0.sameTrack(other: entry.recording) } ?? false,
            isDimmed: isUnavailable,
            isAvailable: !isUnavailable,
            audioURL: item?.audioURL,
            namesRecording: true,
            showsReorderHandle: isReordering && query.isEmpty && displayedItems.count > 1,
            play: play
        ) {
            RecordingActions(
                recording: entry.recording,
                collectionId: collection.id,
                play: item != nil ? play : nil,
                moveUp: (query.isEmpty && offset > 0)
                    ? { move(entry.recording, to: displayedItems[offset - 1].recording, in: collection.id) }
                    : nil,
                moveDown: (query.isEmpty && offset + 1 < displayedItems.count)
                    ? { move(entry.recording, to: displayedItems[offset + 1].recording, in: collection.id) }
                    : nil
            )
        }
    }

    private func move(_ recording: SurahRecording, to target: SurahRecording, in id: String) {
        guard let stored = userLibrary.collection(id)?.items.map(\.recording),
              let source = stored.firstIndex(of: recording),
              let destination = stored.firstIndex(of: target) else { return }
        userLibrary.moveItem(in: id, from: source, to: destination)
    }
}
