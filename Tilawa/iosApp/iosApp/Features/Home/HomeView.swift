import Combine
import Shared
import SwiftUI

/// Landing screen: Recently played, Favorites, and Featured reciters.
/// On first launch with no history or favorites, Featured reciters lead as the catalog grid.
struct HomeView: View {
    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.listeningHistory) private var history
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass

    @State private var sessions: [ListeningSession] = []
    @State private var current: SurahRecording?

    private static let recentLimit = 3
    private static let favoriteSurahLimit = 3
    private static let favoriteReciterLimit = 4

    private var gridColumns: [GridItem] {
        horizontalSizeClass == .regular
            ? [GridItem(.adaptive(minimum: 170, maximum: 220), spacing: 14)]
            : [GridItem(.flexible(), spacing: 12), GridItem(.flexible(), spacing: 12)]
    }

    var body: some View {
        let favorites = userLibrary.favorites
        let hasPersonalContent = !sessions.isEmpty
            || !favorites.items.isEmpty
            || !favorites.reciters.isEmpty

        Group {
            if !catalog.isLoaded && catalog.failure != nil && !hasPersonalContent {
                StateMessage(
                    symbol: "wifi.exclamationmark",
                    title: "Couldn’t reach the catalog",
                    message: "Check your connection and try again.",
                    actionTitle: "Try Again"
                ) {
                    Task { await catalog.load() }
                }
            } else if !catalog.isLoaded && catalog.isLoading && !hasPersonalContent {
                ScrollView {
                    RecitersSkeletonGrid(columns: gridColumns)
                        .padding(.horizontal, 16)
                        .padding(.top, 12)
                }
                .background(Theme.background)
            } else if hasPersonalContent {
                List {
                    if catalog.failure != nil {
                        OfflineBanner()
                            .listRowInsets(EdgeInsets())
                            .listRowBackground(Color.clear)
                    }
                    if !sessions.isEmpty {
                        recentlyPlayedSection(Array(sessions.prefix(Self.recentLimit)))
                    }
                    favoritesSection(favorites)
                    if catalog.isLoaded && !catalog.featuredReciters.isEmpty {
                        reciterSection { featuredStrip } header: { EmptyView() }
                    }
                }
                .listStyle(.insetGrouped)
                .scrollContentBackground(.hidden)
                .background(Theme.background)
                .listSectionSpacing(24)
            } else if catalog.isLoaded && !catalog.featuredReciters.isEmpty {
                ScrollView {
                    VStack(alignment: .leading, spacing: 14) {
                        SectionHeading(title: "Featured reciters", detail: catalog.featuredReciters.count.localizedString)
                        LazyVGrid(columns: gridColumns, spacing: 12) {
                            ForEach(catalog.featuredReciters, id: \.self) { reciter in
                                ReciterCard(reciter: reciter)
                            }
                        }
                    }
                    .padding(.horizontal, 16)
                    .padding(.top, 10)
                    .padding(.bottom, 28)
                }
                .background(Theme.background)
            }
        }
        .navigationTitle("Home")
        .onAppear {
            sessions = history?.sessions ?? []
            current = playback.currentRecordingValue
        }
        .onReceive(history?.$sessions.eraseToAnyPublisher() ?? Empty().eraseToAnyPublisher()) { updated in
            sessions = updated
        }
        .onReceive(playback.currentRecordingPublisher) { updated in
            current = updated
        }
    }

    // MARK: - Sections

    private func sectionHeader(
        _ title: LocalizedStringKey,
        detail: String? = nil,
        actionTitle: LocalizedStringKey,
        action: @escaping () -> Void
    ) -> some View {
        HStack(alignment: .firstTextBaseline) {
            SectionHeading(title: title, detail: detail)
                .foregroundStyle(Color(uiColor: .label))
            Spacer()
            Button(actionTitle, action: action)
                .font(.subheadline.weight(.medium))
                .foregroundStyle(accent)
        }
        .textCase(nil)
    }

    private func recentlyPlayedSection(_ recent: [ListeningSession]) -> some View {
        let now = Date()
        return Section {
            ForEach(recent, id: \.recording) { session in
                let item = catalog.item(for: session.recording)
                let isUnavailable = catalog.isLoaded && item == nil
                let resume = { playback.resume(session, in: catalog) }
                SurahRow(
                    recording: session.recording,
                    chapter: catalog.chapter(session.recording.chapterId),
                    subtitle: catalog.reciterName(of: session.recording),
                    isCurrent: current?.sameTrack(other: session.recording) ?? false,
                    isDimmed: isUnavailable,
                    isAvailable: !isUnavailable,
                    trailingText: HistoryTimeFormatting.timeLabel(for: Date(milliseconds: session.lastPlayedAtMs), now: now),
                    showsMoreButton: true,
                    namesRecording: true,
                    play: resume
                ) {
                    RecordingActions(
                        recording: session.recording,
                        play: item != nil ? resume : nil,
                        removeFromHistory: { history?.remove(session) }
                    )
                }
            }
        } header: {
            sectionHeader("Recently played", actionTitle: "History") {
                navigator.openHistory()
            }
        }
    }

    @ViewBuilder
    private func favoritesSection(_ favorites: RecitationCollection) -> some View {
        let items = Array(favorites.items.reversed())
        let reciters = Array(favorites.reciters.reversed().prefix(Self.favoriteReciterLimit))
        let heading = sectionHeader("Favorites", actionTitle: "See all") {
            navigator.openCollection(favorites.id)
        }

        Group {
            if !items.isEmpty {
                Section {
                    let playable = items.compactMap { catalog.item(for: $0.recording) }
                    ForEach(items.prefix(Self.favoriteSurahLimit), id: \.recording) { entry in
                        let item = catalog.item(for: entry.recording)
                        let isUnavailable = catalog.isLoaded && item == nil
                        let play = { () -> Void in
                            guard let item, let start = playable.firstIndex(of: item) else { return }
                            playback.play(playable, startingAt: start, title: favorites.title)
                        }
                        SurahRow(
                            recording: entry.recording,
                            chapter: catalog.chapter(entry.recording.chapterId),
                            subtitle: "\(catalog.reciterName(of: entry.recording)) · \(entry.recording.displayStyle)",
                            isCurrent: current?.sameTrack(other: entry.recording) ?? false,
                            isDimmed: isUnavailable,
                            isAvailable: !isUnavailable,
                            audioURL: item?.audioURL,
                            namesRecording: true,
                            play: play
                        ) {
                            RecordingActions(
                                recording: entry.recording,
                                collectionId: favorites.id,
                                play: item == nil ? nil : play
                            )
                        }
                    }
                } header: {
                    VStack(alignment: .leading, spacing: 12) {
                        heading
                        favoriteHeading("Surahs", count: items.count)
                    }
                }
            }
            if !reciters.isEmpty {
                reciterSection {
                    FavoriteReciterStrip(reciters: reciters)
                } header: {
                    VStack(alignment: .leading, spacing: 12) {
                        if items.isEmpty { heading }
                        favoriteHeading("Reciters", count: favorites.reciters.count)
                    }
                }
            }
        }
    }

    private func favoriteHeading(_ title: LocalizedStringKey, count: Int) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Text(title)
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(Theme.labelSecondary)
            Text(count.localizedString)
                .font(.footnote.monospacedDigit())
                .foregroundStyle(Theme.labelTertiary)
        }
        .textCase(nil)
    }

    private var featuredStrip: some View {
        let featured = catalog.featuredReciters
        return VStack(alignment: .leading, spacing: 12) {
            sectionHeader("Featured reciters", detail: featured.count.localizedString, actionTitle: "See all") {
                navigator.showTab(.reciters)
            }
            .padding(.horizontal, 16)
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 12) {
                    ForEach(featured, id: \.self) { reciter in
                        FeaturedReciterStripCard(reciter: reciter)
                    }
                }
            }
            .scrollClipDisabled()
            .contentMargins(.horizontal, 16, for: .scrollContent)
        }
    }
}

