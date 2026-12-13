import Shared
import SwiftUI

/// A reciter's page: cover, riwayah, recording chips, and the open recording's surahs.
struct ReciterDetailView: View {
    let reciter: Reciter

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @EnvironmentObject private var router: AppRouter
    @State private var editionId: Int32?
    @State private var query = ""
    @State private var selectedChapter: Int32?

    var body: some View {
        let editions = catalog.editions(of: reciter)
        let open = editions.first { $0.id == editionId } ?? editions.first
        let queue = open.map { catalog.queue($0) } ?? []
        let tabs = RecordingTab.tabs(editions)
        ScrollViewReader { scroll in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    hero(open, firstTrack: queue.first, queue: queue)
                    if let open {
                        RecordingTabBar(tabs: tabs, open: open) { edition in
                            editionId = edition.id
                            selectedChapter = nil
                        }
                        panel(open, queue: queue, isDefault: open.id == editions.first?.id, tab: tabs.first { $0.editions.contains(open) })
                    }
                }
                .padding(.horizontal, 32)
                .padding(.top, 20)
                .padding(.bottom, 32)
            }
            .task(id: router.recordingLink) { await follow(router.recordingLink, in: editions, scroll: scroll) }
        }
        .overlay {
            if editions.isEmpty {
                StateMessage(symbol: "waveform.slash", title: "No recordings available")
            }
        }
        .navigationTitle(reciter.displayName)
        // The cover carries the name; the toolbar holds Back and the surah search.
        .hidingToolbarTitle()
        .toolbar {
            if #available(macOS 26, *) {
                ToolbarSpacer(.flexible)
            } else {
                ToolbarItem { Spacer() }
            }
            ToolbarSearchItem(text: $query, prompt: "Find surah")
        }
    }

    /// Opens a linked recording's tab and shows its surah there.
    private func follow(_ link: AppRouter.RecordingLink?, in editions: [RecitationEdition], scroll: ScrollViewProxy) async {
        guard let link, link.destination == router.current,
              let edition = editions.first(where: { $0.provider == link.provider && $0.id == link.editionId }) else { return }
        editionId = edition.id
        selectedChapter = nil
        if let chapterId = link.chapterId, edition.hasSurah(chapterId), let chapter = catalog.chapter(chapterId) {
            selectedChapter = chapterId
            let queryKey = catalog.searchKey(for: query)
            if !catalog.matches(chapter, queryKey: queryKey, queryNumber: Int32(queryKey)) { query = "" }
            // The tab's rows exist only after the next layout.
            await Task.yield()
            guard !Task.isCancelled else { return }
            scroll.scrollTo(chapterId, anchor: .center)
        }
        router.recordingLink = nil
    }

    private func hero(_ open: RecitationEdition?, firstTrack: QueueItem?, queue: [QueueItem]) -> some View {
        VStack(spacing: 0) {
            ReciterTile(artworkName: reciter.artworkName, fontSize: 104, radius: 16)
                .frame(maxWidth: .infinity)
                .frame(height: 196)
                .shadow(color: .black.opacity(0.12), radius: 1.5, y: 1)
                .shadow(color: .black.opacity(0.22), radius: 18, y: 14)

            VStack(spacing: 5) {
                Text(reciter.displayName)
                    .font(.system(size: 30, weight: .semibold))
                    .accessibilityAddTraits(.isHeader)

            }
            .multilineTextAlignment(.center)
            .padding(.top, 22)

            HStack(spacing: 10) {
                if open != nil, let first = firstTrack {
                    PillButton(title: "Play \(first.chapter.displayName)", symbol: "play.fill", isPrimary: true) {
                        playback.play(queue)
                    }
                    PillButton(title: "Shuffle", symbol: "shuffle") { playback.shuffle(queue) }
                }
                ReciterFavoriteButton(reciter: reciter)
            }
            .padding(.top, 16)
        }
        .frame(maxWidth: .infinity)
        .padding(.bottom, 26)
    }

    private func panel(_ open: RecitationEdition, queue: [QueueItem], isDefault: Bool, tab: RecordingTab?) -> some View {
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let shown = queryKey.isEmpty ? Array(queue.indices) : queue.indices.filter {
            catalog.matches(queue[$0].chapter, queryKey: queryKey, queryNumber: queryNumber)
        }
        return VStack(alignment: .leading, spacing: 14) {
            if let tab, tab.editions.count > 1 {
                let names = RecordingTab.names(tab.editions)
                ScrollView(.horizontal, showsIndicators: false) {
                    FilterChips(
                        title: "Recording",
                        options: tab.editions.indices.map { (tab.editions[$0].id, names[$0]) },
                        selection: Binding(get: { open.id }, set: { editionId = $0; selectedChapter = nil })
                    )
                }
            }
            HStack(spacing: 8) {
                if isDefault { Tag(title: "Default") }
                Text(summary(open))
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
                Spacer(minLength: 12)
                if open.hasTiming {
                    Tag(title: "Verse Sync", symbol: "waveform")
                } else {
                    Tag(title: "Full Audio", tint: Theme.labelSecondary, fill: Theme.segment)
                }
            }
            .padding(.horizontal, 2)
            RecordingSurahList(queue: queue, shown: shown, query: query, selectedChapter: $selectedChapter)
                // Rows carry `.id(surah)` for scrolling; without the recording's
                // identity here, another tab's row for the same surah was
                // reused, with its audio and play action.
                .id(open.id)
        }
        .padding(.top, 16)
    }

    private func summary(_ edition: RecitationEdition) -> String {
        let count = edition.availableSurahCount
        let surahCount = count < 114 ? String(localized: "\(count) of 114 surahs") : String(localized: "\(count) surahs")
        return "\(edition.recordingName) · \(surahCount)"
    }
}

