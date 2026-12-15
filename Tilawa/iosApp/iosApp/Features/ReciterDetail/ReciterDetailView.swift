import Shared
import SwiftUI

/// Grouped riwayah tabs for a reciter's available recordings.
struct RecordingTab: Identifiable {
    let editions: [RecitationEdition]
    let title: String
    let subtitle: String
    var id: Int32 { editions[0].id }

    static func tabs(_ editions: [RecitationEdition]) -> [RecordingTab] {
        var groups: [[RecitationEdition]] = []
        for edition in editions {
            if let index = groups.firstIndex(where: { $0[0].riwayah.name == edition.riwayah.name }) {
                groups[index].append(edition)
            } else {
                groups.append([edition])
            }
        }
        return groups.map { group in
            let riwayah = group[0].riwayah
            let reader = riwayah.displayName.dropFirst(riwayah.shortName.count).trimmingCharacters(in: .whitespaces)
            return RecordingTab(editions: group, title: riwayah.shortName, subtitle: reader)
        }
    }

    /// Distinguishes identically named recordings (e.g., `Murattal`, `Murattal 2`).
    static func names(_ editions: [RecitationEdition]) -> [String] {
        var seen: [String: Int] = [:]
        return editions.map { edition in
            let name = edition.recordingName
            seen[name, default: 0] += 1
            let count = seen[name] ?? 1
            return count > 1 ? "\(name) \(count.localizedString)" : name
        }
    }
}

/// Reciter profile & recordings page rendered on Now Playing's obsidian glow stage in Light and Dark appearances.
struct ReciterDetailView: View {
    let reciter: Reciter

    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var router: AppRouter
    @Environment(\.playbackActions) private var playback
    @Environment(\.tilawaAccentChoice) private var accentChoice

    @State private var selection: CatalogKey?
    @State private var query = ""
    @State private var currentRecording: SurahRecording?

    static func selectedEdition(in editions: [RecitationEdition], selection: CatalogKey?) -> RecitationEdition? {
        guard let selection else { return editions.first }
        return editions.first { $0.provider == selection.provider && $0.id == selection.id }
    }

