import Shared
import SwiftUI

/// Library → Downloads: transfers first, then what is saved on this device by recording.
/// A saved surah plays the file that was saved, whichever version the catalog names now.
struct DownloadsView: View {
    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.navigator) private var navigator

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
                        ? "You’re offline. Connect to download surahs, then they play without a connection."
                        : "Surahs you download are kept on this device and play without a connection.",
                    actionTitle: "Browse Reciters",
                    action: { navigator.showTab(.reciters) }
                )
            } else {
                List {
                    if !transfers.isEmpty { transferSection(transfers) }
                    ForEach(recordings) { savedSection($0) }
                }
                .listStyle(.insetGrouped)
                .scrollContentBackground(.hidden)
            }
        }
        .background(Theme.background)
        .navigationTitle("Downloads")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Menu {
                    let failed = transfers.filter { !$0.value.isActive && $0.value != .paused }.map(\.key)
                    Button { downloads.resume(failed) } label: { Label("Retry Failed", systemImage: "arrow.clockwise") }
                        .disabled(failed.isEmpty)
                    Button { downloads.cancel(Array(transfers.keys)) } label: { Label("Cancel All Transfers", systemImage: "xmark") }
                        .disabled(transfers.isEmpty)
                    Button { navigator.openSettings(storage: true) } label: { Label("Storage Settings…", systemImage: "internaldrive") }
                    Divider()
                    Button(role: .destructive) { removing = Array(downloads.saved.keys) } label: {
                        Label("Remove All Downloads…", systemImage: "trash")
                    }
                    .disabled(downloads.saved.isEmpty)
                } label: {
                    Image(systemName: "ellipsis")
                }
                .tint(.primary)
                .accessibilityLabel("Manage")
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
            let group = "\(key.provider)/\(key.editionId)/\(isEarlier)"
            groups[group, default: ([], 0, isEarlier)].items.append(item)
            groups[group]?.bytes += copy.bytes
        }
        return groups.values
            .map { Recording(items: $0.items.sorted { $0.chapter.id < $1.chapter.id }, bytes: $0.bytes, isEarlier: $0.isEarlier) }
            .sorted { ($0.items[0].reciter.displayName, $0.id) < ($1.items[0].reciter.displayName, $1.id) }
    }

    private func transferSection(_ transfers: [TrackKey: DownloadState]) -> some View {
        let keys = transfers.keys.sorted { ($0.editionId, $0.chapterId) < ($1.editionId, $1.chapterId) }
        let active = keys.filter { transfers[$0]?.isActive == true }
        let paused = keys.filter { transfers[$0] == .paused }
        return Section {
            ForEach(keys, id: \.self) { key in
                if let state = transfers[key] { transferRow(key, state) }
            }
        } header: {
            HStack {
                Text("In Progress")
                Spacer()
                if !active.isEmpty {
                    Button("Pause All") { downloads.pause(active) }.textCase(nil)
                } else if !paused.isEmpty {
                    Button("Resume All") { downloads.resume(paused) }.textCase(nil)
                }
            }
        }
    }

    private func transferRow(_ key: TrackKey, _ state: DownloadState) -> some View {
        let item = catalog.item(for: key)
        // The chapters come with the app, so a surah has its name with no connection.
        let name = catalog.chapter(key.chapterId)?.displayName ?? String(localized: "Surah \(key.chapterId)").localizedDigits
        let subject = item.map { "\(name), \($0.recording.spokenRecording)" } ?? name
        return HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(verbatim: name)
                if let item {
                    Text(verbatim: "\(item.reciter.displayName) · \(item.edition.riwayahShortName) · \(item.edition.recordingName)")
                        .font(.footnote)
                        .foregroundStyle(Theme.labelSecondary)
                }
                Group {
                    switch state {
                    case .downloading: TransferBytes(key: key, progress: downloads.progress)
                    case .failed(let message): Text(verbatim: "\(state.label()) · \(message)")
                    default: Text(verbatim: state.label(offline: downloads.isOffline))
                    }
                }
                .font(.footnote.monospacedDigit())
                .foregroundStyle(Theme.labelSecondary)
            }
            Spacer(minLength: 8)
            Group {
                switch state {
                case .failed: Button("Retry") { downloads.resume([key]) }.accessibilityLabel(named("Retry", subject))
                // Trying again changes nothing until there is room.
                case .blocked: Button("Storage") { navigator.openSettings(storage: true) }.accessibilityLabel("Storage Settings…")
                case .paused: Button("Resume") { downloads.resume([key]) }.accessibilityLabel(named("Resume", subject))
                case .waitingForNetwork where !downloads.isOffline:
                    Button("Allow Once") { downloads.allowOnce([key]) }.accessibilityLabel(named("Allow Once", subject))
                case .downloading: ProgressRing(key: key, progress: downloads.progress)
                default: EmptyView()
                }
            }
            .buttonStyle(.borderless)
        }
        .contentShape(Rectangle())
        .contextMenu { DownloadActions(key: key) }
        .swipeActions(edge: .trailing) {
            Button(role: .destructive) { downloads.cancel([key]) } label: { Label("Cancel", systemImage: "xmark") }
            if state.isActive {
                Button { downloads.pause([key]) } label: { Label("Pause", systemImage: "pause") }
            }
        }
    }

    private func savedSection(_ recording: Recording) -> some View {
        let items = recording.items
        let subject = [items[0].recording.spokenRecording, recording.isEarlier ? String(localized: "Earlier version") : nil]
            .compactMap { $0 }.joined(separator: ", ")
        return Section {
            ForEach(items.indices, id: \.self) { index in
                let item = items[index], key = TrackKey(item.recording)
                let play = { playback.play(items, startingAt: index) }
                SurahRow(
                    recording: item.recording,
                    chapter: item.chapter,
                    subtitle: (downloads.saved[key]?.bytes ?? 0).byteCount,
                    isCurrent: currentRecording.map { $0.sameTrack(other: item.recording) } ?? false,
                    audioURL: item.audioURL,
                    namesRecording: true,
                    play: play
                ) {
                    RecordingActions(recording: item.recording, item: item, play: play)
                }
                .listRowInsets(EdgeInsets())
                .swipeActions(edge: .trailing) {
                    Button(role: .destructive) { downloads.remove([key]) } label: { Label("Remove", systemImage: "trash") }
                }
            }
        } header: {
            HStack(alignment: .firstTextBaseline) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(verbatim: items[0].reciter.displayName).font(.subheadline.weight(.semibold)).foregroundStyle(.primary)
                    Text(verbatim: [
                        recording.isEarlier ? String(localized: "Earlier version") : nil,
                        "\(items[0].edition.riwayahShortName) · \(items[0].edition.recordingName)",
                        String(localized: "\(items.count) surahs"), recording.bytes.byteCount,
                    ].compactMap { $0 }.joined(separator: " · ").localizedDigits)
                        .font(.footnote)
                }
                .accessibilityElement(children: .combine)
                Spacer()
                Menu {
                    Button { playback.play(items) } label: { Label("Play", systemImage: "play") }
                    if recording.isEarlier {
                        // Asked for, never automatic: the saved copy goes only once the new one is in.
                        Button { downloads.download(recording.keys.compactMap(catalog.item(for:))) } label: {
                            Label("Download New Version", systemImage: "arrow.down.circle")
                        }
                    }
                    Button(role: .destructive) { removing = recording.keys } label: { Label("Remove…", systemImage: "trash") }
                } label: {
                    Image(systemName: "ellipsis").frame(minWidth: 44, minHeight: 32).contentShape(Rectangle())
                }
                .accessibilityLabel("More actions for \(subject)")
            }
            .textCase(nil)
        }
    }
}

