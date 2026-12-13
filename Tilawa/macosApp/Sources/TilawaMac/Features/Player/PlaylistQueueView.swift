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
                    // The grip's and the menu's widths keep it in line with the rows below.
                    track(current, isCurrent: true, select: { selection = nil }, play: nowPlaying.player.play) {
                        Color.clear.frame(width: 26, height: 1)
                    } actions: {
                        RecordingActions(recording: current.recording, play: nowPlaying.player.play, showsQueueInsertion: false)
                    }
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
                    queueRow(entry, previous: nil, next: nil)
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
        return track(entry.item, isCurrent: false, isSelected: selection == entry.id, showsDragHandle: true,
                     select: { selection = entry.id }, play: play) {
            RowMenu(label: "Queue actions for \(entry.item.chapter.displayName)", width: 26) {
                actions(for: entry, previous: previous, next: next, play: play)
            }
        } actions: {
            actions(for: entry, previous: previous, next: next, play: play)
        }
    }

    /// The shared surah row, narrowed for the panel: no heart or āyāt, and
    /// the byline under the name.
    private func track<Control: View, Actions: View>(
        _ item: QueueItem, isCurrent: Bool, isSelected: Bool = false, showsDragHandle: Bool = false,
        select: @escaping () -> Void, play: @escaping () -> Void,
        @ViewBuilder control: () -> Control, @ViewBuilder actions: @escaping () -> Actions
    ) -> some View {
        SurahRow(
            recording: item.recording,
            chapter: item.chapter,
            isCurrent: isCurrent,
            isSelected: isSelected,
            showsDragHandle: showsDragHandle,
            reservesDragHandle: !showsDragHandle,
            showsFavorite: false,
            linksToRecording: true,
            showsAyat: false,
            audio: item.audioURL,
            titleWeight: .semibold,
            spacing: 5,
            horizontalPadding: 7,
            height: 49,
            cornerRadius: 9,
            select: select,
            play: play,
            subtitle: {
                RecordingByline(recording: item.recording)
                    .font(.system(size: 11))
                    .foregroundStyle(Theme.labelSecondary)
            },
            detail: { EmptyView() },
            trailing: { EmptyView() },
            control: control,
            actions: actions
        )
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
