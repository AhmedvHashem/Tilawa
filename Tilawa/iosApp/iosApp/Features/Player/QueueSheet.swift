import Shared
import SwiftUI

/// Modal Queue sheet showing collapsible Listened entries, Listening Now, and reorderable Up Next.
struct QueueSheet: View {
    @EnvironmentObject private var nowPlaying: NowPlaying
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var router: AppRouter
    @Environment(\.dismiss) private var dismiss
    @State private var showListened = false
    @State private var isReordering = false

    var body: some View {
        let playedEntries = Array(nowPlaying.played)
        let upcomingEntries = Array(nowPlaying.upcoming)

        NavigationStack {
            List {
                if !playedEntries.isEmpty {
                    Section {
                        DisclosureGroup(isExpanded: $showListened) {
                            ForEach(playedEntries) { entry in
                                SurahRow(
                                    recording: entry.item.recording,
                                    chapter: entry.item.chapter,
                                    subtitle: "\(entry.item.reciter.displayName) · \(entry.item.edition.recordingName)",
                                    isCurrent: false,
                                    isDimmed: true,
                                    showsDuration: true,
                                    audioURL: entry.item.audioURL,
                                    play: { nowPlaying.playPlayed(entry.id) }
                                ) {
                                    RecordingActions(recording: entry.item.recording, play: { nowPlaying.playPlayed(entry.id) })
                                }
                            }
                        } label: {
                            HStack(spacing: 6) {
                                Text(String(localized: "Listened · \(playedEntries.count) surah").localizedDigits)
                                    .font(.footnote.weight(.semibold))
                                    .foregroundStyle(Theme.labelSecondary)
                            }
                        }
                    }
                }

                Section("Listening Now") {
                    if let current = nowPlaying.current {
                        SurahRow(
                            recording: current.recording,
                            chapter: current.chapter,
                            subtitle: "\(current.reciter.displayName) · \(current.edition.recordingName)",
                            isCurrent: true,
                            showsDuration: true,
                            audioURL: current.audioURL,
                            play: { nowPlaying.resumeOrPlay() }
                        ) {
                            RecordingActions(
                                recording: current.recording,
                                play: { nowPlaying.resumeOrPlay() },
                                showsQueueInsertion: false
                            )
                        }
                    } else {
                        Text("No surah selected")
                            .foregroundStyle(Theme.labelSecondary)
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
                                showsDuration: true,
                                audioURL: entry.item.audioURL,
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
            .environment(\.editMode, .constant(isReordering && !upcomingEntries.isEmpty ? .active : .inactive))
            .navigationTitle("Queue")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        dismiss()
                    } label: {
                        Image(systemName: "xmark")
                    }
                    .accessibilityLabel("Close")
                }
            }
        }
        .presentationDetents([.large])
        .presentationDragIndicator(.visible)
        .tilawaCollectionNamingAlert(router: router, userLibrary: userLibrary, isActiveHost: true)
    }
}
