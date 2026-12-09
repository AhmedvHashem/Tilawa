import Shared
import SwiftUI

/// Every surah inside one recording edition, in muṣḥaf order.
struct EditionView: View {
    let edition: RecitationEdition

    @EnvironmentObject private var catalog: Catalog
    @EnvironmentObject private var nowPlaying: NowPlaying
    @EnvironmentObject private var router: AppRouter
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.dismiss) private var dismiss
    @State private var query = ""
    @State private var selectedChapter: Int32?

    var body: some View {
        let queue = catalog.queue(edition)
        let trimmed = query.trimmingCharacters(in: .whitespaces)
        let shown = trimmed.isEmpty
            ? Array(queue.indices)
            : queue.indices.filter { matches(queue[$0].chapter, trimmed: trimmed) }

        ScrollViewReader { scroll in
            scrollContent(queue, shown: shown)
                .task(id: router.editionLink) {
                    guard let link = router.editionLink, link.destination == router.current,
                          link.provider == edition.provider, link.editionId == edition.id,
                          let chapter = queue.first(where: { $0.chapter.id == link.chapterId })?.chapter else { return }
                    selectedChapter = chapter.id
                    if !matches(chapter, trimmed: query.trimmingCharacters(in: .whitespaces)) {
                        query = ""
                        await Task.yield()
                    }
                    guard !Task.isCancelled else { return }
                    scroll.scrollTo(chapter.id, anchor: .center)
                }
        }
        .navigationTitle("\(edition.displayStyle) · \(edition.riwayahShortName)")
        .navigationBarBackButtonHidden(true)
        .toolbar {
            ToolbarItem(placement: .navigation) {
                let back = router.backTitle { userLibrary.collection($0)?.title }

                Button(action: { dismiss() }) {
                    Label(back, systemImage: "chevron.backward")
                        .labelStyle(.titleAndIcon)
                }
                .keyboardShortcut("[", modifiers: .command)
                .help("Back to \(back)")
                .accessibilityLabel("Back to \(back)")
            }
            ToolbarSearchItem(text: $query, prompt: "Find surah")
        }
    }

    private func scrollContent(_ queue: [QueueItem], shown: [Int]) -> some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                hero(queue)
                VStack(spacing: 0) {
                    ColumnHeader {
                        Color.clear.frame(width: 14, height: 1)
                        Color.clear.frame(width: 26, height: 1)
                        Text("Surah").frame(width: 250, alignment: .leading)
                        Text("Āyāt").frame(maxWidth: .infinity, alignment: .leading)
                        Text("Time").frame(width: 52, alignment: .trailing)
                        Color.clear.frame(width: 28, height: 1)
                    }
                    if shown.isEmpty {
                        Text("No surah matches “\(query)”")
                            .font(.system(size: 12))
                            .foregroundStyle(Theme.labelSecondary)
                            .frame(maxWidth: .infinity, minHeight: 88)
                    }
                    LazyVStack(spacing: 0) {
                        ForEach(shown, id: \.self) { index in
                            let item = queue[index]
                            let play = { nowPlaying.play(queue, startingAt: index) }
                            SurahRow(
                                recording: item.recording,
                                chapter: item.chapter,
                                isCurrent: nowPlaying.isCurrent(item.recording),
                                isSelected: selectedChapter == item.chapter.id,
                                audio: item.audioURL,
                                select: { selectedChapter = item.chapter.id },
                                play: play
                            ) {
                                Text("\(item.chapter.versesCount) āyāt")
                                    .font(.system(size: 11.5).monospacedDigit())
                                    .foregroundStyle(Theme.labelSecondary)
                            } actions: {
                                RecordingActions(recording: item.recording, play: play)
                            }
                            .id(item.chapter.id)
                            .rowDivider(index != shown.last)
                        }
                    }
                }
                .card()
            }
            .padding(.horizontal, 32)
            .padding(.top, 26)
            .padding(.bottom, 32)
        }
    }

    private func hero(_ queue: [QueueItem]) -> some View {
        HStack(alignment: .bottom, spacing: 20) {
            if let reciter = catalog.reciter(of: edition) {
                ReciterTile(artworkName: reciter.artworkName, size: 148, fontSize: 52, radius: 14)
                    .shadow(color: .black.opacity(0.12), radius: 1.5, y: 1)
                    .shadow(color: .black.opacity(0.25), radius: 18, y: 18)
            } else {
                OrnamentTile {
                    ArabicGlyph(text: String(edition.arabicStyle.first ?? "م"), size: 56)
                        .foregroundStyle(Theme.ornamentBorder)
                }
            }

            VStack(alignment: .leading, spacing: 9) {
                Text("Recording edition")
                    .font(.system(size: 11, weight: .semibold))
                    .textCase(.uppercase)
                    .kerning(0.6)
                    .foregroundStyle(Theme.labelSecondary)
                HStack(alignment: .firstTextBaseline, spacing: 12) {
                    Text(edition.displayStyle).font(.system(size: 30, weight: .bold))
                    if let arabicStyle {
                        Text(arabicStyle).arabic(24).foregroundStyle(Theme.labelSecondary)
                    }
                }
                .accessibilityAddTraits(.isHeader)
                HStack(spacing: 4) {
                    if let reciter = catalog.reciter(of: edition) {
                        NameLink(title: reciter.displayName) { router.open(.reciter(reciter)) }
                        Text(verbatim: "·")
                    }
                    Text(metadata(queue))
                }
                .font(.system(size: 12.5))
                .foregroundStyle(Theme.labelSecondary)
                HStack(spacing: 9) {
                    PillButton(title: "Play All", symbol: "play.fill", isPrimary: true) { nowPlaying.play(queue) }
                    PillButton(title: "Shuffle", symbol: "shuffle") { nowPlaying.shuffle(queue) }
                    if edition.hasTiming {
                        CapsuleTag(title: "Āyah timing verified", symbol: "waveform")
                    }
                }
                .disabled(queue.isEmpty)
                .padding(.top, 5)
            }
            .padding(.bottom, 4)
        }
    }

    private func metadata(_ queue: [QueueItem]) -> String {
        let ayat = queue.reduce(0) { $0 + Int($1.chapter.versesCount) }
        return [
            edition.riwayah.displayName,
            String(localized: "\(queue.count) surahs"),
            String(localized: "\(ayat) āyāt"),
        ]
        .joined(separator: " · ")

    }

    /// The style's Arabic name beside it, or nil in the Arabic interface.
    private var arabicStyle: String? { Interface.isArabic ? nil : edition.arabicStyle }

    private func matches(_ chapter: Chapter, trimmed: String) -> Bool {
        trimmed.asciiDigits == "\(chapter.id)" ||
            chapter.name.matches(trimmed) || chapter.translatedName.matches(trimmed) || chapter.arabicName.matches(trimmed)
    }
}