/// The riwayah tabs above the recordings. They scroll sideways when they
/// don't fit, fading at an edge that hides more, and the arrow keys move between them.
private struct RecordingTabBar: View {
    let tabs: [RecordingTab]
    let open: RecitationEdition
    let select: (RecitationEdition) -> Void

    @Environment(\.layoutDirection) private var layoutDirection
    @FocusState private var isFocused: Bool
    @State private var hidden = HiddenEdges()

    var body: some View {
        if #available(macOS 14, *) {
            tabBar.focusEffectDisabled()
        } else {
            tabBar
        }
    }

    private var tabBar: some View {
        let openIndex = tabs.firstIndex { $0.editions.contains(open) } ?? 0
        return ScrollViewReader { proxy in
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 4) {
                    ForEach(tabs.indices, id: \.self) { index in
                        RecordingTabItem(tab: tabs[index], isSelected: index == openIndex, isInteractive: tabs.count > 1) {
                            isFocused = true
                            if index != openIndex { select(tabs[index].editions[0]) }
                        }
                        // Not a bare number: the page scrolls to surahs by theirs.
                        .id("tab \(index)")
                    }
                }
            }
            .trackingHiddenEdges($hidden)
            .mask { edgeFade }
            // The open tab stays in view, as when a link opens a recording off to the side.
            .onAppear { proxy.scrollTo("tab \(openIndex)", anchor: .center) }
            .onChange(of: openIndex) { proxy.scrollTo("tab \($0)", anchor: .center) }
        }
        .overlay(alignment: .bottom) { Theme.hairline.frame(height: 0.5) }
        .focusable(tabs.count > 1)
        .focused($isFocused)
        .onMoveCommand { direction in
            let forward: Bool
            switch direction {
            case .left: forward = layoutDirection == .rightToLeft
            case .right: forward = layoutDirection == .leftToRight
            default: return
            }
            let next = openIndex + (forward ? 1 : -1)
            if tabs.indices.contains(next) { select(tabs[next].editions[0]) }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Riwayah")
    }

    /// Fades an edge only where tabs lie beyond it. Drawn left to right, so
    /// right to left the trailing edge is on the left.
    private var edgeFade: some View {
        let isRTL = layoutDirection == .rightToLeft
        return HStack(spacing: 0) {
            LinearGradient(colors: [.clear, .black], startPoint: .leading, endPoint: .trailing)
                .frame(width: (isRTL ? hidden.trailing : hidden.leading) ? 36 : 0)
            Color.black
            LinearGradient(colors: [.black, .clear], startPoint: .leading, endPoint: .trailing)
                .frame(width: (isRTL ? hidden.leading : hidden.trailing) ? 36 : 0)
        }
        .environment(\.layoutDirection, .leftToRight)
    }
}

/// Which ends of a sideways scroll view have content beyond them.
private struct HiddenEdges: Equatable {
    var leading = false
    var trailing = false
}

private extension View {
    /// Below macOS 15 the edges are never reported, and nothing fades.
    @ViewBuilder func trackingHiddenEdges(_ hidden: Binding<HiddenEdges>) -> some View {
        if #available(macOS 15, *) {
            onScrollGeometryChange(for: HiddenEdges.self) { geometry in
                // The offset counts from the leading end, in either direction.
                HiddenEdges(
                    leading: geometry.contentOffset.x > 0.5,
                    trailing: geometry.contentOffset.x + geometry.containerSize.width < geometry.contentSize.width - 0.5
                )
            } action: { _, edges in
                hidden.wrappedValue = edges
            }
        } else {
            self
        }
    }
}

private struct RecordingTabItem: View {
    let tab: RecordingTab
    let isSelected: Bool
    let isInteractive: Bool
    let action: () -> Void

    @Environment(\.tilawaAccent) private var accent
    @State private var isHovered = false

