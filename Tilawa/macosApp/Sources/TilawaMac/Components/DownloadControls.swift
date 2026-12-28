import Shared
import SwiftUI

extension DownloadState {
    /// The state's name, the same wherever it shows.
    func label(offline: Bool = false) -> String {
        switch self {
        case .queued: String(localized: "Queued")
        // A Mac is metered on a Personal Hotspot or in Low Data Mode, on Wi-Fi or not.
        case .waitingForNetwork:
            offline ? String(localized: "Waiting for a connection") : String(localized: "Waiting for an unmetered network")
        case .downloading: String(localized: "Downloading")
        case .paused: String(localized: "Paused")
        case .verifying: String(localized: "Verifying")
        case .saved: String(localized: "Downloaded")
        case .failed: String(localized: "Download failed")
        case .blocked: String(localized: "Not enough space")
        }
    }

    /// Each state has its own shape, so none is told apart by color alone.
    var symbol: String {
        switch self {
        case .queued: "circle.dashed"
        case .waitingForNetwork: "wifi.exclamationmark"
        case .downloading: "circle"
        case .paused: "pause.circle"
        case .verifying: "checkmark.circle"
        case .saved: "checkmark.circle.fill"
        case .failed: "exclamationmark.circle"
        case .blocked: "externaldrive.badge.exclamationmark"
        }
    }
}

/// What a button in a list says aloud: its title, which repeats down the list, and what it acts on.
func named(_ title: String.LocalizationValue, _ subject: String) -> Text {
    Text(verbatim: "\(String(localized: title)), \(subject)")
}

/// A surah row's download status: an arrow while the pointer is over the row,
/// then the state's glyph, which opens what can be done about it.
struct DownloadBadge: View {
    let recording: SurahRecording
    let name: String

    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.isRowHovered) private var isRowHovered
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let key = TrackKey(recording)
        Group {
            if recording.importId != nil {
                // An import is a file already; the slot only keeps the columns in line.
                Color.clear
            } else if let state = downloads.state(key) {
                let label = state.label(offline: downloads.isOffline)
                // AppKit repaints a borderless menu's label only under the pointer, and ignores
                // its opacity, so the glyph is drawn over an empty image.
                Menu { DownloadActions(recording: recording) } label: {
                    Image(nsImage: NSImage(size: NSSize(width: 16, height: 16)))
                }
                .menuStyle(.borderlessButton)
                .menuIndicator(.hidden)
                .overlay { glyph(state, key).allowsHitTesting(false).accessibilityHidden(true) }
                .help(Text(verbatim: label))
                .accessibilityLabel(Text(verbatim: "\(name), \(label)"))
            } else if isRowHovered, let item = catalog.item(for: recording) {
                Button { downloads.download([item]) } label: {
                    Image(systemName: "arrow.down.circle").foregroundStyle(Theme.labelSecondary)
                }
                .buttonStyle(PressFeedback(.icon))
                .help("Download")
                .accessibilityLabel("Download \(name)")
            } else {
                // Holds the slot, so the columns stay put as the pointer or a download comes and goes.
                Color.clear
            }
        }
        .font(.system(size: 13))
        .frame(width: 18, height: 28)
    }

    @ViewBuilder
    private func glyph(_ state: DownloadState, _ key: TrackKey) -> some View {
        switch state {
        case .downloading: ProgressRing(key: key, progress: downloads.progress)
        case .saved: Image(systemName: state.symbol).foregroundStyle(accent)
        case .failed, .blocked: Image(systemName: state.symbol).foregroundStyle(.orange)
        default: Image(systemName: state.symbol).foregroundStyle(Theme.labelSecondary)
        }
    }
}

/// A running transfer as a ring that fills. It stays empty while the size is unknown.
struct ProgressRing: View {
    let key: TrackKey
    @ObservedObject var progress: TransferProgress

    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        ZStack {
            Circle().stroke(Theme.labelTertiary.opacity(0.35), lineWidth: 2)
            Circle()
                .trim(from: 0, to: progress.fraction(key))
                .stroke(accent, style: StrokeStyle(lineWidth: 2, lineCap: .round))
                .rotationEffect(.degrees(-90))
        }
        .frame(width: 14, height: 14)
    }
}

/// "18 of 42 MB" for a running transfer, or what has arrived while the size is unknown.
struct TransferBytes: View {
    let key: TrackKey
    @ObservedObject var progress: TransferProgress

    var body: some View {
        if let bytes = progress.bytes[key], bytes.received > 0 || bytes.expected > 0 {
            let received = bytes.received.formatted(.byteCount(style: .file, spellsOutZero: false))
            Text(bytes.expected > 0
                ? String(localized: "\(received) of \(bytes.expected.formatted(.byteCount(style: .file, spellsOutZero: false)))")
                : received)
        } else {
            Text("Downloading")
        }
    }
}

