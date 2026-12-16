import Combine
import Shared
import SwiftUI

/// Listening history grouped by day above `ContinueCard`.
struct HistoryView: View {
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.listeningHistory) private var history
    @Environment(\.playbackActions) private var playback

    @State private var sessions: [ListeningSession] = []
    @State private var current: SurahRecording?
    @State private var query = ""
    @State private var confirmingClear = false

    var body: some View {
        let state = ContinueState(sessions: sessions, current: current, catalog: catalog)
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let shownContinuing = state.continuing.flatMap {
            catalog.matches($0, queryKey: queryKey, queryNumber: queryNumber) ? $0 : nil
        }
        let filteredEarlier = queryKey.isEmpty
            ? state.earlier
            : state.earlier.filter { catalog.matches($0.recording, queryKey: queryKey, queryNumber: queryNumber) }
        let groups = groupedSessions(filteredEarlier)
        let sessionCountText = String(localized: "\(sessions.count) sessions").localizedDigits

        Group {
            if state.continuing == nil && state.earlier.isEmpty {
                VStack(spacing: 0) {
                    if catalog.failure != nil {
                        OfflineBanner()
                            .padding(.horizontal, 16)
                            .padding(.top, 10)
                    }
                    StateMessage(
                        symbol: "clock",
                        title: "No listening history",
                        message: "Surahs you play appear here, newest first, grouped by day."
                    )
                }
                .background(Theme.background)
            } else {
                List {
                    if catalog.failure != nil {
                        Section {
                            OfflineBanner()
                        }
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
                    }

                    if let continuing = shownContinuing {
                        Section {
                            ContinueCard(
                                recording: continuing,
                                session: state.resumable,
                                isCurrent: current?.sameTrack(other: continuing) ?? false,
                                showProgressBar: false
                            )
                        } header: {
                            if !sessions.isEmpty {
                                Text(sessionCountText)
                                    .font(.footnote.monospacedDigit())
                                    .foregroundStyle(Theme.labelSecondary)
                                    .textCase(nil)
                            }
                        }
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
                    }

                    if groups.isEmpty && !query.isEmpty && shownContinuing == nil {
                        Section {
                            StateMessage(
                                symbol: "magnifyingglass",
                                title: "No session matches “\(query)”"
                            )
                            .frame(minHeight: 220)
                        }
                        .listRowBackground(Color.clear)
                    } else {
                        ForEach(Array(groups.enumerated()), id: \.element.title) { groupIndex, group in
                            Section {
                                ForEach(group.sessions, id: \.recording) { session in
                                    let item = catalog.item(for: session.recording)
                                    let isUnavailable = catalog.isLoaded && item == nil
                                    let resume = { playback.resume(session, in: catalog) }
                                    let progress = session.durationMs > 0
                                        ? Double(session.positionMs) / Double(session.durationMs)
                                        : 0
                                    SurahRow(
                                        recording: session.recording,
                                        chapter: catalog.chapter(session.recording.chapterId),
                                        subtitle: rowSubtitle(for: session),
                                        isCurrent: current?.sameTrack(other: session.recording) ?? false,
                                        isDimmed: isUnavailable,
                                        isAvailable: !isUnavailable,
                                        showsDuration: false,
                                        progress: progress,
                                        progressLabel: session.positionLabel,
                                        trailingText: isUnavailable
                                            ? String(localized: "Unavailable")
                                            : HistoryTimeFormatting.timeLabel(for: Date(milliseconds: session.lastPlayedAtMs)),
                                        play: resume
                                    ) {
                                        RecordingActions(
                                            recording: session.recording,
                                            play: item != nil ? resume : nil,
                                            removeFromHistory: { history?.remove(session) }
                                        )
                                    }
                                    .swipeActions(edge: .trailing) {
                                        Button(role: .destructive) {
                                            history?.remove(session)
                                        } label: {
                                            Label("Remove", systemImage: "trash")
                                        }
                                    }
                                }
                            } header: {
                                if groupIndex == 0 && shownContinuing == nil && !sessions.isEmpty {
                                    HStack {
                                        Text(group.title)
                                        Spacer()
                                        Text(sessionCountText)
                                            .font(.footnote.monospacedDigit())
                                            .foregroundStyle(Theme.labelSecondary)
                                            .textCase(nil)
                                    }
                                } else {
                                    Text(group.title)
                                }
                            }
                        }
                    }
                }
                .listStyle(.insetGrouped)
            }
        }
        .navigationTitle("History")
        .searchable(text: $query, prompt: "Search history")
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button("Clear") {
                    confirmingClear = true
                }
                .disabled(sessions.isEmpty)
            }
        }
        .confirmationDialog("Clear all listening history?", isPresented: $confirmingClear) {
            Button("Clear History", role: .destructive) {
                history?.clearHistory()
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Every resume point on this device is removed.")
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

    private func rowSubtitle(for session: ListeningSession) -> String {
        let reciterName = catalog.reciterName(of: session.recording)
        let styleText = catalog.edition(of: session.recording)?.recordingName ?? session.recording.displayStyle
        let riwayahText = catalog.riwayahShortName(of: session.recording)
        var parts = [reciterName, styleText]
        if !riwayahText.isEmpty {
            parts.append(riwayahText)
        }
        return parts.joined(separator: " · ")
    }

    private func groupedSessions(_ items: [ListeningSession]) -> [(title: String, sessions: [ListeningSession])] {
        let now = Date()
        let calendar = Calendar.current
        var groups: [(title: String, sessions: [ListeningSession])] = []
        for session in items {
            let title = HistoryTimeFormatting.dayGroupTitle(for: Date(milliseconds: session.lastPlayedAtMs), now: now, calendar: calendar)
            if groups.last?.title == title {
                groups[groups.count - 1].sessions.append(session)
            } else {
                groups.append((title: title, sessions: [session]))
            }
        }
        return groups
    }
}
