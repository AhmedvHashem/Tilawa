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
    @Environment(\.tilawaAccentChoice) private var accentChoice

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
                    Section("Reciters") {
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 14) {
                                ForEach(reciters, id: \.self) { favorite in
                                    favoriteReciterCard(favorite)
                                }
                            }
                            .padding(.vertical, 6)
                        }
                    }
                    .listRowBackground(Color.clear)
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
                            .deleteDisabled(isReordering)
                            .swipeActions(edge: .trailing) {
                                Button(role: .destructive) {
                                    userLibrary.remove(entry.recording, from: collection.id)
                                } label: {
                                    Label("Remove", systemImage: "trash")
                                }
                            }
                        }
                        .onMove { source, destination in
                            guard query.isEmpty else { return }
                            var reordered = displayedItems
                            reordered.move(fromOffsets: source, toOffset: destination)
                            if let fromDisplayed = source.first {
                                let movedRecording = displayedItems[fromDisplayed].recording
                                if let newDisplayIndex = reordered.firstIndex(where: { $0.recording == movedRecording }) {
                                    let targetStoredIndex = collection.isFavorites
                                        ? (displayedItems.count - 1 - newDisplayIndex)
                                        : newDisplayIndex
                                    let fromStoredIndex = collection.isFavorites
                                        ? (displayedItems.count - 1 - fromDisplayed)
                                        : fromDisplayed
                                    userLibrary.moveItem(in: collection.id, from: fromStoredIndex, to: targetStoredIndex)
                                }
                            }
                        }
                    } header: {
                        HStack {
                            Text(collection.isFavorites ? "Surahs" : "Recitations")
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
        .listStyle(.insetGrouped)
        .environment(\.editMode, .constant(isReordering && query.isEmpty ? .active : .inactive))
        .navigationTitle("")
        .navigationBarTitleDisplayMode(.inline)
        .searchable(
            text: $query,
            prompt: collection.isFavorites ? "Search favorites" : "Filter in collection"
        )
        .toolbar {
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

            Text(collection.isFavorites ? "Pinned collection" : "Collection")
                .font(.caption2.weight(.semibold))
                .textCase(.uppercase)
                .tracking(0.6)
                .foregroundStyle(Theme.labelSecondary)
                .padding(.top, 6)

            Text(verbatim: collection.title)
                .font(.title.weight(.bold))
                .multilineTextAlignment(.center)
                .accessibilityAddTraits(.isHeader)

            Text(metadataText(collection))
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .multilineTextAlignment(.center)

            HStack(spacing: 12) {
                PillButton(title: "Play All", symbol: "play.fill", isPrimary: true) {
                    playback.play(playable, title: collection.title)
                }
                .disabled(playable.isEmpty)

                GlassCircleIconButton(systemName: "arrow.down.circle", label: "Download", size: 46) {}
                    .disabled(true)
                    .opacity(0.45)
            }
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

    private func favoriteReciterCard(_ favorite: FavoriteReciter) -> some View {
        let reciter = catalog.reciter(of: favorite)
        let isUnavailable = catalog.isLoaded && reciter == nil
        return VStack(spacing: 7) {
            ZStack(alignment: .topTrailing) {
                Button {
                    if let reciter { navigator.openReciter(reciter) }
                } label: {
                    ReciterTile(
                        artworkName: reciter?.artworkName ?? favorite.arabicName ?? favorite.name,
                        size: 100,
                        fontSize: 32,
                        radius: 18
                    )
                    .opacity(isUnavailable ? 0.6 : 1)
                }
                .buttonStyle(.plain)
                .disabled(reciter == nil)
                .accessibilityLabel(favorite.displayName)
                .accessibilityHint(reciter != nil ? Text("Show this reciter’s recordings") : Text(verbatim: ""))

                Button {
                    TilawaHaptics.impact(.light)
                    userLibrary.removeFavoriteReciter(favorite)
                } label: {
                    Image(systemName: "star.fill")
                        .font(.caption)
                        .foregroundStyle(accentChoice.darkStageColor)
                        .frame(width: 28, height: 28)
                        .background(.black.opacity(0.55), in: Circle())
                        .padding(6)
                        .frame(minWidth: 44, minHeight: 44, alignment: .topTrailing)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(String(localized: "Remove \(favorite.displayName) from Favorites"))
            }

            Button {
                if let reciter { navigator.openReciter(reciter) }
            } label: {
                Text(favorite.displayName)
                    .font(.footnote.weight(.medium))
                    .foregroundStyle(isUnavailable ? Theme.labelSecondary : .primary)
                    .lineLimit(1)
                    .frame(width: 100)
            }
            .buttonStyle(.plain)
            .disabled(reciter == nil)
        }
        .contextMenu {
            if let reciter {
                Button {
                    navigator.openReciter(reciter)
                } label: {
                    Label("Go to Reciter", systemImage: "person")
                }
            }
            Button(role: .destructive) {
                userLibrary.removeFavoriteReciter(favorite)
            } label: {
                Label("Remove from Favorites", systemImage: "star.slash")
            }
        }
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
            showsDuration: item != nil,
            audioURL: item?.audioURL,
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
