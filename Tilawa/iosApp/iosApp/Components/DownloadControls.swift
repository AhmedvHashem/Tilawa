import Shared
import SwiftUI

extension DownloadState {
    /// The state's name, the same wherever it shows.
    func label(offline: Bool = false) -> String {
        switch self {
        case .queued: String(localized: "Queued")
        case .waitingForNetwork:
            offline ? String(localized: "Waiting for a connection") : String(localized: "Waiting for Wi-Fi")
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

extension Int64 {
    /// "18 MB", in the interface's digits.
    var byteCount: String { formatted(.byteCount(style: .file, spellsOutZero: false)).localizedDigits }
}

/// What a button in a list says aloud: its title, which repeats down the list, and what it acts on.
func named(_ title: String.LocalizationValue, _ subject: String) -> Text {
    Text(verbatim: "\(String(localized: title)), \(subject)")
}

/// A surah row's download status: nothing until the surah is asked for, then the state's glyph.
/// The row says it aloud, and what can be done about it is in the row's menu.
struct DownloadBadge: View {
    let recording: SurahRecording

    @EnvironmentObject private var downloads: Downloads
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        let key = TrackKey(recording)
        if let state = downloads.state(key) {
            Group {
                switch state {
                case .downloading: ProgressRing(key: key, progress: downloads.progress)
                case .saved: Image(systemName: state.symbol).foregroundStyle(accent)
                case .failed, .blocked: Image(systemName: state.symbol).foregroundStyle(.orange)
                default: Image(systemName: state.symbol).foregroundStyle(Theme.labelSecondary)
                }
            }
            .font(.subheadline)
            .frame(width: 22, height: 22)
            .accessibilityHidden(true)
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
        .frame(width: 16, height: 16)
    }
}

/// "18 of 42 MB" for a running transfer, or what has arrived while the size is unknown.
struct TransferBytes: View {
    let key: TrackKey
    @ObservedObject var progress: TransferProgress

    var body: some View {
        if let bytes = progress.bytes[key], bytes.received > 0 || bytes.expected > 0 {
            Text(verbatim: bytes.expected > 0
                ? String(localized: "\(bytes.received.byteCount) of \(bytes.expected.byteCount)")
                : bytes.received.byteCount)
        } else {
            Text("Downloading")
        }
    }
}

/// What can be done about one surah's download, in the row's menu.
struct DownloadActions: View {
    let key: TrackKey

    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.navigator) private var navigator

    var body: some View {
        switch downloads.state(key) {
        case .saved:
            EmptyView()
        case .queued, .downloading:
            Button { downloads.pause([key]) } label: { Label("Pause Download", systemImage: "pause") }
            cancel(key)
        case .verifying:
            cancel(key)
        case .waitingForNetwork:
            if !downloads.isOffline {
                Button { downloads.allowOnce([key]) } label: { Label("Allow Once", systemImage: "antenna.radiowaves.left.and.right") }
            }
            cancel(key)
        case .paused:
            Button { downloads.resume([key]) } label: { Label("Resume Download", systemImage: "arrow.down.circle") }
            cancel(key)
        case .failed:
            Button { downloads.resume([key]) } label: { Label("Try Again", systemImage: "arrow.clockwise") }
            cancel(key)
        case .blocked:
            Button { navigator.openSettings(storage: true) } label: { Label("Storage Settings…", systemImage: "internaldrive") }
            Button { downloads.resume([key]) } label: { Label("Try Again", systemImage: "arrow.clockwise") }
            cancel(key)
        case nil:
            let item = catalog.item(for: key)
            Button {
                if let item { downloads.download([item]) }
            } label: {
                // With an earlier version saved, this fetches the one the catalog lists now.
                Label(downloads.saved[key] == nil ? "Download" : "Download New Version", systemImage: "arrow.down.circle")
            }
            .disabled(item == nil)
        }
        // The saved copy stays removable while a newer version waits or transfers.
        if downloads.saved[key] != nil {
            Button(role: .destructive) { downloads.remove([key]) } label: { Label("Remove Download", systemImage: "trash") }
        }
    }

    private func cancel(_ key: TrackKey) -> some View {
        Button(role: .destructive) { downloads.cancel([key]) } label: { Label("Cancel Download", systemImage: "xmark") }
    }
}

/// A batch of surahs one button or sheet downloads: what is saved, on its way and left.
struct DownloadBatch {
    let saved: [TrackKey]
    let active: [TrackKey]
    /// Paused, failed or out of room, and not saved in the listed version: fetched with the rest.
    let stopped: [QueueItem]
    let remaining: [QueueItem]
    let isComplete: Bool

    @MainActor init(_ items: [QueueItem], in downloads: Downloads) {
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
        isComplete = !items.isEmpty && saved.count == items.count
    }
}

/// Downloads a recording's or a collection's surahs. The button opens a sheet that says what
/// will be saved before anything transfers.
struct DownloadButton<Label: View>: View {
    let title: LocalizedStringKey
    /// The recording's riwayah and style, or the collection's name.
    var detail: String? = nil
    let items: [QueueItem]
    /// Surahs of a collection the catalog no longer lists.
    var unavailable = 0
    /// The button's face, given whether every surah is saved and what opens the sheet.
    @ViewBuilder let label: (_ isComplete: Bool, _ open: @escaping () -> Void) -> Label

    @EnvironmentObject private var downloads: Downloads
    @State private var isShown = false

    var body: some View {
        label(DownloadBatch(items, in: downloads).isComplete) { isShown = true }
            .disabled(items.isEmpty)
            .sheet(isPresented: $isShown) {
                // Scrolls, and opens taller, for text sizes that outgrow half the screen.
                ScrollView { DownloadSummary(title: title, detail: detail, items: items, unavailable: unavailable) }
                    .scrollBounceBehavior(.basedOnSize)
                    .background(Theme.background)
                    .presentationDetents([.medium, .large])
                    .presentationDragIndicator(.visible)
            }
    }
}

/// From a reciter's card: which recording to save, then the same summary their page shows.
/// A reciter with one recording goes straight to it, and no recording is ever fetched unasked.
struct ReciterDownloadSheet: View {
    let reciter: Reciter

    @EnvironmentObject private var catalog: Catalog
    @State private var editionId: Int32?

    var body: some View {
        let editions = catalog.editions(of: reciter).filter { $0.availableSurahCount > 0 }
        ScrollView { VStack(spacing: 0) {
            Text(verbatim: reciter.displayName).font(.headline).multilineTextAlignment(.center).padding(.top, 28)
            if let edition = editions.first(where: { $0.id == editionId }) ?? editions.first {
                if editions.count > 1 {
                    // A menu with a face of its own: the picker's clips at large text sizes.
                    Menu {
                        Picker("Recording", selection: Binding(get: { edition.id }, set: { editionId = $0 })) {
                            ForEach(editions, id: \.id) { edition in
                                Text(verbatim: "\(edition.riwayah.displayName) · \(edition.recordingName)").tag(edition.id)
                            }
                        }
                    } label: {
                        HStack(spacing: 6) {
                            Text(verbatim: "\(edition.riwayah.displayName) · \(edition.recordingName)")
                            Image(systemName: "chevron.up.chevron.down").imageScale(.small)
                        }
                        .padding(.vertical, 10)
                    }
                    .accessibilityLabel("Recording")
                    .accessibilityValue(Text(verbatim: "\(edition.riwayah.displayName) · \(edition.recordingName)"))
                    .padding(.horizontal, 20)
                }
                DownloadSummary(
                    title: "Download this recording",
                    detail: "\(edition.riwayah.displayName) · \(edition.recordingName)",
                    items: catalog.queue(edition), unavailable: 0
                )
            }
        } }
        .scrollBounceBehavior(.basedOnSize)
        .background(Theme.background)
        .presentationDetents([.medium, .large])
        .presentationDragIndicator(.visible)
    }
}

private struct DownloadSummary: View {
    let title: LocalizedStringKey
    let detail: String?
    let items: [QueueItem]
    let unavailable: Int

    @EnvironmentObject private var downloads: Downloads
    @Environment(\.dismiss) private var dismiss
    @AppStorage(Downloads.meteredKey) private var usesMobileData = false
    @State private var removing: [TrackKey]?

    var body: some View {
        let batch = DownloadBatch(items, in: downloads)
        let waiting = batch.remaining + batch.stopped
        VStack(spacing: 14) {
            VStack(spacing: 4) {
                Text(title).font(.title3.weight(.bold))
                if let detail {
                    Text(verbatim: detail).font(.subheadline).foregroundStyle(Theme.labelSecondary)
                }
                Text(verbatim: counts(batch)).font(.subheadline).foregroundStyle(Theme.labelSecondary)
            }
            .multilineTextAlignment(.center)

            if !waiting.isEmpty {
                // Only what is missing transfers; a saved surah is never fetched twice.
                PillButton(
                    title: batch.saved.isEmpty && batch.active.isEmpty
                        ? "Download All (\(waiting.count.localizedString))" : "Download Remaining (\(waiting.count.localizedString))",
                    symbol: "arrow.down.to.line", isPrimary: true
                ) {
                    downloads.download(waiting)
                    dismiss()
                }
            }
            if !batch.active.isEmpty {
                HStack(spacing: 12) {
                    PillButton(title: "Pause") { downloads.pause(batch.active) }
                    PillButton(title: "Cancel Downloads") {
                        downloads.cancel(batch.active + batch.stopped.map { TrackKey($0.recording) })
                    }
                }
            }
            if !batch.saved.isEmpty {
                Button("Remove Downloads…", role: .destructive) { removing = batch.saved }
                    .frame(minHeight: 44)
            }
            // No size before the files arrive: asking the server for each of 114 would be a request apiece.
            Text(verbatim: [
                usesMobileData ? nil : String(localized: "Wi-Fi only. On mobile data this waits until you allow it once."),
                Downloads.freeBytes.map { String(localized: "\($0.byteCount) free") },
            ].compactMap { $0 }.joined(separator: " "))
                .font(.footnote)
                .foregroundStyle(Theme.labelSecondary)
                .multilineTextAlignment(.center)
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 28)
        .frame(maxWidth: .infinity)
        .confirmsDownloadRemoval($removing)
    }

    private func counts(_ batch: DownloadBatch) -> String {
        var counts = [String(localized: "\(items.count) surahs")]
        if !batch.saved.isEmpty { counts.append(String(localized: "\(batch.saved.count) saved")) }
        if !batch.active.isEmpty { counts.append(String(localized: "\(batch.active.count) in progress")) }
        if !batch.stopped.isEmpty { counts.append(String(localized: "\(batch.stopped.count) stopped")) }
        if unavailable > 0 { counts.append(String(localized: "\(unavailable) unavailable")) }
        return counts.joined(separator: " · ").localizedDigits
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
            Text(verbatim: String(localized: "Remove \(keys?.count ?? 0) downloads?").localizedDigits),
            isPresented: Binding(get: { keys != nil }, set: { if !$0 { keys = nil } }),
            titleVisibility: .visible
        ) {
            Button("Remove Downloads", role: .destructive) {
                downloads.remove(keys ?? [])
                keys = nil
            }
        } message: {
            Text("This frees \(bytes.byteCount) on this device. The surahs stay in your collections and history, and play over the network.")
        }
    }
}
