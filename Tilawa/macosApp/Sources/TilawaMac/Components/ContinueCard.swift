import Shared
import SwiftUI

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
