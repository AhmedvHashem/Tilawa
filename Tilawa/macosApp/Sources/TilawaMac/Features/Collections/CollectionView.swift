import Shared
import SwiftUI

/// Favorites and user collections. Both keep a manual order, which dragging a
/// row changes; Favorites shows its stored order reversed, so a new favorite
/// lands at the top.
struct CollectionView: View {
    let collectionId: String
    let query: String

    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.tilawaAccent) private var accent
    @State private var currentRecording: SurahRecording?
    @State private var selection: SurahRecording?
    /// The row being dragged, while a reorder is in progress.
    @State private var dragging: SurahRecording?
    @StateObject private var lift = RowLift()

    private static let addedFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.setLocalizedDateFormatFromTemplate("MMMd")
        return formatter
    }()

    private static let updatedFormatter: RelativeDateTimeFormatter = {
        let formatter = RelativeDateTimeFormatter()
        formatter.dateTimeStyle = .named
        return formatter
    }()

    var body: some View {
        let activeCurrent = currentRecording ?? playback.currentRecordingValue
        Group {
            if let collection = userLibrary.collection(collectionId) {
                content(collection, activeCurrent: activeCurrent)
            } else {
                StateMessage(symbol: "questionmark.folder", title: "This collection no longer exists")
            }
        }
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }

    private func content(_ collection: RecitationCollection, activeCurrent: SurahRecording?) -> some View {
        // Favorites reads newest first; a user collection keeps its own order.
        let items = collection.isFavorites ? Array(collection.items.reversed()) : collection.items
        let playable = items.compactMap { catalog.item(for: $0.recording) }
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        // Only Favorites keeps reciters, newest first, above its recitations.
        let reciters = collection.reciters.reversed().filter { catalog.matches($0, queryKey: queryKey) }
        let now = Date()

        return ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                LibraryCatalogNotice()
                hero(collection, playable: playable, now: now)
                if items.isEmpty && collection.reciters.isEmpty {
                    StateMessage(
                        symbol: collection.isFavorites ? "star" : "rectangle.stack",
                        title: collection.isFavorites ? "No favorites yet" : "This collection is empty",
                        message: collection.isFavorites
                            ? "Use the star on any surah or reciter."
                            : "Use ⋯ on any surah and choose Add to Collection."
                    )
                    .frame(height: 240)
                } else {
                    if !reciters.isEmpty {
                        VStack(alignment: .leading, spacing: 10) {
                            SectionHeading(title: "Reciters", detail: reciters.count.formatted(), size: 13)
                            LazyVGrid(columns: [GridItem(.flexible(), spacing: 12), GridItem(.flexible())], spacing: 12) {
                                ForEach(reciters, id: \.self) { FavoriteReciterTile(favorite: $0) }
                            }
                        }
                    }
                    if !items.isEmpty {
                        if collection.isFavorites {
                            SectionHeading(title: "Recitations", detail: items.count.formatted(), size: 13)
                                .padding(.bottom, -14)
                        }
                        list(
                            collection,
                            items: items,
                            playable: playable,
                            activeCurrent: activeCurrent,
                            queryKey: queryKey,
                            queryNumber: queryNumber,
                            now: now
                        )
                    }
                }
            }
            .padding(.horizontal, 32)
            .padding(.top, 26)
            .padding(.bottom, 32)
        }
    }

    private func hero(_ collection: RecitationCollection, playable: [QueueItem], now: Date) -> some View {
        HStack(alignment: .bottom, spacing: 20) {
            if collection.isFavorites {
                OrnamentTile(surface: accent.opacity(0.10), ink: accent) {
                    Image(systemName: "star.fill").font(.system(size: 44)).foregroundStyle(accent)
                }
            } else {
                OrnamentTile {
                    Image(systemName: "rectangle.stack").font(.system(size: 40)).foregroundStyle(Theme.ornamentBorder)
                }
            }

            VStack(alignment: .leading, spacing: 9) {
                Text(collection.isFavorites ? "Pinned collection" : "Collection")
                    .font(.system(size: 11, weight: .semibold))
                    .textCase(.uppercase)
                    .kerning(0.6)
                    .foregroundStyle(Theme.labelSecondary)
                Text(collection.title)
                    .font(.system(size: 30, weight: .bold))

                    .accessibilityAddTraits(.isHeader)
                Text(metadata(collection, now: now))
                    .font(.system(size: 12.5))
                    .foregroundStyle(Theme.labelSecondary)
                HStack(spacing: 9) {
                    PillButton(title: "Play All", symbol: "play.fill", isPrimary: true) { playback.play(playable) }
                        .disabled(playable.isEmpty)
                    DownloadButton()
                }
                .padding(.top, 5)
            }
            .padding(.bottom, 4)
        }
    }

    private func metadata(_ collection: RecitationCollection, now: Date) -> String {
        let count = collection.items.count
        let reciters = Set(collection.items.map { CatalogKey(provider: $0.recording.provider, id: $0.recording.reciterId) }).count
        var parts = [
            String(localized: "\(count) recitations"),
            String(localized: "\(reciters) reciters"),
        ]
        if !collection.isFavorites, collection.updatedAtMs > 0 {
            let relative = Self.updatedFormatter.localizedString(for: Date(milliseconds: collection.updatedAtMs), relativeTo: now)
            parts.append(String(localized: "updated \(relative)"))
        }
        return parts.joined(separator: " · ")
    }

    private func list(
        _ collection: RecitationCollection,
        items: [CollectionItem],
        playable: [QueueItem],
        activeCurrent: SurahRecording?,
        queryKey: String,
        queryNumber: Int32?,
        now: Date
    ) -> some View {
        // The order on screen, read fresh: the drag keeps the closure it started with.
        let order = { () -> [SurahRecording] in
            let stored = userLibrary.collection(collection.id)?.items.map(\.recording) ?? []
            return collection.isFavorites ? stored.reversed() : stored
        }
        let calendar = Calendar.current
        let shown = items.enumerated().filter { catalog.matches($0.element.recording, queryKey: queryKey, queryNumber: queryNumber) }
        let lastRecording = shown.last?.element.recording
        return LazyVStack(spacing: 0) {
            ForEach(shown, id: \.element.recording) { offset, entry in
                row(
                    entry,
                    at: offset,
                    of: items,
                    in: collection,
                    playable: playable,
                    isCurrent: activeCurrent.map { $0.sameTrack(other: entry.recording) } ?? false,
                    addedText: collection.isFavorites ? addedLabel(entry.addedAtMs, now: now, calendar: calendar) : nil
                )
                .reorderable(entry.recording, order: order, isEnabled: query.isEmpty,
                             dragging: $dragging, lift: lift) { from, to in
                    move(from, to: to, in: collection.id)
                }
                .rowDivider(entry.recording != lastRecording)
            }
        }
        .card()
        .liftedRow(lift) {
            if let offset = items.firstIndex(where: { $0.recording == dragging }) {
                row(
                    items[offset],
                    at: offset,
                    of: items,
                    in: collection,
                    playable: playable,
                    isCurrent: activeCurrent.map { $0.sameTrack(other: items[offset].recording) } ?? false,
                    addedText: collection.isFavorites ? addedLabel(items[offset].addedAtMs, now: now, calendar: calendar) : nil
                )
            }
        }
        .onChange(of: dragging) { if let recording = $0 { selection = recording } }
    }

    @ViewBuilder
    private func row(
        _ entry: CollectionItem,
        at offset: Int,
        of items: [CollectionItem],
        in collection: RecitationCollection,
        playable: [QueueItem],
        isCurrent: Bool,
        addedText: String?
    ) -> some View {
        if let chapter = catalog.chapter(entry.recording.chapterId) {
            let item = catalog.item(for: entry.recording)
            let play = { () -> Void in
                guard let item, let start = playable.firstIndex(of: item) else { return }
                playback.play(playable, startingAt: start)
            }
            SurahRow(
                recording: entry.recording,
                showsDragHandle: query.isEmpty,
                linksToRecording: true,
                chapter: chapter,
                isCurrent: isCurrent,
                isSelected: selection == entry.recording,
                isAvailable: item != nil,
                audio: item?.audioURL,
                titleWidth: 240,
                select: { selection = entry.recording },
                play: play
            ) {
                RecordingColumns(recording: entry.recording, isAvailable: item != nil)
            } trailing: {
                if let addedText {
                    Text(addedText)
                        .font(.system(size: 11))
                        .foregroundStyle(Theme.labelSecondary)
                        .lineLimit(1)
                        .frame(width: SurahColumns.added, alignment: .trailing)
                }
            } actions: {
                RecordingActions(recording: entry.recording, collectionId: collection.id, play: item == nil ? nil : play)
                // The keyboard and VoiceOver path for reordering; dragging is the pointer one.
                Divider()
                Button("Move Up") { move(entry.recording, to: items[offset - 1].recording, in: collection.id) }
                    .disabled(offset == 0)
                Button("Move Down") { move(entry.recording, to: items[offset + 1].recording, in: collection.id) }
                    .disabled(offset == items.count - 1)
            }
        }
    }

    /// Moves `recording` into `target`'s place. Indexes are looked up in the
    /// stored order, so this works for Favorites' reversed view as well.
    private func move(_ recording: SurahRecording, to target: SurahRecording, in id: String) {
        guard let stored = userLibrary.collection(id)?.items.map(\.recording),
              let source = stored.firstIndex(of: recording), let destination = stored.firstIndex(of: target) else { return }
        userLibrary.moveItem(in: id, from: source, to: destination)
    }

    private func addedLabel(_ milliseconds: Int64, now: Date, calendar: Calendar) -> String {
        let date = Date(milliseconds: milliseconds)
        if calendar.isDateInToday(date) { return String(localized: "Today") }
        if calendar.isDateInYesterday(date) { return String(localized: "Yesterday") }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 { return String(localized: "\(days) days ago") }
        return Self.addedFormatter.string(from: date)
    }
}

