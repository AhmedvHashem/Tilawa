import Shared
import SwiftUI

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

extension ListeningSession {
    /// "12:40 / 1:58:20", the saved position and the surah's length.
    var positionLabel: String {
        "\((Double(positionMs) / 1000).clockTime) / \((Double(durationMs) / 1000).clockTime)"
    }
}