private struct FeaturedReciterStripCard: View {
    let reciter: Reciter
    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback
    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        let isFav = userLibrary.isFavorite(reciter)
        let hasSync = catalog.hasSync(of: reciter)

        let open = { navigator.openReciter(reciter) }
        let toggle = { userLibrary.toggleFavorite(reciter) }
        let play = catalog.preferredEdition(of: reciter).flatMap { edition -> (() -> Void)? in
            guard edition.availableSurahCount > 0 else { return nil }
            return { playback.play(catalog.queue(edition)) }
        }
        let label = VStack(alignment: .leading, spacing: 4) {
            ZStack(alignment: .topTrailing) {
                ReciterTile(artworkName: reciter.artworkName, fontSize: 38, radius: 16)
                    .frame(width: 152, height: 112)

                if isFav {
                    Image(systemName: "star.fill")
                        .font(.caption2)
                        .foregroundStyle(accentChoice.darkStageColor)
                        .frame(width: 24, height: 24)
                        .background(.black.opacity(0.42), in: Circle())
                        .padding(7)
                        .accessibilityHidden(true)
                }
            }

            Text(reciter.displayName)
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(.primary)
                .lineLimit(2, reservesSpace: true)
                .multilineTextAlignment(.leading)
                .padding(.top, 3)

            HStack(spacing: 6) {
                Text(catalog.styles(of: reciter))
                    .font(.caption)
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
                Spacer(minLength: 4)
                if hasSync {
                    Tag(title: "Sync", symbol: "waveform")
                }
            }
        }
        .frame(width: 152, alignment: .leading)

        Button(action: open) {
            ReciterMenuLabel(
                label: label.environment(\.tilawaAccent, accentChoice.color),
                open: open,
                play: play,
                isFavorite: isFav,
                toggleFavorite: toggle
            )
            .fixedSize()
        }
        .buttonStyle(.plain)
        .accessibilityLabel(reciter.displayName)
        .accessibilityActions {
            if let play {
                Button("Play", action: play)
            }
            Button(action: toggle) {
                Text(isFav ? "Remove from Favorites" : "Add to Favorites")
            }
        }
    }
}