/// A favorite reciter in Favorites: opens their page, and the star removes
/// them. One that has left the catalog keeps its saved name.
struct FavoriteReciterTile: View {
    let favorite: FavoriteReciter

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent
    @State private var isHovered = false

    var body: some View {
        let reciter = catalog.reciter(of: favorite)
        Button {
            if let reciter { navigator.open(.reciter(reciter)) }
        } label: {
            HStack(spacing: 12) {
                ReciterTile(
                    artworkName: reciter?.artworkName ?? favorite.artworkName,
                    size: 48, fontSize: 20, radius: 10
                )
                VStack(alignment: .leading, spacing: 3) {
                    Text(reciter?.displayName ?? favorite.displayName)
                        .font(.system(size: 13, weight: .semibold))
                    if let reciter {
                        Text(catalog.editions(of: reciter).map(\.displayStyle).uniqued.joined(separator: " · "))
                            .font(.system(size: 11))
                            .foregroundStyle(Theme.labelSecondary)
                    } else {
                        Text("Unavailable").font(.system(size: 11)).foregroundStyle(Theme.labelSecondary)
                    }
                }
                .lineLimit(1)
                Spacer(minLength: 36)
            }
            .padding(10)
            .card(raised: isHovered && reciter != nil)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressFeedback(.card))
        .disabled(reciter == nil)
        .overlay(alignment: .trailing) {
            Button {
                withAnimation(reduceMotion ? nil : .snappy(duration: 0.25)) { userLibrary.removeFavoriteReciter(favorite) }
            } label: {
                Image(systemName: "star.fill")
                    .font(.system(size: 12))
                    .foregroundStyle(accent)
                    .frame(width: 28, height: 28)
                    .contentShape(Rectangle())
            }
            .buttonStyle(PressFeedback(.favorite))
            .padding(.trailing, 8)
            .help("Remove from Favorites")
            .accessibilityLabel("Remove \(reciter?.displayName ?? favorite.displayName) from Favorites")
        }
        .onHover { isHovered = $0 }
        .accessibilityLabel(reciter?.displayName ?? String(localized: "\(favorite.displayName), unavailable"))

        .accessibilityHint("Show this reciter’s recordings")
    }
}

/// A saved recitation's reciter, riwayah and recording, as Favorites and
/// collections list them.
struct RecordingColumns: View {
    let recording: SurahRecording
    let isAvailable: Bool

    @EnvironmentObject private var catalog: Catalog

    var body: some View {
        // The surah column takes its room first; the reciter keeps enough to read.
        ReciterName(recording: recording)
            .font(.system(size: 12))
            .foregroundStyle(Theme.labelSecondary)
            .frame(minWidth: 60, maxWidth: .infinity, alignment: .leading)
        Text(catalog.riwayahShortName(of: recording))
            .font(.system(size: 12))
            .foregroundStyle(Theme.labelSecondary)
            .lineLimit(1)
            .frame(width: SurahColumns.riwayah, alignment: .leading)
        Group {
            if isAvailable {
                RecordingName(recording: recording)
            } else {
                Text("Unavailable")
            }
        }
        .font(.system(size: 12))
        .foregroundStyle(Theme.labelSecondary)
        .lineLimit(1)
        .frame(width: SurahColumns.recording, alignment: .leading)
    }
}