/// What can be done about one surah's download, for the badge's menu and the row's.
struct DownloadActions: View {
    let recording: SurahRecording

    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.openSettings) private var openSettings

    var body: some View {
        let key = TrackKey(recording)
        switch downloads.state(key) {
        case .saved:
            EmptyView()
        case .queued, .downloading:
            Button("Pause Download") { downloads.pause([key]) }
            Button("Cancel Download") { downloads.cancel([key]) }
        case .verifying:
            Button("Cancel Download") { downloads.cancel([key]) }
        case .waitingForNetwork:
            if !downloads.isOffline { Button("Allow Once") { downloads.allowOnce([key]) } }
            Button("Cancel Download") { downloads.cancel([key]) }
        case .paused:
            Button("Resume Download") { downloads.resume([key]) }
            Button("Cancel Download") { downloads.cancel([key]) }
        case .failed(let message):
            Text(verbatim: message)
            Button("Try Again") { downloads.resume([key]) }
            Button("Cancel Download") { downloads.cancel([key]) }
        case .blocked:
            Button("Storage Settings…") { openSettings.storage() }
            Button("Try Again") { downloads.resume([key]) }
            Button("Cancel Download") { downloads.cancel([key]) }
        case nil:
            let item = catalog.item(for: recording)
            // With an earlier version saved, this fetches the one the catalog lists now.
            Button(downloads.saved[key] == nil ? "Download" : "Download New Version") {
                if let item { downloads.download([item]) }
            }
            .disabled(item == nil)
        }
        // The saved copy stays removable while a newer version waits or transfers.
        if downloads.saved[key] != nil { Button("Remove Download") { downloads.remove([key]) } }
    }
}

extension OpenSettingsAction {
    /// Settings at its Storage tab, where the limit and the network setting are.
    @MainActor func storage() {
        UserDefaults.standard.set(SettingsView.Tab.storage.rawValue, forKey: SettingsView.tabKey)
        self()
    }
}

/// A batch of surahs one button or sheet downloads: what is saved, on its way and left.
struct DownloadBatch {
    let items: [QueueItem]
    let saved: [TrackKey]
    let active: [TrackKey]
    /// Paused, failed or out of room, and not saved in the listed version: fetched with the rest.
    let stopped: [QueueItem]
    let remaining: [QueueItem]

    @MainActor init(_ items: [QueueItem], in downloads: Downloads) {
        self.items = items
        var saved: [TrackKey] = [], active: [TrackKey] = [], stopped: [QueueItem] = [], remaining: [QueueItem] = []
        for item in items {
            let key = TrackKey(item.recording)
            switch downloads.state(key) {
            case .saved: saved.append(key)
            case .some(let state) where state.isActive: active.append(key)
            case .some: stopped.append(item)
            case nil: remaining.append(item)
            }
        }
        (self.saved, self.active, self.stopped, self.remaining) = (saved, active, stopped, remaining)
    }

    var isComplete: Bool { !items.isEmpty && saved.count == items.count }
}

/// What a batch holds and what can be done with it: the body of the recording
/// and collection popover, and of the reciter card's sheet.
struct DownloadSummary: View {
    let title: LocalizedStringKey
    /// The recording's riwayah and style, or the collection's name.
    var detail: String? = nil
    let items: [QueueItem]
    /// Surahs of a collection the catalog no longer lists.
    var unavailable = 0
    let dismiss: () -> Void

    @EnvironmentObject private var downloads: Downloads
    @State private var removing: [TrackKey]?

    var body: some View {
        let batch = DownloadBatch(items, in: downloads)
        let waiting = batch.remaining + batch.stopped
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.system(size: 13, weight: .semibold))
                if let detail {
                    Text(verbatim: detail).font(.system(size: 12)).foregroundStyle(Theme.labelSecondary)
                }
                Text(verbatim: counts(batch))
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
            }
            if !waiting.isEmpty {
                // Only what is missing transfers; a saved surah is never fetched twice.
                PillButton(
                    title: batch.saved.isEmpty && batch.active.isEmpty ? "Download All (\(waiting.count))" : "Download Remaining (\(waiting.count))",
                    symbol: "arrow.down.to.line", isPrimary: true
                ) {
                    downloads.download(waiting)
                    dismiss()
                }
            }
            if !batch.active.isEmpty {
                HStack {
                    Button("Pause") { downloads.pause(batch.active) }
                    Button("Cancel Downloads") { downloads.cancel(batch.active + batch.stopped.map { TrackKey($0.recording) }) }
                }
            }
            if !batch.saved.isEmpty {
                Button("Remove Downloads…", role: .destructive) { removing = batch.saved }
            }
            // No size before the files arrive: asking the server for each of 114 would be a request apiece.
            Text(verbatim: [
                String(localized: "Sizes appear as files arrive"),
                Downloads.freeBytes.map { String(localized: "\($0.formatted(.byteCount(style: .file, spellsOutZero: false))) free") },
            ].compactMap { $0 }.joined(separator: " · "))
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
        }
        .confirmsDownloadRemoval($removing)
    }

    private func counts(_ batch: DownloadBatch) -> String {
        var counts = [String(localized: "\(items.count) surahs")]
        if !batch.saved.isEmpty { counts.append(String(localized: "\(batch.saved.count) saved")) }
        if !batch.active.isEmpty { counts.append(String(localized: "\(batch.active.count) in progress")) }
        if !batch.stopped.isEmpty { counts.append(String(localized: "\(batch.stopped.count) stopped")) }
        if unavailable > 0 { counts.append(String(localized: "\(unavailable) unavailable")) }
        return counts.joined(separator: " · ")
    }
}

