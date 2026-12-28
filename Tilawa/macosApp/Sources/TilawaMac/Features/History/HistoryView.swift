import Combine
import Shared
import SwiftUI

/// Listening history, newest first and
/// grouped by day.
struct HistoryView: View {
    let isActive: Bool
    let query: String

    @Environment(\.listeningHistory) private var history
    @Environment(\.playbackActions) private var playback
    @EnvironmentObject private var catalog: Catalog
    @State private var snapshot = FrozenSnapshot()
    @State private var renderTick: UInt = 0
    @State private var selection: SurahRecording?

    private final class FrozenSnapshot {
        var sessions: [ListeningSession] = []
        var currentRecording: SurahRecording?
        var query = ""
        var catalogLoaded = false
        var importsRevision = 0
        var minuteBucket: Int64 = 0
        var entries: [HistoryListEntry] = []
        var filteredCount = 0
        var hasComputed = false
    }

    private static let monthYearFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.setLocalizedDateFormatFromTemplate("MMMMy")
        return formatter
    }()

    private static let relativeTimeFormatter: RelativeDateTimeFormatter = {
        let formatter = RelativeDateTimeFormatter()
        formatter.unitsStyle = .abbreviated
        formatter.dateTimeStyle = .numeric
        return formatter
    }()

    private static let shortTimeFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.dateStyle = .none
        formatter.timeStyle = .short
        return formatter
    }()

    private static let weekdayFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.setLocalizedDateFormatFromTemplate("EEE")
        return formatter
    }()

    private static let monthDayFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.setLocalizedDateFormatFromTemplate("MMMd")
        return formatter
    }()

    var body: some View {
        let _ = renderTick
        let liveSessions = isActive ? (history?.sessions ?? []) : snapshot.sessions
        let liveCurrent = isActive ? playback.currentRecordingValue : snapshot.currentRecording
        let minuteBucket = isActive ? Int64(Date().timeIntervalSince1970 / 60) : snapshot.minuteBucket
        let resolved = resolvedState(
            sessions: liveSessions,
            currentRecording: liveCurrent,
            minuteBucket: minuteBucket
        )

        Group {
            if resolved.sessions.isEmpty {
                StateMessage(
                    symbol: "clock",
                    title: "Nothing listened to yet",
                    message: "Surahs you listen to appear here, newest first, so you can pick up where you stopped."
                )
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 28) {
                        LibraryCatalogNotice()
                        historyList(entries: resolved.entries, count: resolved.filteredCount)
                    }
                    .padding(.horizontal, 32)
                    .padding(.top, 26)
                    .padding(.bottom, 32)
                }
                .pauseHoverDuringMotion()
            }
        }
        .onReceive(history?.$sessions.eraseToAnyPublisher() ?? Empty().eraseToAnyPublisher()) { updated in
            guard isActive else { return }
            if snapshot.sessions != updated {
                renderTick &+= 1
            }
        }
        .onReceive(playback.currentRecordingPublisher) { updated in
            guard isActive else { return }
            if snapshot.currentRecording != updated {
                renderTick &+= 1
            }
        }
    }

    private func resolvedState(
        sessions: [ListeningSession],
        currentRecording: SurahRecording?,
        minuteBucket: Int64
    ) -> FrozenSnapshot {
        if !isActive && snapshot.hasComputed {
            return snapshot
        }
        if snapshot.hasComputed
            && snapshot.sessions == sessions
            && snapshot.currentRecording == currentRecording
            && snapshot.query == query
            && snapshot.catalogLoaded == catalog.isLoaded
            && snapshot.importsRevision == catalog.importsRevision
            && snapshot.minuteBucket == minuteBucket
        {
            return snapshot
        }

        let isCurrentRecording: (SurahRecording) -> Bool = { recording in
            currentRecording.map { $0.sameTrack(other: recording) } ?? false
        }
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let filtered = queryKey.isEmpty ? sessions : sessions.filter {
            catalog.matches($0.recording, queryKey: queryKey, queryNumber: queryNumber)
        }

        snapshot.sessions = sessions
        snapshot.currentRecording = currentRecording
        snapshot.query = query
        snapshot.catalogLoaded = catalog.isLoaded
        snapshot.importsRevision = catalog.importsRevision
        snapshot.minuteBucket = minuteBucket
        snapshot.filteredCount = filtered.count
        snapshot.entries = buildEntries(filtered, isCurrentRecording: isCurrentRecording)
        snapshot.hasComputed = true
        return snapshot
    }

    // MARK: - History

    private func historyList(entries: [HistoryListEntry], count: Int) -> some View {
        VStack(alignment: .leading, spacing: 18) {
            SectionHeading(title: "History", detail: String(localized: "\(count) sessions"))
            if count == 0 {
                Text("No session matches “\(query)”")
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
            } else {
                LazyVStack(alignment: .leading, spacing: 1) {
                    ForEach(entries) { entry in
                        switch entry {
                        case .header(_, let title, let isFirst):
                            Text(title)
                                .font(.system(size: 11, weight: .semibold))
                                .textCase(.uppercase)
                                .foregroundStyle(Theme.labelSecondary)
                                .padding(.leading, 2)
                                .padding(.top, isFirst ? 0 : 17)
                                .padding(.bottom, 5)
                                .accessibilityAddTraits(.isHeader)
                        case .row(let model):
                            HistoryRow(
                                session: model.session,
                                chapter: model.chapter,
                                riwayah: model.riwayah,
                                isAvailable: model.isAvailable,
                                isCurrent: model.isCurrent,
                                positionLabel: model.positionLabel,
                                timeLabel: model.timeLabel,
                                isSelected: selection == model.session.recording,
                                select: { selection = model.session.recording },
                                resume: { playback.resume(model.session, in: catalog) },
                                remove: { history?.remove(model.session) }
                            )
                        }
                    }
                }
            }
        }
    }

    /// Today, yesterday, earlier this week, then by month, with preformatted row labels.
    private func buildEntries(
        _ sessions: [ListeningSession],
        isCurrentRecording: (SurahRecording) -> Bool
    ) -> [HistoryListEntry] {
        let now = Date()
        let calendar = Calendar.current
        let oneMinuteAgo = now.addingTimeInterval(-60)
        let oneHourAgo = now.addingTimeInterval(-3600)

        var entries: [HistoryListEntry] = []
        entries.reserveCapacity(sessions.count + 8)
        var currentTitle: String?
        var groupIndex = 0

        for session in sessions {
            let date = Date(milliseconds: session.lastPlayedAtMs)
            let groupTitle = Self.dayGroupTitle(for: date, now: now, calendar: calendar)
            if currentTitle != groupTitle {
                currentTitle = groupTitle
                entries.append(.header(id: "header-\(groupTitle)", title: groupTitle, isFirst: groupIndex == 0))
                groupIndex += 1
            }
            let positionLabel = session.positionLabel
            let timeLabel = Self.formattedTimeLabel(
                for: date,
                now: now,
                oneMinuteAgo: oneMinuteAgo,
                oneHourAgo: oneHourAgo,
                calendar: calendar
            )
            let model = HistoryRowModel(
                session: session,
                chapter: catalog.chapter(of: session.recording),
                riwayah: catalog.riwayahShortName(of: session.recording),
                isAvailable: catalog.item(for: session.recording) != nil,
                isCurrent: isCurrentRecording(session.recording),
                positionLabel: positionLabel,
                timeLabel: timeLabel
            )
            entries.append(.row(model))
        }
        return entries
    }

    private static func dayGroupTitle(for date: Date, now: Date, calendar: Calendar) -> String {
        if calendar.isDateInToday(date) {
            return String(localized: "Today")
        }
        if calendar.isDateInYesterday(date) {
            return String(localized: "Yesterday")
        }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 {
            return String(localized: "Earlier this week")
        }
        return monthYearFormatter.string(from: date)
    }

    /// Minutes for the last hour, the time today and yesterday, then the day.
    private static func formattedTimeLabel(
        for date: Date,
        now: Date,
        oneMinuteAgo: Date,
        oneHourAgo: Date,
        calendar: Calendar
    ) -> String {
        if date > oneMinuteAgo { return String(localized: "Just now") }
        if date > oneHourAgo { return relativeTimeFormatter.localizedString(for: date, relativeTo: now) }
        if calendar.isDateInToday(date) || calendar.isDateInYesterday(date) {
            return shortTimeFormatter.string(from: date)
        }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 {
            return weekdayFormatter.string(from: date)
        }
        return monthDayFormatter.string(from: date)
    }

    /// When a session was last played, as its row shows it.
    static func timeLabel(for date: Date, now: Date = Date()) -> String {
        formattedTimeLabel(for: date, now: now, oneMinuteAgo: now.addingTimeInterval(-60),
                           oneHourAgo: now.addingTimeInterval(-3600), calendar: .current)
    }
}

private enum HistoryListEntry: Identifiable {
    case header(id: String, title: String, isFirst: Bool)
    case row(HistoryRowModel)

    var id: AnyHashable {
        switch self {
        case .header(let id, _, _): id
        case .row(let model): model.session.recording
        }
    }
}

private struct HistoryRowModel {
    let session: ListeningSession
    let chapter: Chapter?
    let riwayah: String
    let isAvailable: Bool
    let isCurrent: Bool
    let positionLabel: String
    let timeLabel: String
}
