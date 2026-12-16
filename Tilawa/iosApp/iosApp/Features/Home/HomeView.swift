import Combine
import Shared
import SwiftUI

/// Landing screen: Continue listening, Recently played, Favorites, and Featured reciters.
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
        let state = ContinueState(sessions: sessions, current: current, catalog: catalog)
        let favorites = userLibrary.favorites
        let hasPersonalContent = state.continuing != nil
            || !state.earlier.isEmpty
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
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        if catalog.failure != nil {
                            OfflineBanner()
                                .padding(.horizontal, 16)
                        }

                        if let continuing = state.continuing {
                            ContinueCard(
                                recording: continuing,
                                session: state.resumable,
                                isCurrent: current?.sameTrack(other: continuing) ?? false,
                                showProgressBar: true
                            )
                            .padding(.horizontal, 16)
                        }

                        if !state.earlier.isEmpty {
                            recentlyPlayedSection(Array(state.earlier.prefix(Self.recentLimit)))
                                .padding(.horizontal, 16)
                        }

                        favoritesSection(favorites)

                        if catalog.isLoaded {
                            featuredSection(hasPersonalContent: hasPersonalContent)
                        }
                    }
                    .padding(.top, 10)
                    .padding(.bottom, 28)
                }
                .background(Theme.background)
            }
        }
        .navigationTitle("Home")
        .toolbar {
            if horizontalSizeClass != .regular {
                ToolbarItem(placement: .topBarTrailing) {
                    Button {
                        navigator.openSettings()
                    } label: {
                        Image(systemName: "gearshape")
                    }
                    .accessibilityIdentifier("home_settings_button")
                    .accessibilityLabel("Settings")
                }
            }
        }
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
            Spacer()
            Button(actionTitle, action: action)
                .font(.subheadline.weight(.medium))
                .foregroundStyle(accent)
        }
    }

    private func recentlyPlayedSection(_ recent: [ListeningSession]) -> some View {
        let now = Date()
        return VStack(alignment: .leading, spacing: 10) {
            sectionHeader("Recently played", actionTitle: "History") {
                navigator.openHistory()
            }

            VStack(spacing: 0) {
                ForEach(Array(recent.enumerated()), id: \.element.recording) { index, session in
                    let item = catalog.item(for: session.recording)
                    let isUnavailable = catalog.isLoaded && item == nil
                    let resume = { playback.resume(session, in: catalog) }
                    SurahRow(
                        recording: session.recording,
                        chapter: catalog.chapter(session.recording.chapterId),
                        subtitle: catalog.reciterName(of: session.recording),
                        isCurrent: false,
                        isDimmed: isUnavailable,
                        isAvailable: !isUnavailable,
                        showsDuration: false,
                        trailingText: HistoryTimeFormatting.timeLabel(for: Date(milliseconds: session.lastPlayedAtMs), now: now),
                        showsMoreButton: true,
                        play: resume
                    ) {
                        RecordingActions(
                            recording: session.recording,
                            play: item != nil ? resume : nil,
                            removeFromHistory: { history?.remove(session) }
                        )
                    }
                    .padding(.horizontal, 12)
                    if index < recent.count - 1 {
                        Divider().padding(.leading, 60)
                    }
                }
            }
            .padding(.vertical, 4)
            .tilawaCard(radius: 20)
        }
    }

    @ViewBuilder
    private func favoritesSection(_ favorites: RecitationCollection) -> some View {
        let items = Array(favorites.items.reversed())
        let reciters = Array(favorites.reciters.reversed())
        if !items.isEmpty || !reciters.isEmpty {
            let playable = items.compactMap { catalog.item(for: $0.recording) }
            VStack(alignment: .leading, spacing: 12) {
                sectionHeader("Favorites", actionTitle: "See all") {
                    navigator.openCollection(favorites.id)
                }
                .padding(.horizontal, 16)

                if !items.isEmpty {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        Text("Surahs")
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(Theme.labelSecondary)
                        Text(items.count.localizedString)
                            .font(.footnote.monospacedDigit())
                            .foregroundStyle(Theme.labelTertiary)
                    }
                    .padding(.horizontal, 16)

                    let shown = Array(items.prefix(Self.favoriteSurahLimit))
                    VStack(spacing: 0) {
                        ForEach(Array(shown.enumerated()), id: \.element.recording) { index, entry in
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
                                showsDuration: item != nil,
                                audioURL: item?.audioURL,
                                play: play
                            ) {
                                RecordingActions(
                                    recording: entry.recording,
                                    collectionId: favorites.id,
                                    play: item == nil ? nil : play
                                )
                            }
                            .padding(.horizontal, 12)
                            if index < shown.count - 1 {
                                Divider().padding(.leading, 60)
                            }
                        }
                    }
                    .padding(.vertical, 4)
                    .tilawaCard(radius: 20)
                    .padding(.horizontal, 16)
                }

                if !reciters.isEmpty {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        Text("Reciters")
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(Theme.labelSecondary)
                        Text(reciters.count.localizedString)
                            .font(.footnote.monospacedDigit())
                            .foregroundStyle(Theme.labelTertiary)
                    }
                    .padding(.top, 2)
                    .padding(.horizontal, 16)

                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 14) {
                            ForEach(Array(reciters.prefix(Self.favoriteReciterLimit)), id: \.self) { favorite in
                                FavoriteReciterStripCard(favorite: favorite)
                            }
                        }
                    }
                    .contentMargins(.horizontal, 16, for: .scrollContent)
                }
            }
        }
    }

    @ViewBuilder
    private func featuredSection(hasPersonalContent: Bool) -> some View {
        let featured = catalog.featuredReciters
        if featured.isEmpty {
            EmptyView()
        } else if hasPersonalContent {
            VStack(alignment: .leading, spacing: 12) {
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
                .contentMargins(.horizontal, 16, for: .scrollContent)
            }
        } else {
            VStack(alignment: .leading, spacing: 14) {
                SectionHeading(title: "Featured reciters", detail: featured.count.localizedString)
                LazyVGrid(columns: gridColumns, spacing: 12) {
                    ForEach(featured, id: \.self) { reciter in
                        ReciterCard(reciter: reciter)
                    }
                }
            }
            .padding(.horizontal, 16)
        }
    }
}

