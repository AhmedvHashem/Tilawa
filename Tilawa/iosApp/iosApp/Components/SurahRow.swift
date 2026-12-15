import Shared
import SwiftUI

/// Reusable surah row across Reciter Detail, Home, History, Favorites, Collections, and Queue.
struct SurahRow<Actions: View>: View {
    let recording: SurahRecording
    let chapter: Chapter?
    let subtitle: String
    let isCurrent: Bool
    var isDimmed: Bool = false
    var isAvailable: Bool = true
    var showsFavoriteButton: Bool = false
    var showsDuration: Bool = true
    var audioURL: URL? = nil
    var progress: Double? = nil
    var progressLabel: String? = nil
    var trailingText: String? = nil
    var showsMoreButton: Bool = true
    var useStageSurface: Bool = false
    let play: () -> Void
    @ViewBuilder let actions: () -> Actions

    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        let activeAccent = useStageSurface ? accentChoice.darkStageColor : accent
        let title = chapter?.displayName ?? String(localized: "Surah \(recording.chapterId)").localizedDigits
        let secondaryName = chapter?.secondaryName
        let primaryLabel = chapter?.spokenName ?? title
        let accessibilityDetail = [subtitle, progressLabel].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", ")

        HStack(spacing: 8) {
            Button {
                guard isAvailable else { return }
                TilawaHaptics.impact(.light)
                play()
            } label: {
                HStack(spacing: 12) {
                    numberTile(activeAccent: activeAccent)

                    VStack(alignment: .leading, spacing: 2) {
                        HStack(alignment: .firstTextBaseline, spacing: 6) {
                            Text(title)
                                .font(.body.weight(isCurrent ? .semibold : .regular))
                                .foregroundStyle(
                                    isCurrent
                                        ? activeAccent
                                        : (useStageSurface ? .white : (isDimmed ? Theme.labelSecondary : .primary))
                                )
                                .lineLimit(1)
                                .layoutPriority(1)
                            if let secondaryName {
                                Text(secondaryName)
                                    .arabic(14, relativeTo: .subheadline)
                                    .foregroundStyle(useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary)
                                    .lineLimit(1)
                            }
                        }
                        if !subtitle.isEmpty {
                            HStack(spacing: 6) {
                                Text(subtitle)
                                    .font(.footnote)
                                    .foregroundStyle(useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary)
                                    .lineLimit(1)
                                if showsDuration, let audioURL {
                                    SurahDurationText(
                                        url: audioURL,
                                        color: useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary
                                    )
                                }
                            }
                        }
                        if let progress {
                            VStack(alignment: .leading, spacing: 3) {
                                if let progressLabel {
                                    Text(progressLabel)
                                        .font(.caption.monospacedDigit())
                                        .foregroundStyle(useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary)
                                        .lineLimit(1)
                                }
                                ProgressTrack(fraction: progress, height: 3, forceLTR: true)
                            }
                            .padding(.top, 2)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(!isAvailable)
            .accessibilityLabel(isAvailable ? primaryLabel : String(localized: "\(primaryLabel), unavailable"))
            .accessibilityValue(accessibilityDetail)
            .accessibilityIdentifier("surah_row_\(recording.chapterId)")

            if let trailingText {
                Text(trailingText)
                    .font(.caption)
                    .foregroundStyle(useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary)
                    .lineLimit(1)
            }

            if showsFavoriteButton || showsMoreButton {
                HStack(spacing: 0) {
                    if showsFavoriteButton {
                        let isFav = userLibrary.isFavorite(recording)
                        Button {
                            TilawaHaptics.impact(.light)
                            userLibrary.toggleFavorite(recording)
                        } label: {
                            Image(systemName: isFav ? "star.fill" : "star")
                                .font(.subheadline)
                                .foregroundStyle(isFav ? activeAccent : (useStageSurface ? Theme.stageTertiaryLabel : Theme.labelTertiary))
                                .frame(minWidth: 44, minHeight: 44)
                                .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel(isFav ? String(localized: "Remove \(title) from Favorites") : String(localized: "Add \(title) to Favorites"))
                    }

                    if showsMoreButton {
                        Menu {
                            actions()
                        } label: {
                            Image(systemName: "ellipsis")
                                .font(.subheadline.weight(.semibold))
                                .foregroundStyle(useStageSurface ? Theme.stageSecondaryLabel : Theme.labelSecondary)
                                .frame(minWidth: 44, minHeight: 44)
                                .contentShape(Rectangle())
                        }
                        .accessibilityLabel("More actions for \(title)")
                    }
                }
            }
        }
        .padding(.vertical, 4)
        .padding(.horizontal, isCurrent ? 8 : 0)
        .background(
            isCurrent ? activeAccent.opacity(useStageSurface ? 0.14 : 0.08) : .clear,
            in: RoundedRectangle(cornerRadius: 12, style: .continuous)
        )
        .padding(.horizontal, isCurrent ? -8 : 0)
        .opacity(isAvailable ? 1 : 0.5)
        .contextMenu {
            actions()
        }
    }

    private func numberTile(activeAccent: Color) -> some View {
        ZStack {
            if isCurrent {
                PlayingBars(color: activeAccent)
            } else {
                Text(recording.chapterId.localizedString)
                    .font(.system(.subheadline, design: .serif, weight: .medium).monospacedDigit())
                    .minimumScaleFactor(0.75)
                    .foregroundStyle(activeAccent)
                    .lineLimit(1)
            }
        }
        .frame(width: 36, height: 36)
        .background(activeAccent.opacity(useStageSurface ? 0.18 : 0.11), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .strokeBorder(activeAccent.opacity(0.22), lineWidth: 0.5)
        }
        .opacity(isDimmed ? 0.68 : 1)
    }
}

/// Resolves and displays an individual surah's audio duration lazily once its headers are read.
struct SurahDurationText: View {
    let url: URL
    var color: Color = Theme.labelSecondary
    @Environment(\.surahLengths) private var lengths
    @State private var seconds: Double?

    var body: some View {
        Group {
            if let seconds {
                Text(verbatim: "· \(seconds.clockTime)")
                    .font(.footnote.monospacedDigit())
                    .foregroundStyle(color)
                    .lineLimit(1)
            }
        }
        .task(id: url) {
            seconds = await lengths?.seconds(for: url)
        }
    }
}
