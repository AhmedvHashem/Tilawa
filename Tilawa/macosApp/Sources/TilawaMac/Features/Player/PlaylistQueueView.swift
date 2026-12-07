import SwiftUI

struct PlaylistQueueView: View {
    @EnvironmentObject private var nowPlaying: NowPlaying
    @Environment(\.tilawaAccent) private var accent
    @State private var dragging: QueueEntry.ID?
    @State private var selection: QueueEntry.ID?
    @StateObject private var lift = RowLift()

    var body: some View {
        let entries = Array(nowPlaying.upcoming)
        // The title scrolls with the queue, and the scroll view is the panel's
        // root so the whole list passes under the toolbar's glass.
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 4) {
                Text("Now Playing")
                    .font(.title2.weight(.semibold))
                    .accessibilityAddTraits(.isHeader)
                    .padding(.leading, 4)
                    .padding(.top, 12)
                    .padding(.bottom, 8)

                if let current = nowPlaying.current {
                    // The menu's width keeps the lengths in one column.
                    track(current, isCurrent: true, play: nowPlaying.togglePlay) { Color.clear.frame(width: 26, height: 1) }
                        .background(accent.opacity(0.10), in: RoundedRectangle(cornerRadius: 9))
                        .padding(.bottom, 8)
                } else {
                    Text("Not Playing")
                        .font(.callout)
                        .foregroundStyle(Theme.labelSecondary)
                        .padding(.leading, 4)
                        .padding(.bottom, 8)
                }

                HStack {
                    sectionTitle("Up Next")
                    Spacer()
                    if !entries.isEmpty {
                        Button("Clear", action: nowPlaying.clearUpcoming)
                            .buttonStyle(.plain)
                            .foregroundStyle(accent)
                            .help("Clear upcoming surahs")
                            .accessibilityLabel("Clear Upcoming Queue")
                    }
                }
                .padding(.trailing, 4)

                if entries.isEmpty {
                    Text(nowPlaying.current == nil ? "Play a surah or add one from its menu." : "No upcoming surahs")
                        .font(.callout)
                        .foregroundStyle(Theme.labelSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .padding(.horizontal, 4)
                        .padding(.top, 6)
                }

                ForEach(Array(entries.enumerated()), id: \.element.id) { index, entry in
                    queueRow(entry, previous: index > 0 ? entries[index - 1].id : nil,
                             next: index + 1 < entries.count ? entries[index + 1].id : nil)
                        .reorderable(entry.id, order: { nowPlaying.upcoming.map(\.id) }, spacing: 4, dragging: $dragging, lift: lift,
                                     move: nowPlaying.moveQueued)
                }
            }
            .liftedRow(lift) {
                if let entry = entries.first(where: { $0.id == dragging }) {
                    track(entry.item, isCurrent: false, play: {}) { menuGlyph }
                        .modifier(QueueRowFill(isSelected: selection == entry.id))
                }
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 12)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .onChange(of: dragging) { if let id = $0 { selection = id } }
    }

    private func sectionTitle(_ title: LocalizedStringKey) -> some View {

        Text(title)
            .font(.system(size: 12, weight: .semibold))
            .foregroundStyle(Theme.labelSecondary)
            .padding(.leading, 4)
            .accessibilityAddTraits(.isHeader)
    }

    private func queueRow(_ entry: QueueEntry, previous: QueueEntry.ID?, next: QueueEntry.ID?) -> some View {
        let play = { nowPlaying.playQueued(entry.id) }
        return track(entry.item, isCurrent: false, play: play) {
            RowMenu(label: "Queue actions for \(entry.item.chapter.displayName)", width: 26) {
                actions(for: entry, previous: previous, next: next, play: play)
            }
        }
        .modifier(QueueRowFill(isSelected: selection == entry.id))
        .surahRowClicks(select: { selection = entry.id }, play: play)
        .contextMenu { actions(for: entry, previous: previous, next: next, play: play) }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(entry.item.chapter.spokenName)
        .accessibilityAddTraits(selection == entry.id ? .isSelected : [])
    }

    private func track<Trailing: View>(
        _ item: QueueItem, isCurrent: Bool, play: @escaping () -> Void, @ViewBuilder trailing: () -> Trailing
    ) -> some View {
        HStack(spacing: 5) {
            if isCurrent {
                RowPlayButton(player: nowPlaying.player, isCurrent: true, name: item.chapter.displayName, action: play)
            } else {
                // Upcoming rows play on a double-click or from their menu. The
                // handle takes the play button's width so the names line up.
                DragHandle().frame(width: 26)
            }
            NumberTile(number: item.chapter.id)
                .padding(.trailing, 4)
            VStack(alignment: .leading, spacing: 3) {
                SurahTitle(title: item.chapter.displayName, arabic: item.chapter.secondaryName, recording: item.recording)
                    .font(.system(size: 13, weight: .semibold))
                RecordingByline(recording: item.recording)
                    .font(.system(size: 11))
                    .foregroundStyle(Theme.labelSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            SurahLength(url: item.audioURL)
            trailing()
        }
        .padding(.horizontal, 7)
        .frame(minHeight: 49)
    }

    private var menuGlyph: some View {
        Image(systemName: "ellipsis")
            .foregroundStyle(Theme.labelSecondary)
            .frame(width: 26, height: 28)
    }

    private func actions(for entry: QueueEntry, previous: QueueEntry.ID?, next: QueueEntry.ID?,
                         play: @escaping () -> Void) -> some View {
        Group {
            RecordingActions(recording: entry.item.recording, play: play, showsQueueInsertion: false)
            Divider()
            Button("Move Up") {
                if let previous { nowPlaying.moveQueued(entry.id, to: previous) }
            }
            .disabled(previous == nil)
            Button("Move Down") {
                if let next { nowPlaying.moveQueued(entry.id, to: next) }
            }
            .disabled(next == nil)
            Button("Remove from Queue") { nowPlaying.removeQueued(entry.id) }
        }
    }
}

/// An upcoming row's fill: the selection's accent, a quiet gray under the
/// pointer, and nothing at rest.
private struct QueueRowFill: ViewModifier {
    let isSelected: Bool

    @Environment(\.tilawaAccent) private var accent
    @State private var isHovered = false

    func body(content: Content) -> some View {
        content
            .background(isSelected ? accent.opacity(0.20) : isHovered ? Theme.segment.opacity(0.5) : .clear,
                        in: RoundedRectangle(cornerRadius: 9))
            .environment(\.isRowHovered, isHovered)
            .onHover { isHovered = $0 }
    }
}
