import Shared
import SwiftUI
import UIKit

/// Reusable surah row across Reciter Detail, Home, History, Favorites, Collections, and Queue.
struct SurahRow<Actions: View>: View {
    let recording: SurahRecording
    let chapter: Chapter?
    let subtitle: String
    let isCurrent: Bool
    var isDimmed: Bool = false
    var isAvailable: Bool = true
    var showsFavoriteButton: Bool = false
    var audioURL: URL? = nil
    var progress: Double? = nil
    var progressLabel: String? = nil
    var trailingText: String? = nil
    var showsMoreButton: Bool = true
    /// The list holds several recordings, so the menu says aloud which one it acts on.
    var namesRecording: Bool = false
    var showsReorderHandle = false
    let play: () -> Void
    @ViewBuilder let actions: () -> Actions

    @Environment(\.surahLengths) private var lengths
    @State private var duration: (url: URL, text: String)?
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var downloads: Downloads
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let title = chapter?.displayName ?? String(localized: "Surah \(recording.chapterId)").localizedDigits
        let secondaryName = chapter?.secondaryName
        let primaryLabel = chapter?.spokenName ?? title
        // A saved surah's length is read from its file, with no connection.
        let key = TrackKey(recording), audioURL = downloads.isSaved(key) ? downloads.savedFile(key) : audioURL
        let time = duration?.url == audioURL ? duration?.text : nil
        let accessibilityDetail = [subtitle, time, progressLabel, downloads.state(key)?.label(offline: downloads.isOffline)].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", ")

        HStack(spacing: 8) {
            Button {
                guard isAvailable else { return }
                TilawaHaptics.impact(.light)
                play()
            } label: {
                HStack(spacing: 12) {
                    numberTile

                    VStack(alignment: .leading, spacing: 2) {
                        HStack(alignment: .firstTextBaseline, spacing: 6) {
                            Text(title)
                                .font(.body.weight(isCurrent ? .semibold : .regular))
                                .foregroundStyle(
                                    isCurrent
                                        ? accent
                                        : (isDimmed ? Theme.labelSecondary : .primary)
                                )
                                .lineLimit(1)
                                .layoutPriority(1)
                            if let secondaryName {
                                Text(secondaryName)
                                    .arabic(14, relativeTo: .subheadline)
                                    .foregroundStyle(Theme.labelSecondary)
                                    .lineLimit(1)
                            }
                        }
                        if !subtitle.isEmpty {
                            HStack(spacing: 3) {
                                Text(subtitle)
                                    .font(.footnote)
                                    .foregroundStyle(Theme.labelSecondary)
                                    .lineLimit(1)
                                if let time {
                                    // Apart from the time: digits alone read left to right, which would put it
                                    // on the far side in Arabic.
                                    Text(verbatim: "·")
                                        .font(.footnote)
                                        .foregroundStyle(Theme.labelSecondary)
                                        .accessibilityHidden(true)
                                    Text(verbatim: time)
                                        .font(.footnote.monospacedDigit())
                                        .foregroundStyle(Theme.labelSecondary)
                                        .lineLimit(1)
                                        .layoutPriority(1)
                                }
                            }
                        }
                        if let progress {
                            VStack(alignment: .leading, spacing: 3) {
                                if let progressLabel {
                                    Text(progressLabel)
                                        .font(.caption.monospacedDigit())
                                        .foregroundStyle(Theme.labelSecondary)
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
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
            }

            DownloadBadge(recording: recording)

            if showsReorderHandle {
                RowReorderHandle()
            } else if showsFavoriteButton || showsMoreButton {
                HStack(spacing: 0) {
                    if showsFavoriteButton {
                        let isFav = userLibrary.isFavorite(recording)
                        Button {
                            TilawaHaptics.impact(.light)
                            userLibrary.toggleFavorite(recording)
                        } label: {
                            Image(systemName: isFav ? "star.fill" : "star")
                                .font(.subheadline)
                                .foregroundStyle(isFav ? accent : Theme.labelTertiary)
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
                                .foregroundStyle(Theme.labelSecondary)
                                .frame(minWidth: 44, minHeight: 44)
                                .contentShape(Rectangle())
                        }
                        .accessibilityLabel("More actions for \(namesRecording ? "\(title), \(recording.spokenRecording)" : title)")
                    }
                }
            }
        }
        .padding(.vertical, 10)
        .padding(.horizontal, 16)
        .background(RowSectionBackdrop())
        .listRowBackground(
            ZStack {
                Theme.card
                if isCurrent { accent.opacity(0.08) }
            }
        )
        .contentShape(.contextMenuPreview, RoundedRectangle(cornerRadius: 24, style: .continuous))
        .contentShape(.dragPreview, RoundedRectangle(cornerRadius: 24, style: .continuous))
        .listRowInsets(EdgeInsets())
        .task(id: audioURL) {
            guard let audioURL, let seconds = await lengths?.seconds(for: audioURL),
                  !Task.isCancelled, seconds.isFinite, seconds > 0 else { return }
            duration = (audioURL, seconds.clockTime)
        }
        .opacity(isAvailable ? 1 : 0.5)
        .contextMenu {
            actions()
        }
    }

    private var numberTile: some View {
        ZStack {
            if isCurrent {
                PlayingBars(color: accent)
            } else {
                Text(recording.chapterId.localizedString)
                    .font(.system(.subheadline, design: .serif, weight: .medium).monospacedDigit())
                    .minimumScaleFactor(0.75)
                    .foregroundStyle(accent)
                    .lineLimit(1)
            }
        }
        .frame(width: 36, height: 36)
        .background(accent.opacity(0.11), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .strokeBorder(accent.opacity(0.22), lineWidth: 0.5)
        }
        .opacity(isDimmed ? 0.68 : 1)
    }
}

/// Keep the section fill in the scrolling list, outside the cell UIKit lifts.
struct RowSectionBackdrop: UIViewRepresentable {
    func makeUIView(context: Context) -> Marker { Marker() }
    func updateUIView(_ view: Marker, context: Context) { view.setNeedsLayout() }

    final class Marker: UIView {
        private weak var section: SectionFill?

        override func didMoveToWindow() {
            super.didMoveToWindow()
            if window == nil {
                section?.remove(self)
                section = nil
            } else {
                setNeedsLayout()
            }
        }

        override func layoutSubviews() {
            super.layoutSubviews()
            guard window != nil else { return }
            // Wait for the list to finish assigning index paths and sizing its rows.
            DispatchQueue.main.async { [weak self] in self?.attach() }
        }

        private func attach() {
            guard window != nil else { return }
            var parent = superview
            var cell: UICollectionViewCell?
            while let view = parent, !(view is UICollectionView) {
                if let row = view as? UICollectionViewCell { cell = row }
                parent = view.superview
            }
            guard let list = parent as? UICollectionView, let cell, let path = list.indexPath(for: cell) else { return }
            let last = list.numberOfItems(inSection: path.section) - 1
            guard last >= 0,
                  let firstFrame = list.layoutAttributesForItem(at: IndexPath(item: 0, section: path.section))?.frame,
                  let lastFrame = list.layoutAttributesForItem(at: IndexPath(item: last, section: path.section))?.frame
            else { return }
            let frame = firstFrame.union(lastFrame)
            if let section, section.superview === list, section.index == path.section {
                section.frame = frame
                return
            }

            section?.remove(self)
            let fill = list.subviews.lazy.compactMap { $0 as? SectionFill }
                .first { $0.index == path.section } ?? SectionFill()
            fill.index = path.section
            fill.frame = frame
            fill.markers.add(self)
            section = fill
            if fill.superview == nil {
                fill.isUserInteractionEnabled = false
                fill.backgroundColor = .secondarySystemGroupedBackground
                fill.layer.cornerRadius = 26
                fill.layer.cornerCurve = .continuous
                // UIKit places swipe actions behind cells. Keep the fill below those controls too.
                fill.layer.zPosition = -1
                list.insertSubview(fill, at: 0)
            }
        }
    }

    final class SectionFill: UIView {
        var index = 0
        let markers = NSHashTable<Marker>.weakObjects()
        func remove(_ marker: Marker) {
            markers.remove(marker)
            if markers.allObjects.isEmpty { removeFromSuperview() }
        }
    }
}

/// The list handles dragging from the entire row, including this indicator.
struct RowReorderHandle: View {
    var body: some View {
        Image(systemName: "line.3.horizontal")
            .foregroundStyle(.secondary)
            .frame(width: 44, height: 44)
            .contentShape(Rectangle())
            .accessibilityHidden(true)
    }
}
