import Shared
import SwiftUI

/// Selects the active surah or the newest unfinished session to resume.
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

/// Continue Listening hero card shared by Home (with progress track) and History (with full ayah/time readout).
struct ContinueCard: View {
    let recording: SurahRecording
    let session: ListeningSession?
    let isCurrent: Bool
    var showProgressBar: Bool = true

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let chapter = catalog.chapter(recording.chapterId)
        let edition = catalog.edition(of: recording)
        let reciter = catalog.reciter(of: recording)
        let canOpenRecording = edition != nil && reciter != nil
        let isAvailable = isCurrent || catalog.item(for: recording) != nil
        let resumeOrPlay: () -> Void = {
            if let session, !isCurrent {
                playback.resume(session, in: catalog)
            } else {
                playback.togglePlay()
            }
        }

        HStack(spacing: 14) {
            Button {
                if let edition, let reciter {
                    navigator.openRecording(edition, of: reciter, chapterId: recording.chapterId)
                }
            } label: {
                HStack(spacing: 14) {
                    SurahTile(chapterId: recording.chapterId, size: 68, radius: 14)

                    VStack(alignment: .leading, spacing: 3) {
                        Text("Continue listening")
                            .font(.caption2.weight(.semibold))
                            .textCase(.uppercase)
                            .tracking(0.5)
                            .foregroundStyle(Theme.labelSecondary)

                        HStack(alignment: .firstTextBaseline, spacing: 6) {
                            Text(chapter?.displayName ?? String(localized: "Surah \(recording.chapterId)").localizedDigits)
                                .font(.headline)
                                .foregroundStyle(.primary)
                                .lineLimit(1)
                                .layoutPriority(1)
                            if let arabic = chapter?.secondaryName {
                                Text(arabic)
                                    .arabic(15, relativeTo: .callout)
                                    .foregroundStyle(Theme.labelSecondary)
                                    .lineLimit(1)
                            }
                        }

                        if !showProgressBar {
                            Text(verbatim: historyReciterDetail(edition: edition))
                                .font(.footnote)
                                .foregroundStyle(Theme.labelSecondary)
                                .lineLimit(1)
                        }

                        if isCurrent, let player = playback.player {
                            Watching(player.clock) { clock in
                                liveSubtitle(ayah: clock.ayah, elapsed: clock.elapsed, duration: player.duration, chapter: chapter)
                            }
                        } else if let session {
                            storedSubtitle(session: session, chapter: chapter)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(!canOpenRecording)
            .accessibilityHint(canOpenRecording ? Text("Show this surah in its recording") : Text(verbatim: ""))

            ContinuePlayButton(
                player: playback.player,
                isCurrent: isCurrent,
                isAvailable: isAvailable,
                action: resumeOrPlay
            )
        }
        .padding(.vertical, 12)
        .padding(.leading, 12)
        .padding(.trailing, 14)
        .tilawaCard(radius: 22)
        .contextMenu {
            RecordingActions(recording: recording, play: isAvailable ? resumeOrPlay : nil)
        }
    }

    private func historyReciterDetail(edition: RecitationEdition?) -> String {
        let reciterName = catalog.reciterName(of: recording)
        let styleText = edition?.recordingName ?? recording.displayStyle
        let riwayahText = catalog.riwayahShortName(of: recording)
        var parts = [reciterName, styleText]
        if !riwayahText.isEmpty {
            parts.append(riwayahText)
        }
        return parts.joined(separator: " · ")
    }

    @ViewBuilder
    private func liveSubtitle(ayah: Int32?, elapsed: Double, duration: Double, chapter: Chapter?) -> some View {
        if showProgressBar {
            let reciterText = catalog.reciterName(of: recording)
            let subtitleText = ayah.map { "\(reciterText) · \(String(localized: "Āyah \($0)").localizedDigits)" } ?? reciterText
            Text(subtitleText)
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .lineLimit(1)
            progressLine(elapsed: elapsed, duration: duration)
        } else {
            Text(fullPositionLine(ayah: ayah, elapsed: elapsed, duration: duration, chapter: chapter, isStopped: false))
                .font(.footnote.weight(.semibold).monospacedDigit())
                .foregroundStyle(accent)
                .lineLimit(1)
        }
    }

    @ViewBuilder
    private func storedSubtitle(session: ListeningSession, chapter: Chapter?) -> some View {
        let elapsed = Double(session.positionMs) / 1000
        let duration = Double(session.durationMs) / 1000
        if showProgressBar {
            let reciterText = catalog.reciterName(of: recording)
            let subtitleText = session.ayah.map { "\(reciterText) · \(String(localized: "Āyah \($0)").localizedDigits)" } ?? reciterText
            Text(subtitleText)
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .lineLimit(1)
            progressLine(elapsed: elapsed, duration: duration)
        } else {
            Text(fullPositionLine(ayah: session.ayah, elapsed: elapsed, duration: duration, chapter: chapter, isStopped: true))
                .font(.footnote.weight(.semibold).monospacedDigit())
                .foregroundStyle(accent)
                .lineLimit(1)
        }
    }

    private func progressLine(elapsed: Double, duration: Double) -> some View {
        HStack(spacing: 8) {
            ProgressTrack(fraction: duration > 0 ? elapsed / duration : 0, height: 3, forceLTR: true)
            if duration > elapsed {
                Text(String(localized: "\((duration - elapsed).clockTime) left").localizedDigits)
                    .font(.caption2.monospacedDigit())
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
            }
        }
        .padding(.top, 4)
    }

    private func fullPositionLine(ayah: Int32?, elapsed: Double, duration: Double, chapter: Chapter?, isStopped: Bool) -> String {
        var parts: [String] = []
        if let ayah, let chapter {
            parts.append(String(localized: "Āyah \(ayah) of \(chapter.versesCount)").localizedDigits)
        } else {
            parts.append(isStopped ? String(localized: "Stopped at \(elapsed.clockTime)").localizedDigits : elapsed.clockTime)
        }
        if duration > elapsed {
            parts.append(String(localized: "\((duration - elapsed).clockTime) left").localizedDigits)
        }
        return parts.joined(separator: " · ")
    }
}

private struct ContinuePlayButton: View {
    let player: PlaybackController?
    let isCurrent: Bool
    let isAvailable: Bool
    let action: () -> Void

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        if isCurrent, let player {
            Watching(player) { observed in
                button(isPause: observed.isActive)
            }
        } else {
            button(isPause: false)
        }
    }

    private func button(isPause: Bool) -> some View {
        Button(action: action) {
            Image(systemName: isPause ? "pause.fill" : "play.fill")
                .font(.body)
                .foregroundStyle(accentChoice.onColor)
                .frame(width: 46, height: 46)
                .background(accent, in: Circle())
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .disabled(!isAvailable)
        .accessibilityLabel(isPause ? "Pause" : "Resume")
    }
}