    var body: some View {
        if isInteractive {
            Button(action: action) { label }
                .buttonStyle(.plain)
                .onHover { isHovered = $0 }
                .accessibilityAddTraits(isSelected ? .isSelected : [])
        } else {
            label.accessibilityElement(children: .combine).accessibilityAddTraits(.isHeader)
        }
    }

    private var label: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(tab.title)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(isSelected || isHovered ? Color.primary : Theme.labelSecondary)
            Text(tab.subtitle)
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .overlay(alignment: .bottom) {
            if isSelected { Capsule().fill(accent).frame(height: 2) }
        }
        .contentShape(Rectangle())
    }
}

/// One riwayah and its recordings.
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
        // The narrator names the tab and the reader goes beneath: Ḥafṣ, ʿan ʿĀṣim.
        return groups.map { group in
            let riwayah = group[0].riwayah
            let reader = riwayah.displayName.dropFirst(riwayah.shortName.count).trimmingCharacters(in: .whitespaces)
            return RecordingTab(editions: group, title: riwayah.shortName, subtitle: reader)
        }
    }

    /// Each recording's name, numbered when the provider gives two the same one: `Murattal`, `Murattal 2`.
    static func names(_ editions: [RecitationEdition]) -> [String] {
        var seen: [String: Int] = [:]
        return editions.map { edition in
            let name = edition.recordingName
            seen[name, default: 0] += 1
            return seen[name]! > 1 ? "\(name) \(seen[name]!.formatted())" : name
        }
    }
}

/// Tilawa's order for a reciter's recordings, never the provider's: Ḥafṣ ʿan
/// ʿĀṣim · Murattal first, else the most complete; then riwayat in the
/// classical order of the ten readers, then Murattal, Mujawwad, Muʿallim.
enum RecordingOrder {
    /// MP3Quran riwayah ids: Ḥafṣ, then Nāfiʿ, Ibn Kathīr, Abū ʿAmr, Ibn ʿĀmir,
    /// Shuʿbah, Ḥamzah, al-Kisāʾī, Abū Jaʿfar and Yaʿqūb.
    private static let riwayat: [Int32] = [1, 5, 8, 2, 18, 10, 4, 6, 11, 13, 7, 19, 16, 15, 3, 12, 20, 9]
    private static let styles = ["Murattal", "Mujawwad", "Muʿallim"]

    static func sorted(_ editions: [RecitationEdition]) -> [RecitationEdition] {
        var sorted = editions.sorted { key($0).lexicographicallyPrecedes(key($1)) }
        if let first = sorted.first, !isHafsMurattal(first),
           let best = sorted.max(by: { $0.availableSurahCount < $1.availableSurahCount }),
           let index = sorted.firstIndex(of: best) {
            sorted.insert(sorted.remove(at: index), at: 0)
        }
        return sorted
    }

    private static func isHafsMurattal(_ edition: RecitationEdition) -> Bool {
        edition.riwayah.id?.int32Value == 1 && edition.style == "Murattal"
    }

    private static func key(_ edition: RecitationEdition) -> [Int] {
        let riwayah = riwayat.firstIndex(of: edition.riwayah.id?.int32Value ?? -1) ?? riwayat.count
        let style = styles.firstIndex(of: edition.style) ?? styles.count
        return [isHafsMurattal(edition) ? 0 : 1, riwayah, style, edition.hasTiming ? 0 : 1, -edition.availableSurahCount, Int(edition.id)]
    }
}

/// The open recording's surahs as a list card, in muṣḥaf order.
private struct RecordingSurahList: View {
    let queue: [QueueItem]
    let shown: [Int]
    let query: String
    @Binding var selectedChapter: Int32?

    @Environment(\.playbackActions) private var playback
    @State private var currentRecording: SurahRecording?

    var body: some View {
        let activeCurrent = currentRecording ?? playback.currentRecordingValue
        VStack(spacing: 0) {
            if shown.isEmpty {
                Text("No surah matches “\(query)”")
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
                    .frame(maxWidth: .infinity, minHeight: 88)
            }
            LazyVStack(spacing: 0) {
                let lastShown = shown.last
                ForEach(shown, id: \.self) { index in
                    let item = queue[index]
                    let play = { playback.play(queue, startingAt: index) }
                    SurahRow(
                        recording: item.recording,
                        chapter: item.chapter,
                        isCurrent: activeCurrent.map { $0.sameTrack(other: item.recording) } ?? false,
                        isSelected: selectedChapter == item.chapter.id,
                        audio: item.audioURL,
                        select: { selectedChapter = item.chapter.id },
                        play: play
                    ) {
                        RecordingActions(recording: item.recording, play: play)
                    }
                    .id(item.chapter.id)
                    .rowDivider(index != lastShown)
                }
            }
        }
        .card()
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }
}
