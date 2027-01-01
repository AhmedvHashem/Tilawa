import Shared
import SwiftUI

/// Library → Downloads: transfers first, then what is saved on this Mac by
/// recording. It lists and plays the saved copies under the names they were
/// saved with, so it works with no catalog and no connection.
struct DownloadsView: View {
    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator
    @Environment(\.openSettings) private var openSettings
    @State private var selection: SurahRecording?
    @State private var removing: [TrackKey]?
    @State private var currentRecording: SurahRecording?

    /// One recording's saved surahs, in muṣḥaf order.
    private struct Recording: Identifiable {
        let items: [QueueItem]
        let bytes: Int64
        /// A version the catalog has since replaced.
        let isEarlier: Bool
        var id: String { "\(items[0].edition.provider)/\(items[0].edition.id)/\(isEarlier)" }
        var keys: [TrackKey] { items.map { TrackKey($0.recording) } }
    }

    var body: some View {
        let transfers = downloads.transfers
        let recordings = recordings()
        Group {
            if transfers.isEmpty && downloads.saved.isEmpty {
                StateMessage(
                    symbol: "arrow.down.circle",
                    title: "No downloads yet",
                    message: downloads.isOffline
                        ? "You're offline. Connect to download surahs, then they play without a connection."
                        : "Surahs you download are kept on this Mac and play without a connection.",
                    actionTitle: "Browse Reciters",
                    action: { navigator.show(.reciters) }
                )
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        LibraryCatalogNotice()
                        heading
                        if !transfers.isEmpty { transferList(transfers) }
                        if !recordings.isEmpty {
                            SectionHeading(title: "Saved", size: 14).padding(.bottom, -12)
                            ForEach(recordings) { savedList($0) }
                        }
                    }
                    .padding(.horizontal, 32)
                    .padding(.top, 26)
                    .padding(.bottom, 32)
                }
                .pauseHoverDuringMotion()
            }
        }
        .confirmsDownloadRemoval($removing)
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }

    /// Saved surahs grouped by recording, each under the names its record kept. A record from
    /// before names were kept borrows the catalog's.
    private func recordings() -> [Recording] {
        var groups: [String: (items: [QueueItem], bytes: Int64, isEarlier: Bool)] = [:]
        for (key, copy) in downloads.saved {
            var item: QueueItem?
            if let recording = copy.recording, let chapter = catalog.chapter(key.chapterId) {
                item = QueueItem(saved: recording, chapter: chapter, revision: copy.revision ?? "", hasTiming: copy.hasTiming)
            } else {
                item = catalog.item(for: key)
                item?.playsSavedCopy = true
            }
            guard let item else { continue }
            let isEarlier = downloads.earlier.contains(key)
            groups["\(key.provider)/\(key.editionId)/\(isEarlier)", default: ([], 0, isEarlier)].items.append(item)
            groups["\(key.provider)/\(key.editionId)/\(isEarlier)"]?.bytes += copy.bytes
        }
        return groups.values
            .map { Recording(items: $0.items.sorted { $0.chapter.id < $1.chapter.id }, bytes: $0.bytes, isEarlier: $0.isEarlier) }
            .sorted { ($0.items[0].reciter.displayName, $0.id) < ($1.items[0].reciter.displayName, $1.id) }
    }

    private var heading: some View {
        HStack(alignment: .firstTextBaseline) {
            SectionHeading(
                title: "Downloads",
                detail: String(localized: "\(String(localized: "\(downloads.savedCount) surahs")) · \(downloads.savedBytes.formatted(.byteCount(style: .file, spellsOutZero: false))) on this Mac")
            )
            Spacer()
            Button("Storage Settings…") { openSettings.storage() }
            Menu("Manage") {
                let failed = downloads.transfers.filter { !$0.value.isActive && $0.value != .paused }.map(\.key)
                Button("Retry Failed") { downloads.resume(failed) }.disabled(failed.isEmpty)
                Button("Cancel All Transfers") { downloads.cancel(Array(downloads.transfers.keys)) }
                    .disabled(downloads.transfers.isEmpty)
                Divider()
                Button("Remove All Downloads…", role: .destructive) { removing = Array(downloads.saved.keys) }
                    .disabled(downloads.saved.isEmpty)
            }
            .fixedSize()
        }
    }

    private func transferList(_ transfers: [TrackKey: DownloadState]) -> some View {
        let keys = transfers.keys.sorted { ($0.editionId, $0.chapterId) < ($1.editionId, $1.chapterId) }
        let active = keys.filter { transfers[$0]?.isActive == true }
        let paused = keys.filter { transfers[$0] == .paused }
        return VStack(alignment: .leading, spacing: 10) {
            HStack {
                SectionHeading(title: "In Progress", size: 14)
                Spacer()
                if !active.isEmpty {
                    Button("Pause All") { downloads.pause(active) }
                } else if !paused.isEmpty {
                    Button("Resume All") { downloads.resume(paused) }
                }
            }
            VStack(spacing: 0) {
                ForEach(keys, id: \.self) { key in
                    if let state = transfers[key] {
                        transferRow(key, state).rowDivider(key != keys.last)
                    }
                }
            }
            .card()
        }
    }

    private func transferRow(_ key: TrackKey, _ state: DownloadState) -> some View {
        let item = catalog.item(for: key)
        // The chapters come with the app, so a surah has its name with no connection.
        let name = catalog.chapter(key.chapterId)?.displayName ?? String(localized: "Surah \(key.chapterId)")
        let subject = item.map { "\(name), \($0.recording.spokenRecording)" } ?? name
        return HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(verbatim: name).font(.system(size: 13, weight: .medium))
                if let item {
                    Text(verbatim: "\(item.reciter.displayName) · \(item.edition.riwayahShortName) · \(item.edition.recordingName)")
                        .font(.system(size: 11))
                        .foregroundStyle(Theme.labelSecondary)
                }
            }
            Spacer(minLength: 12)
            Group {
                switch state {
                case .downloading: TransferBytes(key: key, progress: downloads.progress)
                case .failed(let message): Text(verbatim: "\(state.label()) · \(message)")
                default: Text(verbatim: state.label(offline: downloads.isOffline))
                }
            }
            .font(.system(size: 11.5).monospacedDigit())
            .foregroundStyle(Theme.labelSecondary)
            .lineLimit(1)
            switch state {
            case .failed: Button("Retry") { downloads.resume([key]) }.accessibilityLabel(named("Retry", subject))
            // Trying again changes nothing until there is room.
            case .blocked: Button("Storage Settings…") { openSettings.storage() }
            case .paused: Button("Resume") { downloads.resume([key]) }.accessibilityLabel(named("Resume", subject))
            case .waitingForNetwork where !downloads.isOffline:
                Button("Allow Once") { downloads.allowOnce([key]) }.accessibilityLabel(named("Allow Once", subject))
            default: EmptyView()
            }
            if let item {
                DownloadBadge(recording: item.recording, name: subject)
            } else {
                Button("Cancel") { downloads.cancel([key]) }.accessibilityLabel(named("Cancel", subject))
            }
        }
        .padding(.horizontal, 12)
        .frame(height: 44)
        .accessibilityElement(children: .contain)
    }

    private func savedList(_ recording: Recording) -> some View {
        let items = recording.items
        let subject = [
            items[0].reciter.displayName, "\(items[0].edition.riwayahShortName) · \(items[0].edition.recordingName)",
            recording.isEarlier ? String(localized: "Earlier version") : nil,
        ].compactMap { $0 }.joined(separator: ", ")
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 6) {
                        Text(verbatim: items[0].reciter.displayName).font(.system(size: 14, weight: .semibold))
                        if recording.isEarlier { Tag(title: "Earlier version") }
                    }
                    Text(verbatim: "\(items[0].edition.riwayahShortName) · \(items[0].edition.recordingName) · \(String(localized: "\(items.count) surahs")) · \(recording.bytes.formatted(.byteCount(style: .file, spellsOutZero: false)))")
                        .font(.system(size: 12))
                        .foregroundStyle(Theme.labelSecondary)
                }
                .accessibilityElement(children: .combine)
                .accessibilityAddTraits(.isHeader)
                Spacer()
                if recording.isEarlier {
                    // Asked for, never automatic: the saved copy goes only once the new one is in.
                    Button("Download New Version") { downloads.download(recording.keys.compactMap(catalog.item(for:))) }
                        .accessibilityLabel(named("Download New Version", subject))
                }
                Button("Play") { playback.play(items) }.accessibilityLabel(named("Play", subject))
                Button("Remove…") { removing = recording.keys }.accessibilityLabel(named("Remove…", subject))
            }
            LazyVStack(spacing: 0) {
                ForEach(items.indices, id: \.self) { index in
                    let item = items[index], key = TrackKey(item.recording)
                    let play = { playback.play(items, startingAt: index) }
                    SurahRow(
                        recording: item.recording,
                        chapter: item.chapter,
                        isCurrent: currentRecording.map { $0.sameTrack(other: item.recording) } ?? false,
                        isSelected: selection == item.recording,
                        audio: downloads.savedFile(key),
                        select: { selection = item.recording },
                        play: play
                    ) {
                        EmptyView()
                    } trailing: {
                        Text(verbatim: (downloads.saved[key]?.bytes ?? 0).formatted(.byteCount(style: .file, spellsOutZero: false)))
                            .font(.system(size: 11.5).monospacedDigit())
                            .foregroundStyle(Theme.labelSecondary)
                            .frame(width: 64, alignment: .trailing)
                    } actions: {
                        RecordingActions(recording: item.recording, item: item, play: play)
                    }
                    .rowDivider(index != items.count - 1)
                }
            }
            .card()
        }
    }
}