/// Settings → Storage: what downloads use, the most they may use, and whether mobile data carries them.
struct StorageSettings: View {
    @EnvironmentObject private var downloads: Downloads
    @AppStorage(Downloads.limitKey) private var limit = 0
    @AppStorage(Downloads.meteredKey) private var usesMobileData = false
    @Environment(\.navigator) private var navigator

    private static let limits = [0, 1, 5, 10, 25, 50, 100].map { $0 * 1_000_000_000 }
    static let anchor = "storage"

    var body: some View {
        Section {
            LabeledContent("Downloads", value: downloads.savedBytes.byteCount).id(Self.anchor)
            if downloads.partialBytes > 0 {
                LabeledContent("Unfinished downloads", value: downloads.partialBytes.byteCount)
            }
            if let free = Downloads.freeBytes {
                LabeledContent("Free on this device", value: free.byteCount)
            }
            Picker("Storage limit", selection: $limit) {
                // A saved limit that is not a choice stays visible.
                ForEach(Set(Self.limits + [limit]).sorted(), id: \.self) { bytes in
                    Text(verbatim: bytes == 0 ? String(localized: "No limit") : Int64(bytes).byteCount).tag(bytes)
                }
            }
            Toggle("Download on mobile data", isOn: $usesMobileData)
            Button("Manage Downloads") { navigator.openDownloads() }
        } header: {
            Text("Storage")
        } footer: {
            Text("Downloads stop at the limit, and saved audio is never removed for you. With mobile data off, downloads wait for Wi-Fi unless you allow them once.")
        }
        // More room or a wider network may be what a stopped transfer was waiting for.
        .onChange(of: limit) { downloads.retryBlocked() }
        .onChange(of: usesMobileData) { downloads.resume([]) }
    }
}
