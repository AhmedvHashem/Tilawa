import Combine
import Shared
import SwiftUI

/// The surah being listened to, then one flat history, newest first and
/// grouped by day.
struct RecentlyPlayedView: View {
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
        var minuteBucket: Int64 = 0
        var resumable: ListeningSession?
        var continuing: SurahRecording?
        var shownContinuing: SurahRecording?
        var earlierEmpty = true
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
            if resolved.continuing == nil && resolved.earlierEmpty {
                StateMessage(
                    symbol: "clock",
                    title: "Nothing listened to yet",
                    message: "Surahs you listen to appear here, newest first, so you can pick up where you stopped."
                )
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 28) {
                        LibraryCatalogNotice()
                        if let recording = resolved.shownContinuing {
                            VStack(alignment: .leading, spacing: 12) {
                                SectionHeading(title: "Continue listening")
                                ContinueCard(
                                    recording: recording,
                                    session: resolved.resumable,
                                    isCurrent: resolved.currentRecording?.sameTrack(other: recording) ?? false,
                                    isActive: isActive
                                )
                            }
                        }
                        if !resolved.earlierEmpty || resolved.shownContinuing == nil {
                            historyList(entries: resolved.entries, count: resolved.filteredCount)
                        }
                    }
                    .padding(.horizontal, 32)
                    .padding(.top, 26)
                    .padding(.bottom, 32)
                }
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
            && snapshot.minuteBucket == minuteBucket
        {
            return snapshot
        }

        let isCurrentRecording: (SurahRecording) -> Bool = { recording in
            currentRecording.map { $0.sameTrack(other: recording) } ?? false
        }
        let state = ContinueState(sessions: sessions, current: currentRecording, catalog: catalog)
        let resumable = state.resumable
        let continuing = state.continuing
        let earlier = state.earlier
        let queryKey = catalog.searchKey(for: query)
        let queryNumber = Int32(queryKey)
        let shownContinuing = continuing.flatMap {
            catalog.matches($0, queryKey: queryKey, queryNumber: queryNumber) ? $0 : nil
        }
        let filtered = (!earlier.isEmpty || shownContinuing == nil)
            ? (queryKey.isEmpty ? earlier : earlier.filter {
                catalog.matches($0.recording, queryKey: queryKey, queryNumber: queryNumber)
            })
            : []

        snapshot.sessions = sessions
        snapshot.currentRecording = currentRecording
        snapshot.query = query
        snapshot.catalogLoaded = catalog.isLoaded
        snapshot.minuteBucket = minuteBucket
        snapshot.resumable = resumable
        snapshot.continuing = continuing
        snapshot.shownContinuing = shownContinuing
        snapshot.earlierEmpty = earlier.isEmpty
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
                chapter: catalog.chapter(session.recording.chapterId),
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

/// Resume, or Pause while this surah plays. Watches the player only while active
/// and current so hidden history skips updates.
private struct ResumeButton: View {
    let player: PlaybackController?
    let isCurrent: Bool
    let isActive: Bool
    let resume: () -> Void

    var body: some View {
        if isActive, isCurrent, let player {
            Watching(player) { observed in
                let canPause = observed.isActive
                PillButton(
                    title: canPause ? "Pause" : "Resume",
                    symbol: canPause ? "pause.fill" : "play.fill",
                    isPrimary: true,
                    action: canPause ? observed.pause : resume
                )
            }
        } else {
            PillButton(
                title: "Resume",
                symbol: "play.fill",
                isPrimary: true,
                action: resume
            )
        }
    }
}

/// A history row: the shared surah row, with the byline under the name, then
/// the riwayah, saved position and when.
struct HistoryRow: View {
    let session: ListeningSession
    let chapter: Chapter?
    let riwayah: String
    let isAvailable: Bool
    let isCurrent: Bool
    let positionLabel: String
    let timeLabel: String
    let isSelected: Bool
    let select: () -> Void
    let resume: () -> Void
    let remove: () -> Void

    var body: some View {
        SurahRow(
            recording: session.recording,
            chapter: chapter,
            isCurrent: isCurrent,
            isSelected: isSelected,
            isAvailable: isAvailable,
            linksToRecording: true,
            showsAyat: false,
            showsTime: false,
            spacing: 11,
            horizontalPadding: 10,
            height: 46,
            cornerRadius: 8,
            primaryActionLabel: "Resume",
            select: select,
            play: resume
        ) {
            RecordingByline(recording: session.recording)
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
        } detail: {
            Text(isAvailable ? riwayah : String(localized: "Unavailable"))
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
                .frame(width: 96, alignment: .leading)
            VStack(spacing: 3) {
                Text(verbatim: positionLabel)
                    .font(.system(size: 11).monospacedDigit())
                    .foregroundStyle(Theme.labelSecondary)
                    .fixedSize()
                ProgressTrack(fraction: session.durationMs > 0
                    ? Double(session.positionMs) / Double(session.durationMs) : 0)
            }
            .frame(width: 116)
            .environment(\.layoutDirection, .leftToRight)
        } trailing: {
            Text(timeLabel)
                .font(.system(size: 11).monospacedDigit())
                .foregroundStyle(Theme.labelSecondary)
                .frame(width: 76, alignment: .trailing)
        } control: {
            Button(action: remove) {
                Image(systemName: "xmark")
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundStyle(Theme.labelTertiary)
                    .frame(width: 28, height: 28)
                    .contentShape(Rectangle())
            }
            .buttonStyle(PressFeedback(.icon))
            .help("Remove from history")
            .accessibilityLabel("Remove from history")
        } actions: {
            RecordingActions(recording: session.recording, play: isAvailable ? resume : nil)
            Divider()
            Button("Remove from History", action: remove)
        }
        .accessibilityValue(Text(verbatim: "\(positionLabel), \(timeLabel)"))
    }
}

