import Combine
import Shared
import SwiftUI

/// The landing screen, as on the phones: Continue listening, Recently played,
/// Favorites (surahs, then reciters), then the curated featured reciters. With
/// nothing played or starred yet, the featured reciters are all of Home.
struct HomeView: View {
    let isActive: Bool

    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.listeningHistory) private var history
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent
    @State private var sessions: [ListeningSession] = []
    @State private var current: SurahRecording?
    @State private var selection: SurahRecording?

    private static let recentLimit = 3
    private static let surahLimit = 3
    private static let reciterLimit = 4

    var body: some View {
        CatalogGate {
            let state = ContinueState(sessions: sessions, current: current, catalog: catalog)
            let featured = catalog.featuredReciters
            ScrollView {
                VStack(alignment: .leading, spacing: 28) {
                    if let recording = state.continuing {
                        VStack(alignment: .leading, spacing: 12) {
                            SectionHeading(title: "Continue listening")
                            ContinueCard(
                                recording: recording,
                                session: state.resumable,
                                isCurrent: current?.sameTrack(other: recording) ?? false,
                                isActive: isActive
                            )
                        }
                    }
                    if !state.earlier.isEmpty {
                        recentlyPlayed(Array(state.earlier.prefix(Self.recentLimit)))
                    }
                    favoritesSection(userLibrary.favorites)
                    VStack(alignment: .leading, spacing: 14) {
                        SectionHeading(title: "Featured reciters", detail: featured.count.formatted())
                        ReciterGrid(reciters: featured)
                    }
                }
                .padding(.horizontal, 32)
                .padding(.top, 26)
                .padding(.bottom, 32)
            }
        }
        .onAppear {
            sessions = history?.sessions ?? []
            current = playback.currentRecordingValue
        }
        // Hidden, Home skips history updates and catches up when shown.
        .onReceive(history?.$sessions.eraseToAnyPublisher() ?? Empty().eraseToAnyPublisher()) {
            if isActive { sessions = $0 }
        }
        .onChange(of: isActive) { active in
            if active { sessions = history?.sessions ?? [] }
        }
        .onReceive(playback.currentRecordingPublisher) { current = $0 }
    }

    private func heading(_ title: LocalizedStringKey, seeAll: LocalizedStringKey, opening destination: AppRouter.Destination) -> some View {
        HStack(alignment: .firstTextBaseline) {
            SectionHeading(title: title)
            Spacer()
            Button("See All") { navigator.show(destination) }
                .buttonStyle(PressFeedback(.link))
                .foregroundStyle(accent)
                .fixedSize()
                .accessibilityLabel(Text(seeAll))
        }
    }

    // MARK: - Recently played

    private func recentlyPlayed(_ recent: [ListeningSession]) -> some View {
        let now = Date()
        return VStack(alignment: .leading, spacing: 12) {
            heading("Recently played", seeAll: "Show History", opening: .recentlyPlayed)
            VStack(spacing: 1) {
                ForEach(recent, id: \.recording) { session in
                    let isAvailable = catalog.item(for: session.recording) != nil
                    HistoryRow(
                        session: session,
                        chapter: catalog.chapter(session.recording.chapterId),
                        riwayah: catalog.riwayahShortName(of: session.recording),
                        isAvailable: isAvailable,
                        isCurrent: false,
                        positionLabel: session.positionLabel,
                        timeLabel: RecentlyPlayedView.timeLabel(for: Date(milliseconds: session.lastPlayedAtMs), now: now),
                        isSelected: selection == session.recording,
                        select: { selection = session.recording },
                        resume: { playback.resume(session, in: catalog) },
                        remove: { history?.remove(session) }
                    )
                }
            }
        }
    }

    // MARK: - Favorites

    @ViewBuilder
    private func favoritesSection(_ favorites: RecitationCollection) -> some View {
        // Newest first, as in Favorites.
        let items = Array(favorites.items.reversed())
        let reciters = Array(favorites.reciters.reversed())
        if !items.isEmpty || !reciters.isEmpty {
            let playable = items.compactMap { catalog.item(for: $0.recording) }
            VStack(alignment: .leading, spacing: 16) {
                heading("Favorites", seeAll: "Show Favorites", opening: .collection(favorites.id))
                if !items.isEmpty {
                    VStack(alignment: .leading, spacing: 10) {
                        SectionHeading(title: "Surahs", detail: items.count.formatted(), size: 13)
                        let shown = items.prefix(Self.surahLimit)
                        VStack(spacing: 0) {
                            ForEach(shown, id: \.recording) { entry in
                                favoriteRow(entry.recording, playable: playable, in: favorites)
                                    .rowDivider(entry.recording != shown.last?.recording)
                            }
                        }
                        .card()
                    }
                }
                if !reciters.isEmpty {
                    VStack(alignment: .leading, spacing: 10) {
                        SectionHeading(title: "Reciters", detail: reciters.count.formatted(), size: 13)
                        LazyVGrid(columns: [GridItem(.flexible(), spacing: 12), GridItem(.flexible())], spacing: 12) {
                            ForEach(reciters.prefix(Self.reciterLimit), id: \.self) { FavoriteReciterTile(favorite: $0) }
                        }
                    }
                }
            }
        }
    }

    @ViewBuilder
    private func favoriteRow(_ recording: SurahRecording, playable: [QueueItem], in favorites: RecitationCollection) -> some View {
        if let chapter = catalog.chapter(recording.chapterId) {
            let item = catalog.item(for: recording)
            // Plays Favorites from this surah, as the Favorites page does.
            let play = { () -> Void in
                guard let item, let start = playable.firstIndex(of: item) else { return }
                playback.play(playable, startingAt: start)
            }
            SurahRow(
                recording: recording,
                linksToRecording: true,
                chapter: chapter,
                isCurrent: current?.sameTrack(other: recording) ?? false,
                isSelected: selection == recording,
                isAvailable: item != nil,
                audio: item?.audioURL,
                titleWidth: 240,
                select: { selection = recording },
                play: play
            ) {
                RecordingColumns(recording: recording, isAvailable: item != nil)
            } trailing: {
                EmptyView()
            } actions: {
                RecordingActions(recording: recording, collectionId: favorites.id, play: item == nil ? nil : play)
            }
        }
    }
}