/// Downloads a recording's or a collection's surahs: a round button like the
/// favorite star, which says what will be saved before anything transfers.
struct DownloadButton: View {
    let title: LocalizedStringKey
    var detail: String? = nil
    let items: [QueueItem]
    var unavailable = 0

    @EnvironmentObject private var downloads: Downloads
    @Environment(\.tilawaAccent) private var accent
    @State private var isShown = false

    var body: some View {
        let isComplete = DownloadBatch(items, in: downloads).isComplete
        let icon = Image(systemName: isComplete ? "checkmark" : "arrow.down.to.line")
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(isComplete ? accent : .primary)
        let button = Button { isShown = true } label: {
            if #available(macOS 26, *) {
                icon
            } else {
                icon
                    .frame(width: 32, height: 32)
                    .background(Theme.card, in: Circle())
                    .overlay(Circle().strokeBorder(Theme.hairline, lineWidth: 0.5))
                    .contentShape(Circle())
            }
        }
        .disabled(items.isEmpty)
        .help(isComplete ? "Downloaded" : "Download")
        .accessibilityLabel(isComplete ? "Downloaded" : "Download")
        .popover(isPresented: $isShown, arrowEdge: .bottom) {
            DownloadSummary(title: title, detail: detail, items: items, unavailable: unavailable) { isShown = false }
                .padding(16)
                .frame(width: 290, alignment: .leading)
        }
        if #available(macOS 26, *) {
            button
                .buttonStyle(.glass)
                .buttonBorderShape(.circle)
                .controlSize(.large)
                .tint(nil)
        } else {
            button.buttonStyle(PressFeedback(.secondary))
        }
    }
}

/// From a reciter's card: which recording to save, then the same summary their page shows.
/// A reciter with one recording goes straight to it, and no recording is ever fetched unasked.
struct ReciterDownloadSheet: View {
    let reciter: Reciter

    @EnvironmentObject private var catalog: Catalog
    @Environment(\.dismiss) private var dismiss
    @State private var editionId: Int32?

    var body: some View {
        let editions = catalog.editions(of: reciter).filter { $0.availableSurahCount > 0 }
        let edition = editions.first { $0.id == editionId } ?? editions.first
        VStack(alignment: .leading, spacing: 14) {
            Text(verbatim: reciter.displayName).font(.system(size: 15, weight: .semibold))
            if editions.count > 1 {
                Picker("Recording", selection: Binding(get: { edition?.id }, set: { editionId = $0 })) {
                    ForEach(editions, id: \.id) { edition in
                        Text(verbatim: "\(edition.riwayah.displayName) · \(edition.recordingName) · \(String(localized: "\(edition.availableSurahCount) surahs"))")
                            .tag(Optional(edition.id))
                    }
                }
                .pickerStyle(.radioGroup)
                .labelsHidden()
                .accessibilityLabel("Recording")
            }
            if let edition {
                Divider()
                DownloadSummary(
                    title: "Download this recording",
                    detail: "\(edition.riwayah.displayName) · \(edition.recordingName)",
                    items: catalog.queue(edition),
                    dismiss: { dismiss() }
                )
            }
            HStack {
                Spacer()
                Button("Done") { dismiss() }.keyboardShortcut(.cancelAction)
            }
        }
        .padding(20)
        .frame(width: 420, alignment: .leading)
    }
}

extension View {
    /// Asks before removing several saved surahs, with the count and the room it frees.
    func confirmsDownloadRemoval(_ keys: Binding<[TrackKey]?>) -> some View {
        modifier(DownloadRemoval(keys: keys))
    }
}

private struct DownloadRemoval: ViewModifier {
    @Binding var keys: [TrackKey]?
    @EnvironmentObject private var downloads: Downloads

    func body(content: Content) -> some View {
        let bytes = (keys ?? []).reduce(Int64(0)) { $0 + (downloads.saved[$1]?.bytes ?? 0) }
        content.confirmationDialog(
            "Remove \(keys?.count ?? 0) downloads?",
            isPresented: Binding(get: { keys != nil }, set: { if !$0 { keys = nil } })
        ) {
            Button("Remove Downloads", role: .destructive) {
                downloads.remove(keys ?? [])
                keys = nil
            }
        } message: {
            Text("This frees \(bytes.formatted(.byteCount(style: .file, spellsOutZero: false))) on this Mac. The surahs stay in your collections and history, and play over the network.")
        }
    }
}
