import Shared
import SwiftUI

/// Queue shown in place inside Now Playing: collapsible Listened entries and reorderable Up Next. The mini player
/// above it shows what is playing.
struct QueueList: View {
    @EnvironmentObject private var nowPlaying: NowPlaying
    @State private var showListened = false
    @State private var isReordering = false

    var body: some View {
        let playedEntries = Array(nowPlaying.played)
        let upcomingEntries = Array(nowPlaying.upcoming)

        List {
            if !playedEntries.isEmpty {
                Section {
                    if showListened {
                        ForEach(playedEntries) { entry in
                            SurahRow(
                                recording: entry.item.recording,
                                chapter: entry.item.chapter,
                                subtitle: "\(entry.item.reciter.displayName) · \(entry.item.edition.recordingName)",
                                isCurrent: false,
                                isDimmed: true,
                                audioURL: entry.item.audioURL,
                                play: { nowPlaying.playPlayed(entry.id) }
                            ) {
                                RecordingActions(recording: entry.item.recording, play: { nowPlaying.playPlayed(entry.id) })
                            }
                        }
                    }
                } header: {
                    Button {
                        withAnimation { showListened.toggle() }
                    } label: {
                        HStack {
                            Text(String(localized: "Listened · \(playedEntries.count) surah").localizedDigits)
                            Spacer()
                            Image(systemName: showListened ? "chevron.up" : "chevron.down")
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
            }

            Section {
                if upcomingEntries.isEmpty {
                    VStack(spacing: 8) {
                        Image(systemName: "text.line.first.and.arrowtriangle.forward")
                            .font(.title2.weight(.light))
                            .foregroundStyle(Theme.labelTertiary)
                        Text("Nothing up next")
                            .font(.headline)
                        Text("Choose Play Next or Add to Queue from any surah’s ⋯ menu.")
                            .font(.footnote)
                            .foregroundStyle(Theme.labelSecondary)
                            .multilineTextAlignment(.center)
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 24)
                } else {
                    ForEach(Array(upcomingEntries.enumerated()), id: \.element.id) { index, entry in
                        let prev = index > 0 ? upcomingEntries[index - 1].id : nil
                        let next = index + 1 < upcomingEntries.count ? upcomingEntries[index + 1].id : nil
                        let play = { nowPlaying.playQueued(entry.id) }
                        SurahRow(
                            recording: entry.item.recording,
                            chapter: entry.item.chapter,
                            subtitle: "\(entry.item.reciter.displayName) · \(entry.item.edition.recordingName)",
                            isCurrent: false,
                            audioURL: entry.item.audioURL,
                            showsReorderHandle: isReordering,
                            play: play
                        ) {
                            RecordingActions(
                                recording: entry.item.recording,
                                play: play,
                                showsQueueInsertion: false,
                                moveUp: prev.map { target in { nowPlaying.moveQueued(entry.id, to: target) } },
                                moveDown: next.map { target in { nowPlaying.moveQueued(entry.id, to: target) } }
                            )
                            Divider()
                            Button(role: .destructive) {
                                nowPlaying.removeQueued(entry.id)
                            } label: {
                                Label("Remove from Queue", systemImage: "trash")
                            }
                        }
                        .deleteDisabled(isReordering)
                        .swipeActions(edge: .trailing) {
                            Button(role: .destructive) {
                                nowPlaying.removeQueued(entry.id)
                            } label: {
                                Label("Remove", systemImage: "trash")
                            }
                            .tint(.red)
                        }
                    }
                    .onMove { source, destination in
                        nowPlaying.moveQueued(entries: upcomingEntries, fromOffsets: source, toOffset: destination)
                    }
                }
            } header: {
                HStack {
                    HStack(spacing: 6) {
                        Text("Up Next")
                        if !upcomingEntries.isEmpty {
                            Text(upcomingEntries.count.localizedString)
                                .foregroundStyle(Theme.labelSecondary)
                        }
                    }
                    Spacer()
                    if !upcomingEntries.isEmpty {
                        HStack(spacing: 14) {
                            Button(isReordering ? "Done" : "Edit") {
                                isReordering.toggle()
                            }
                            .textCase(nil)
                            Button("Clear") {
                                isReordering = false
                                nowPlaying.clearUpcoming()
                            }
                            .textCase(nil)
                            .accessibilityLabel("Clear Upcoming Queue")
                        }
                    }
                }
            }
        }
        .listStyle(.insetGrouped)
        .scrollContentBackground(.hidden)
    }
}