private struct FavoriteReciterStripCard: View {
    let favorite: FavoriteReciter
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        let reciter = catalog.reciter(of: favorite)
        let isUnavailable = catalog.isLoaded && reciter == nil
        Button {
            if let reciter { navigator.openReciter(reciter) }
        } label: {
            VStack(spacing: 7) {
                ReciterTile(
                    artworkName: reciter?.artworkName ?? favorite.arabicName ?? favorite.name,
                    size: 100,
                    fontSize: 32,
                    radius: 18
                )
                .opacity(isUnavailable ? 0.6 : 1)
                Text(favorite.displayName)
                    .font(.footnote.weight(.medium))
                    .foregroundStyle(isUnavailable ? Theme.labelSecondary : .primary)
                    .lineLimit(1)
                    .frame(width: 100)
            }
        }
        .buttonStyle(.plain)
        .disabled(reciter == nil)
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

        Button {
            navigator.openReciter(reciter)
        } label: {
            VStack(alignment: .leading, spacing: 4) {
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
                    .lineLimit(1)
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
        }
        .buttonStyle(.plain)
        .contextMenu {
            Button {
                navigator.openReciter(reciter)
            } label: {
                Label("Go to Reciter", systemImage: "person")
            }

            if let target = catalog.preferredEdition(of: reciter) {
                let queue = catalog.queue(target)
                if !queue.isEmpty {
                    Button {
                        playback.play(queue)
                    } label: {
                        Label("Play", systemImage: "play")
                    }
                }
            }

            Divider()

            Button {
                userLibrary.toggleFavorite(reciter)
            } label: {
                Label(
                    isFav ? "Remove from Favorites" : "Add to Favorites",
                    systemImage: isFav ? "star.slash" : "star"
                )
            }
        }
    }
}
