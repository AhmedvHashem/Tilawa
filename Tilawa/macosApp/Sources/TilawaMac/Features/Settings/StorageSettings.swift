import SwiftUI

/// Settings → Storage: what Tilawa keeps on this Mac, one place for downloads
/// and imports. The tools are counted apart from the recordings, and nothing
/// saved is ever removed to make room.
struct StorageSettings: View {
    @ObservedObject var downloads: Downloads
    @ObservedObject var imports: Imports
    let router: AppRouter

    @AppStorage(Downloads.limitKey) private var limit = 0
    @AppStorage(Downloads.meteredKey) private var usesMetered = false
    @Environment(\.openWindow) private var openWindow

    private static let limits = [0, 1, 5, 10, 25, 50, 100].map { $0 * 1_000_000_000 }

    var body: some View {
        let unfinished = downloads.partialBytes
        let used = downloads.savedBytes + imports.totalBytes + imports.toolsBytes + unfinished
        Form {
            Section {
                usage("Downloads", downloads.savedBytes)
                usage("Imports", imports.totalBytes)
                usage("Import tools", imports.toolsBytes)
                usage("Unfinished downloads", unfinished)
            } header: {
                Text(verbatim: [
                    String(localized: "\(used.formatted(.byteCount(style: .file, spellsOutZero: false))) used by Tilawa"),
                    Downloads.freeBytes.map { String(localized: "\($0.formatted(.byteCount(style: .file, spellsOutZero: false))) free on this Mac") },
                ].compactMap { $0 }.joined(separator: " · "))
            }

            Section {
                Picker("Storage limit", selection: $limit) {
                    // A saved limit that is not a choice stays visible.
                    ForEach(Set(Self.limits + [limit]).sorted(), id: \.self) { bytes in
                        Text(bytes == 0 ? String(localized: "No limit") : Int64(bytes).formatted(.byteCount(style: .file, spellsOutZero: false))).tag(bytes)
                    }
                }
                // More room may be what a stopped download was waiting for.
                .onChange(of: limit) { _ in downloads.retryBlocked() }
                Toggle("Download on metered networks", isOn: $usesMetered)
                    .onChange(of: usesMetered) { _ in downloads.allowOnce([]) }
            } header: {
                Text("Downloads")
            } footer: {
                Text("Downloads stop at the limit, and saved audio is never removed for you. On a Personal Hotspot or in Low Data Mode, downloads wait unless you allow them.")
                    .font(.footnote)
                    .foregroundStyle(.secondary)
            }

            Section {
                LabeledContent {
                    Button("Manage…") { show(.downloads) }
                } label: {
                    Text("Downloads")
                    Text(verbatim: "\(String(localized: "\(downloads.savedCount) surahs")) · \(downloads.savedBytes.formatted(.byteCount(style: .file, spellsOutZero: false)))")
                }
                LabeledContent {
                    Button("Show") { show(.imports) }
                } label: {
                    Text("Imports")
                    Text(verbatim: "\(String(localized: "\(imports.recordings.count) recordings")) · \(imports.totalBytes.formatted(.byteCount(style: .file, spellsOutZero: false)))")
                }
                LabeledContent {
                    Button("Remove") { imports.removeTools() }
                        .disabled(!imports.toolsInstalled || imports.job?.isRunning == true)
                } label: {
                    Text("Import tools")
                    Text(imports.toolsInstalled
                        ? "\(imports.toolsBytes.formatted(.byteCount(style: .file, spellsOutZero: false))). Removing them keeps every recording playable."
                        : "Not installed. The first import installs them.")
                }
            }
        }
        .formStyle(.grouped)
    }

    private func usage(_ title: LocalizedStringKey, _ bytes: Int64) -> some View {
        LabeledContent(title, value: bytes.formatted(.byteCount(style: .file, spellsOutZero: false)))
    }

    /// The page in the main window, brought forward from Settings.
    private func show(_ destination: AppRouter.Destination) {
        router.destination = destination
        NSApp.windows.first { $0.identifier?.rawValue.contains("main") == true || $0.contentViewController != nil && $0.canBecomeMain }?
            .makeKeyAndOrderFront(nil)
    }
}
