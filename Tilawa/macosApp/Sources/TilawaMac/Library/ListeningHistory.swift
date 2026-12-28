import Shared
import SwiftUI

typealias ListeningSession = com.hashem.tilawa.domain.model.ListeningSession

private struct ListeningHistoryKey: EnvironmentKey {
    static let defaultValue: ListeningHistory? = nil
}

extension EnvironmentValues {
    var listeningHistory: ListeningHistory? {
        get { self[ListeningHistoryKey.self] }
        set { self[ListeningHistoryKey.self] = newValue }
    }
}

/// Listening history. The shared core owns the document and its rules; this
/// updates in memory immediately on the main actor and persists asynchronously.
/// Apart from the collections because playback saves progress every 10 seconds,
/// and only History shows it: every row's star and menu watch the collections.
@MainActor
final class ListeningHistory: ObservableObject {
    @Published private(set) var sessions: [ListeningSession] = []

    private let library: api.QuranLibrary

    init(library: api.QuranLibrary) {
        self.library = library
        sessions = LibraryWriteQueue.sync { library.sessions() }
    }

    /// Reads the sessions again after the core changed them itself, as deleting an import does.
    func reload() { sessions = LibraryWriteQueue.sync { library.sessions() } }

    func record(_ recording: SurahRecording, positionMs: Int64, durationMs: Int64, ayah: Int32?) {
        let playedAtMs = Int64(Date().timeIntervalSince1970 * 1000)
        if durationMs > 0 {
            let position = min(max(positionMs, 0), durationMs)
            let previous = sessions.first { $0.recording.sameTrack(other: recording) }
            let previousBlank = previous?.recording.revision?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ?? true
            let currentBlank = recording.revision?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ?? true
            let sameRevision = previous != nil && (previousBlank || currentBlank || previous?.recording.revision == recording.revision)
            let previousHeard = sameRevision ? (previous?.heardFraction ?? 0) : 0
            let heard = min(max(max(previousHeard, Double(position) / Double(durationMs)), 0), 1)
            let mergedRecording: SurahRecording
            if recording.revision == nil, let prevRevision = previous?.recording.revision {
                mergedRecording = recording.copy(
                    editionId: recording.editionId,
                    chapterId: recording.chapterId,
                    reciterId: recording.reciterId,
                    reciterName: recording.reciterName,
                    style: recording.style,
                    riwayah: recording.riwayah,
                    provider: recording.provider,
                    revision: prevRevision,
                    reciterArabicName: recording.reciterArabicName,
                    arabicStyle: recording.arabicStyle,
                    arabicRiwayah: recording.arabicRiwayah
                )
            } else {
                mergedRecording = recording
            }
            let session = ListeningSession(
                recording: mergedRecording,
                positionMs: position,
                durationMs: durationMs,
                ayah: ayah,
                heardFraction: heard,
                lastPlayedAtMs: playedAtMs
            )
            let remaining = sessions.filter { !$0.recording.sameTrack(other: recording) }
            if remaining.isEmpty || playedAtMs >= remaining[0].lastPlayedAtMs {
                sessions = [session] + remaining
            } else {
                sessions = (remaining + [session]).sorted { $0.lastPlayedAtMs > $1.lastPlayedAtMs }
            }
        }
        LibraryWriteQueue.async {
            self.library.recordSession(
                recording: recording,
                positionMs: positionMs,
                durationMs: durationMs,
                ayah: ayah,
                playedAtMs: playedAtMs
            )
        }
    }

    func remove(_ session: ListeningSession) {
        let next = sessions.filter { !$0.recording.sameTrack(other: session.recording) }
        guard next.count != sessions.count else { return }
        sessions = next
        let recording = session.recording
        LibraryWriteQueue.async {
            self.library.removeSession(recording: recording)
        }
    }

    func clearHistory() {
        guard !sessions.isEmpty else { return }
        sessions = []
        LibraryWriteQueue.async {
            self.library.clearHistory()
        }
    }
}

extension Date {
    init(milliseconds: Int64) { self.init(timeIntervalSince1970: Double(milliseconds) / 1000) }
}

extension ListeningHistory {
    @MainActor func newestUnfinished(in catalog: Catalog) -> ListeningSession? {
        sessions.first { session in
            guard let item = catalog.item(for: session.recording) else { return false }
            return session.resumePositionMs(currentRevision: item.edition.revision) > 0
        }
    }
}