extension Date {
    init(milliseconds: Int64) { self.init(timeIntervalSince1970: Double(milliseconds) / 1000) }
}

/// The surah to continue, shared by Home and History: the one in the player, or
/// with the player empty the newest unfinished session. It is not history yet,
/// so `earlier` leaves it out until another surah takes its place.
struct ContinueState {
    let resumable: ListeningSession?
    let continuing: SurahRecording?
    let earlier: [ListeningSession]

    @MainActor init(sessions: [ListeningSession], current: SurahRecording?, catalog: Catalog) {
        let resumable = current == nil ? sessions.first { session in
            guard let item = catalog.item(for: session.recording) else { return false }
            return session.resumePositionMs(currentRevision: item.edition.revision) > 0
        } : nil
        self.resumable = resumable
        continuing = current ?? resumable?.recording
        earlier = sessions.filter { session in
            session != resumable && !(current.map { $0.sameTrack(other: session.recording) } ?? false)
        }
    }
}

/// The surah in the player, live, or a stored session to resume.
struct ContinueCard: View {
    let recording: SurahRecording
    let session: ListeningSession?
    let isCurrent: Bool
    let isActive: Bool

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback

    var body: some View {
        let chapter = catalog.chapter(recording.chapterId)
        let isTimed = catalog.item(for: recording)?.edition.hasTiming ?? false
        let isAvailable = catalog.item(for: recording) != nil
        let resume: () -> Void = {
            if let session, !isCurrent { playback.resume(session, in: catalog) } else { playback.player?.play() }
        }

        HStack(spacing: 16) {
            SurahTile(chapterId: recording.chapterId, size: 88, radius: 12)
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 8) {
                    SurahTitle(
                        title: chapter?.displayName ?? String(localized: "Surah \(recording.chapterId)"),
                        arabic: chapter?.secondaryName, recording: recording, arabicSize: 15
                    )
                    .font(.system(size: 16, weight: .semibold))
                    if isTimed { Tag(title: "Sync", symbol: "waveform") }
                }
                RecordingByline(recording: recording, showsRiwayah: true)
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
                if isCurrent, isActive, let player = playback.player {
                    Watching(player.clock) { clock in
                        positionLine(ayah: clock.ayah, elapsed: clock.elapsed,
                                     duration: player.duration, chapter: chapter, isStopped: false)
                    }
                } else if let session {
                    positionLine(ayah: session.ayah, elapsed: Double(session.positionMs) / 1000,
                                 duration: Double(session.durationMs) / 1000, chapter: chapter, isStopped: true)
                }
            }
            Spacer(minLength: 0)
            ResumeButton(player: playback.player, isCurrent: isCurrent, isActive: isActive, resume: resume)
                .disabled(!isAvailable)
            RowMenu(label: "More actions") {
                RecordingActions(recording: recording, play: isAvailable ? resume : nil)
            }
        }
        .padding(14)
        .card()
        .tracksRowHover()
    }

    /// "Āyah 12 of 286 · 1:58:20 left", or the time when the recording is untimed.
    private func positionLine(ayah: Int32?, elapsed: Double, duration: Double, chapter: Chapter?, isStopped: Bool) -> some View {
        var parts: [String] = []
        if let ayah, let chapter {
            parts.append(String(localized: "Āyah \(ayah) of \(chapter.versesCount)"))
        } else {
            parts.append(isStopped ? String(localized: "Stopped at \(elapsed.clockTime)") : elapsed.clockTime)
        }
        if duration > elapsed { parts.append(String(localized: "\((duration - elapsed).clockTime) left")) }
        return Text(parts.joined(separator: " · "))
            .font(.system(size: 11).monospacedDigit())
            .foregroundStyle(Theme.labelSecondary)
    }
}

extension PlaybackActions {
    /// Resumes a history session in its recording's queue. It restarts from the top
    /// when heard to completion or if the edition's master revision changed.
    @MainActor func resume(_ session: ListeningSession, in catalog: Catalog) {
        if currentRecordingValue?.sameTrack(other: session.recording) == true {
            player?.play()
            return
        }
        guard let item = catalog.item(for: session.recording) else { return }
        let queue = catalog.queue(item.edition)
        let start = queue.firstIndex { $0.chapter.id == item.chapter.id } ?? 0
        play(queue, startingAt: start, positionMs: session.resumePositionMs(currentRevision: item.edition.revision))
    }
}

extension ListeningSession {
    /// "12:40 / 1:58:20", the saved position and the surah's length.
    var positionLabel: String {
        "\((Double(positionMs) / 1000).clockTime) / \((Double(durationMs) / 1000).clockTime)"
    }
}