    var body: some View {
        let editions = catalog.editions(of: reciter)
        let link = router.recordingLink.flatMap {
            $0.reciterId == reciter.id && $0.provider == reciter.provider ? $0 : nil
        }
        let requested = link.map { CatalogKey(provider: $0.provider, id: $0.editionId) } ?? selection
        let open = Self.selectedEdition(in: editions, selection: requested)
        let queue = open.map { catalog.queue($0) } ?? []
        let tabs = RecordingTab.tabs(editions)
        let activeCurrent = currentRecording ?? playback.currentRecordingValue

        ZStack {
            NowPlayingStageBackground()

            if requested != nil && open == nil {
                StateMessage(symbol: "waveform.slash", title: "This recording is no longer available.")
                    .foregroundStyle(.white)
            } else if editions.isEmpty {
                StateMessage(symbol: "waveform.slash", title: "No recordings available")
                    .foregroundStyle(.white)
            } else {
                ScrollViewReader { scroll in
                    ScrollView {
                        LazyVStack(alignment: .leading, spacing: 0) {
                            heroHeader(open: open, queue: queue)

                            if let open {
                                riwayahPicker(tabs: tabs, open: open)
                                    .padding(.top, 14)

                                editionPanel(open: open, queue: queue, tabs: tabs, activeCurrent: activeCurrent)
                            }
                        }
                        .padding(.bottom, 32)
                    }
                    .task(id: link) {
                        await follow(link, in: editions, scroll: scroll)
                    }
                }
            }
        }
        .environment(\.colorScheme, .dark)
        .toolbarColorScheme(.dark, for: .navigationBar)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Menu {
                    if let open, !queue.isEmpty {
                        Button {
                            playback.play(queue)
                        } label: {
                            Label(playActionTitle(for: open), systemImage: "play")
                        }
                    }
                    let isFav = userLibrary.isFavorite(reciter)
                    Button {
                        userLibrary.toggleFavorite(reciter)
                    } label: {
                        Label(
                            isFav ? "Remove from Favorites" : "Add to Favorites",
                            systemImage: isFav ? "star.slash" : "star"
                        )
                    }
                } label: {
                    Image(systemName: "ellipsis")
                }
                .accessibilityLabel("More actions")
            }
        }
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }

    // MARK: - Hero

    private func playActionTitle(for edition: RecitationEdition) -> LocalizedStringKey {
        edition.availableSurahCount < 114 ? "Play available surahs" : "Start"
    }

    private func heroHeader(open: RecitationEdition?, queue: [QueueItem]) -> some View {
        let stageAccent = accentChoice.darkStageColor
        let isFav = userLibrary.isFavorite(reciter)

        return VStack(spacing: 0) {
            ReciterCalligraphyHero(artworkName: reciter.artworkName)
                .frame(height: 170)
                .frame(maxWidth: .infinity)
                .padding(.top, 12)

            Text(reciter.displayName)
                .font(.title2.weight(.bold))
                .foregroundStyle(.white)
                .multilineTextAlignment(.center)
                .padding(.horizontal, 20)
                .accessibilityAddTraits(.isHeader)

            HStack(spacing: 12) {
                GlassCircleIconButton(
                    systemName: isFav ? "star.fill" : "star",
                    label: isFav
                        ? LocalizedStringKey("Remove from Favorites")
                        : LocalizedStringKey("Add to Favorites"),
                    foreground: isFav ? stageAccent : .white,
                    onDarkStage: true
                ) {
                    TilawaHaptics.impact(.light)
                    userLibrary.toggleFavorite(reciter)
                }

                if let open, !queue.isEmpty {
                    Button {
                        TilawaHaptics.impact(.medium)
                        playback.play(queue)
                    } label: {
                        HStack(spacing: 7) {
                            Image(systemName: "play.fill")
                                .font(.subheadline.weight(.semibold))
                            Text(playActionTitle(for: open))
                                .font(.body.weight(.semibold))
                        }
                        .foregroundStyle(accentChoice.onDarkStageColor)
                        .padding(.horizontal, 24)
                        .padding(.vertical, 10)
                        .frame(minHeight: 46)
                        .background(stageAccent, in: Capsule())
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("reciter_detail_start")

                    GlassCircleIconButton(
                        systemName: "arrow.down.circle",
                        label: "Download",
                        onDarkStage: true
                    ) {}
                    .disabled(true)
                    .opacity(0.45)
                }
            }
            .padding(.top, 14)
        }
        .frame(maxWidth: .infinity)
    }

    // MARK: - Riwayah Tabs & Recording Panel

    @ViewBuilder
    private func riwayahPicker(tabs: [RecordingTab], open: RecitationEdition) -> some View {
        let openIndex = tabs.firstIndex { $0.editions.contains(open) } ?? 0
        if tabs.count == 1, let only = tabs.first {
            HStack(alignment: .firstTextBaseline, spacing: 6) {
                Text(only.title)
                    .font(.headline)
                    .foregroundStyle(.white)
                if !only.subtitle.isEmpty {
                    Text(only.subtitle)
                        .font(.subheadline)
                        .foregroundStyle(Theme.stageSecondaryLabel)
                }
            }
            .padding(.horizontal, 18)
            .accessibilityElement(children: .combine)
            .accessibilityAddTraits(.isHeader)
        } else if tabs.count == 2 {
            HStack(spacing: 2) {
                ForEach(tabs.indices, id: \.self) { index in
                    let tab = tabs[index]
                    let isSelected = index == openIndex
                    Button {
                        if !isSelected {
                            selection = CatalogKey(provider: tab.editions[0].provider, id: tab.editions[0].id)
                        }
                    } label: {
                        HStack(spacing: 4) {
                            Text(tab.title)
                                .font(.subheadline.weight(.semibold))
                                .foregroundStyle(.white)
                            if !tab.subtitle.isEmpty {
                                Text(tab.subtitle)
                                    .font(.caption)
                                    .foregroundStyle(Theme.stageSecondaryLabel)
                            }
                        }
                        .lineLimit(1)
                        .padding(.horizontal, 10)
                        .frame(maxWidth: .infinity, minHeight: 44)
                        .background(isSelected ? Color.white.opacity(0.20) : .clear, in: Capsule())
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(isSelected ? .isSelected : [])
                }
            }
            .padding(3)
            .background(Color.white.opacity(0.10), in: Capsule())
            .padding(.horizontal, 16)
        } else {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    ForEach(tabs.indices, id: \.self) { index in
                        let tab = tabs[index]
                        let isSelected = index == openIndex
                        Button {
                            if !isSelected {
                                selection = CatalogKey(provider: tab.editions[0].provider, id: tab.editions[0].id)
                            }
                        } label: {
                            VStack(spacing: 1) {
                                Text(tab.title)
                                    .font(.subheadline.weight(.semibold))
                                    .foregroundStyle(.white)
                                if !tab.subtitle.isEmpty {
                                    Text(tab.subtitle)
                                        .font(.caption2)
                                        .foregroundStyle(Theme.stageSecondaryLabel)
                                }
                            }
                            .padding(.horizontal, 14)
                            .padding(.vertical, 6)
                            .frame(minWidth: 44, minHeight: 44)
                            .background(
                                isSelected ? Color.white.opacity(0.22) : Color.white.opacity(0.08),
                                in: Capsule()
                            )
                            .contentShape(Capsule())
                        }
                        .buttonStyle(.plain)
                        .accessibilityAddTraits(isSelected ? .isSelected : [])
                    }
                }
                .padding(.horizontal, 16)
            }
        }
    }

    private func editionPanel(
        open: RecitationEdition,
        queue: [QueueItem],
        tabs: [RecordingTab],
        activeCurrent: SurahRecording?
    ) -> some View {
        let stageAccent = accentChoice.darkStageColor
        let currentTab = tabs.first { $0.editions.contains(open) }
        let isDefault = open.id == catalog.preferredEdition(of: reciter)?.id
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let shown = queryKey.isEmpty ? Array(queue.indices) : queue.indices.filter {
            catalog.matches(queue[$0].chapter, queryKey: queryKey, queryNumber: queryNumber)
        }

        return VStack(alignment: .leading, spacing: 10) {
            if let currentTab, currentTab.editions.count > 1 {
                let names = RecordingTab.names(currentTab.editions)
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 8) {
                        ForEach(currentTab.editions.indices, id: \.self) { idx in
                            let edition = currentTab.editions[idx]
                            let selected = edition.id == open.id
                            Button {
                                selection = CatalogKey(provider: edition.provider, id: edition.id)
                            } label: {
                                Text(names[idx])
                                    .font(.subheadline.weight(.medium))
                                    .foregroundStyle(selected ? accentChoice.onDarkStageColor : Color.white.opacity(0.85))
                                    .padding(.horizontal, 15)
                                    .padding(.vertical, 8)
                                    .background(selected ? stageAccent : Color.white.opacity(0.12), in: Capsule())
                                    .frame(minWidth: 44, minHeight: 44)
                                    .contentShape(Rectangle())
                            }
                            .buttonStyle(.plain)
                            .accessibilityAddTraits(selected ? .isSelected : [])
                        }
                    }
                    .padding(.horizontal, 16)
                }
                .padding(.top, 10)
            }

            HStack(spacing: 8) {
                if isDefault {
                    Tag(title: "Default", tint: stageAccent, fill: stageAccent.opacity(0.18))
                }
                Text(summaryText(open))
                    .font(.footnote)
                    .foregroundStyle(Theme.stageSecondaryLabel)
                Spacer(minLength: 8)
                if !queue.isEmpty && open.hasTiming {
                    Tag(title: "Verse Sync", symbol: "waveform", tint: stageAccent, fill: stageAccent.opacity(0.18))
                } else if !queue.isEmpty {
                    Tag(title: "Full Audio", tint: Theme.stageSecondaryLabel, fill: Color.white.opacity(0.12))
                }
            }
            .padding(.horizontal, 18)
            .padding(.top, 8)

            HStack(spacing: 8) {
                Image(systemName: "magnifyingglass")
                    .font(.subheadline)
                    .foregroundStyle(Theme.stageSecondaryLabel)
                TextField("Find surah", text: $query)
                    .font(.body)
                    .foregroundStyle(.white)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                if !query.isEmpty {
                    Button {
                        query = ""
                    } label: {
                        Image(systemName: "xmark.circle.fill")
                            .foregroundStyle(Theme.stageSecondaryLabel)
                            .frame(minWidth: 44, minHeight: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Clear")
                }
            }
            .padding(.leading, 14)
            .padding(.trailing, query.isEmpty ? 14 : 2)
            .frame(minHeight: 44)
            .background(Color.white.opacity(0.10), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
            .padding(.horizontal, 16)

            if shown.isEmpty {
                StateMessage(
                    symbol: "magnifyingglass",
                    title: queue.isEmpty ? "No surahs available in this edition" : "No surah matches “\(query)”",
                    message: queue.isEmpty ? nil : "Search by name or number in English or Arabic."
                )
                .foregroundStyle(.white)
                .frame(minHeight: 200)
            } else {
                LazyVStack(spacing: 0) {
                    ForEach(Array(shown.enumerated()), id: \.element) { offset, index in
                        let item = queue[index]
                        let play = { playback.play(queue, startingAt: index) }
                        SurahRow(
                            recording: item.recording,
                            chapter: item.chapter,
                            subtitle: String(localized: "\(item.chapter.versesCount) āyāt").localizedDigits,
                            isCurrent: activeCurrent.map { $0.sameTrack(other: item.recording) } ?? false,
                            showsFavoriteButton: true,
                            showsDuration: true,
                            audioURL: item.audioURL,
                            useStageSurface: true,
                            play: play
                        ) {
                            RecordingActions(recording: item.recording, play: play, showsNavigationLinks: false)
                        }
                        .id(item.chapter.id)
                        .padding(.horizontal, 12)

                        if offset < shown.count - 1 {
                            Divider()
                                .overlay(Color.white.opacity(0.10))
                                .padding(.leading, 60)
                                .padding(.trailing, 12)
                        }
                    }
                }
                .padding(.vertical, 4)
                .background(Theme.stageCard, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
                .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
                .padding(.horizontal, 16)
                .id(open.id)
            }
        }
        .padding(.top, 4)
    }

    private func summaryText(_ edition: RecitationEdition) -> String {
        let count = edition.availableSurahCount
        let surahCount = count < 114
            ? String(localized: "\(count) of 114 surahs").localizedDigits
            : String(localized: "\(count) surahs").localizedDigits
        return "\(edition.recordingName) · \(surahCount)"
    }

    private func follow(_ link: AppRouter.RecordingLink?, in editions: [RecitationEdition], scroll: ScrollViewProxy) async {
        guard let link, link.reciterId == reciter.id && link.provider == reciter.provider else { return }
        selection = CatalogKey(provider: link.provider, id: link.editionId)
        guard let edition = Self.selectedEdition(in: editions, selection: selection) else {
            router.recordingLink = nil
            return
        }
        if let chapterId = link.chapterId, edition.hasSurah(chapterId), let chapter = catalog.chapter(chapterId) {
            let queryKey = catalog.searchKey(for: query)
            if !catalog.matches(chapter, queryKey: queryKey, queryNumber: Int32(queryKey)) {
                query = ""
            }
            let editionQueue = catalog.queue(edition)
            let indexInQueue = editionQueue.firstIndex { $0.chapter.id == chapterId } ?? 0
            if indexInQueue >= 3 {
                await Task.yield()
                guard !Task.isCancelled else { return }
                scroll.scrollTo(chapterId, anchor: .center)
            }
        }
        router.recordingLink = nil
    }
}

private struct ReciterCalligraphyHero: View {
    let artworkName: String

    var body: some View {
        let wraps = artworkName.count > 12 && artworkName.contains(" ")
        let fontSize: CGFloat = wraps ? 64 : 84

        Text(artworkName)
            .font(.custom(Theme.reciterArtworkFont, size: fontSize))
            .foregroundStyle(Theme.goldLeafInk)
            .multilineTextAlignment(.center)
            .lineSpacing(wraps ? -fontSize * 0.42 : 0)
            .lineLimit(wraps ? 2 : 1)
            .minimumScaleFactor(0.32)
            .padding(.horizontal, 24)
            .environment(\.layoutDirection, artworkName.isArabic ? .rightToLeft : .leftToRight)
            .accessibilityHidden(true)
    }
}
