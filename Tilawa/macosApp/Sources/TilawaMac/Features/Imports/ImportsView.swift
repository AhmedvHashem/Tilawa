import Shared
import SwiftUI

/// Library → Imports: the one running import above the recordings kept on this
/// Mac. An import has a title and an optional reciter, and nothing else: no
/// surah number, calligraphy, timing or āyah lens.
struct ImportsView: View {
    let query: String
    let clearSearch: () -> Void

    @EnvironmentObject private var imports: Imports
    @EnvironmentObject private var catalog: Catalog
    @Environment(\.playbackActions) private var playback
    @Environment(\.listeningHistory) private var history
    @State private var selection: String?
    @State private var currentRecording: SurahRecording?

    var body: some View {
        let queryKey = catalog.searchKey(for: query)
        let shown = imports.recordings.filter { catalog.matches($0.recording, queryKey: queryKey, queryNumber: nil) }
        Group {
            if imports.recordings.isEmpty && imports.job == nil {
                StateMessage(
                    symbol: "square.and.arrow.down",
                    title: "No imports yet",
                    message: "Paste a YouTube link to keep its audio on this Mac, with a title and reciter of your own.",
                    actionTitle: "Import from YouTube…",
                    action: { imports.isAsking = true }
                )
            } else {
                ScrollViewReader { scroll in ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        HStack(alignment: .firstTextBaseline) {
                            SectionHeading(
                                title: "Imports",
                                detail: String(localized: "\(String(localized: "\(imports.recordings.count) recordings")) · \(imports.totalBytes.formatted(.byteCount(style: .file, spellsOutZero: false))) · kept until you delete them")
                            )
                            Spacer()
                            Button("Import from YouTube…") { imports.isAsking = true }
                                .disabled(imports.job?.isRunning == true)
                        }
                        if let notice = imports.notice {
                            HStack {
                                Label { Text(verbatim: notice) } icon: { Image(systemName: "info.circle") }
                                Spacer()
                                Button("Dismiss") { imports.notice = nil }
                            }
                            .font(.system(size: 12))
                            .padding(12)
                            .card()
                        }
                        if let job = imports.job { ImportJobCard(job: job) }
                        if !shown.isEmpty {
                            VStack(alignment: .leading, spacing: 10) {
                                SectionHeading(title: "Saved", size: 14)
                                LazyVStack(spacing: 0) {
                                    ForEach(shown, id: \.id) { recording in
                                        row(recording, in: shown).rowDivider(recording.id != shown.last?.id)
                                    }
                                }
                                .card()
                            }
                        } else if !query.isEmpty {
                            StateMessage(symbol: "magnifyingglass", title: "No imports match").frame(height: 200)
                        }
                    }
                    .padding(.horizontal, 32)
                    .padding(.top, 26)
                    .padding(.bottom, 32)
                }
                .pauseHoverDuringMotion()
                .task(id: imports.revealing) {
                    guard let id = imports.revealing else { return }
                    // Shown once: a search that may hide the row goes, and the row is selected in view.
                    clearSearch()
                    selection = id
                    try? await Task.sleep(for: .milliseconds(100))
                    scroll.scrollTo(id, anchor: .center)
                    imports.revealing = nil
                } }
            }
        }
        .onAppear { currentRecording = playback.currentRecordingValue }
        .onReceive(playback.currentRecordingPublisher) { currentRecording = $0 }
    }

    private func row(_ recording: ImportedRecording, in shown: [ImportedRecording]) -> some View {
        let item = QueueItem(recording), reference = item.recording
        let isMissing = imports.missing.contains(recording.id)
        // Plays the list from here, from where this recording was left.
        let play = {
            let items = shown.filter { !imports.missing.contains($0.id) }.map(QueueItem.init)
            guard let start = items.firstIndex(of: item) else { return }
            let session = history?.sessions.first { $0.recording.sameTrack(other: reference) }
            playback.play(items, startingAt: start, positionMs: session?.resumePositionMs(currentRevision: item.edition.revision) ?? 0)
        }
        return SurahRow(
            recording: reference,
            chapter: item.chapter,
            isCurrent: currentRecording.map { $0.sameTrack(other: reference) } ?? false,
            isSelected: selection == recording.id,
            isAvailable: !isMissing,
            showsAyat: false,
            showsTime: false,
            select: { selection = recording.id },
            play: play,
            subtitle: {
                Text(verbatim: isMissing ? String(localized: "Unavailable · file missing") : item.reciter.displayName)
                    .font(.system(size: 11))
                    .foregroundStyle(Theme.labelSecondary)
                    .lineLimit(1)
            },
            detail: { EmptyView() },
            trailing: {
                Text(verbatim: (Double(recording.durationMs) / 1000).clockTime)
                    .frame(width: SurahColumns.time, alignment: .trailing)
                Text(verbatim: isMissing ? "" : recording.byteCount.formatted(.byteCount(style: .file, spellsOutZero: false)))
                    .frame(width: 64, alignment: .trailing)
            },
            control: {
                RowMenu(label: "More actions for \(recording.title)") {
                    RecordingActions(recording: reference, play: isMissing ? nil : play)
                }
            },
            actions: { RecordingActions(recording: reference, play: isMissing ? nil : play) }
        )
        .font(.system(size: 11.5).monospacedDigit())
        .foregroundStyle(Theme.labelSecondary)
    }
}

/// The running import, or the one that stopped: its stage in words, with Cancel, or Retry and Dismiss.
private struct ImportJobCard: View {
    let job: ImportJob
    @EnvironmentObject private var imports: Imports

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionHeading(title: job.isRunning ? "Importing" : "Not Imported", size: 14)
            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(verbatim: job.request.title.isEmpty ? String(localized: "YouTube video") : job.request.title)
                        .font(.system(size: 13, weight: .medium))
                        .lineLimit(1)
                    Text(verbatim: job.status)
                        .font(.system(size: 11.5).monospacedDigit())
                        .foregroundStyle(Theme.labelSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 12)
                if job.isRunning {
                    if let fraction { ProgressView(value: fraction).frame(width: 120) } else { ProgressView().controlSize(.small) }
                    Button("Cancel") { imports.cancel() }
                } else {
                    Button("Retry") { imports.retry() }
                    Button("Dismiss") { imports.cancel() }
                }
            }
            .padding(12)
            .card()
            .accessibilityElement(children: .contain)
        }
    }

    private var fraction: Double? {
        switch job.stage {
        case .installingTools(let fraction): fraction
        case .downloading(let received, let total) where total > 0: Double(received) / Double(total)
        default: nil
        }
    }
}

/// Paste a link, name the recording, then (the first time) agree to the tools it needs.
struct ImportSheet: View {
    /// The missing recording this brings back. It has its names already, so only the tools are asked about.
    var reimporting: ImportedRecording?

    @EnvironmentObject private var imports: Imports
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.dismiss) private var dismiss
    @State private var link = ""
    @State private var title = ""
    @State private var reciter = ""
    @State private var collectionId: String?
    @State private var problem: String?
    @State private var duplicate: ImportedRecording?
    /// The video the tools step is about to fetch.
    @State private var confirming: String?

    var body: some View {
        Group {
            if let video = reimporting?.sourceVideoId ?? confirming { toolsStep(video) } else { details }
        }
        .padding(20)
        .frame(width: 440)
    }

    private var details: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 3) {
                Text("Import from YouTube").font(.system(size: 15, weight: .semibold))
                Text("Save the original M4A audio to Imports on this Mac, for offline listening.")
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
            }
            Form {
                // A link reads left to right in every language; its label keeps the form's side.
                LabeledContent("Link") {
                    TextField("Link", text: $link, prompt: Text(verbatim: "https://youtu.be/…"))
                        .labelsHidden()
                        .environment(\.layoutDirection, .leftToRight)
                        .onChange(of: link) { _ in
                            problem = nil
                            duplicate = nil
                        }
                }
                TextField("Title", text: $title, prompt: Text("Video title"))
                TextField("Reciter", text: $reciter, prompt: Text("Optional"))
                Picker("Also add to", selection: $collectionId) {
                    Text("None").tag(String?.none)
                    ForEach(userLibrary.collections, id: \.id) { Text(verbatim: $0.title).tag(Optional($0.id)) }
                }
            }
            if duplicate != nil {
                HStack {
                    Label("Already in Imports. Same video, so nothing is copied.", systemImage: "checkmark.circle")
                    Spacer()
                    Button("Show Recording") {
                        imports.revealing = duplicate?.id
                        navigator.show(.imports)
                        dismiss()
                    }
                }
                .font(.system(size: 12))
            } else if let problem {
                Label { Text(verbatim: problem) } icon: { Image(systemName: "exclamationmark.circle") }
                    .font(.system(size: 12))
                    .foregroundStyle(.orange)
            }
            if imports.job?.isRunning == false {
                Text("This replaces the import that didn't finish.")
                    .font(.system(size: 11))
                    .foregroundStyle(Theme.labelSecondary)
            }
            Text("Only import recordings you have permission to download.")
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
            HStack {
                Spacer()
                Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction)
                Button(imports.toolsInstalled ? "Import M4A" : "Continue", action: proceed)
                    .keyboardShortcut(.defaultAction)
                    .disabled(link.trimmingCharacters(in: .whitespaces).isEmpty || imports.job?.isRunning == true)
            }
        }
    }

    private func toolsStep(_ videoId: String) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 3) {
                Text("Install import tools?").font(.system(size: 15, weight: .semibold))
                Text("First import only. They are kept apart from your recordings and can be removed in Settings.")
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
            }
            Form {
                LabeledContent("Import tools", value: Imports.toolsDownloadBytes.formatted(.byteCount(style: .file, spellsOutZero: false)))
                LabeledContent("This recording", value: String(localized: "Known after download"))
                if let free = Downloads.freeBytes {
                    LabeledContent("Free on this Mac", value: free.formatted(.byteCount(style: .file, spellsOutZero: false)))
                }
            }
            Text("Your link is not sent until you choose Install & Import.")
                .font(.system(size: 11))
                .foregroundStyle(Theme.labelSecondary)
            HStack {
                Spacer()
                if reimporting != nil {
                    Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction)
                } else {
                    // Back keeps what was typed.
                    Button("Back") { confirming = nil }.keyboardShortcut(.cancelAction)
                }
                Button("Install & Import") { start(videoId) }.keyboardShortcut(.defaultAction)
            }
        }
    }

    /// Reads the link here, before any tool is installed or anything is sent.
    private func proceed() {
        switch Imports.link(link) {
        case .invalid:
            problem = String(localized: "That isn't a link to a YouTube video. Paste one that opens a single video.")
        case .playlist:
            problem = String(localized: "That link is a playlist. Paste the link to one video in it.")
        case .video(let id):
            if let existing = imports.existing(videoId: id) {
                duplicate = existing
            } else if imports.toolsInstalled {
                start(id)
            } else {
                confirming = id
            }
        }
    }

    private func start(_ videoId: String) {
        if let reimporting {
            imports.reimport(reimporting)
        } else {
            imports.start(ImportRequest(videoId: videoId, title: title, reciter: reciter, collectionId: collectionId))
        }
        navigator.show(.imports)
        dismiss()
    }
}

/// An import's own names. Its file, length and source never change here.
struct ImportDetailsSheet: View {
    let recording: ImportedRecording

    @EnvironmentObject private var imports: Imports
    @Environment(\.dismiss) private var dismiss
    @State private var title = ""
    @State private var reciter = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Edit Details").font(.system(size: 15, weight: .semibold))
            Form {
                TextField("Title", text: $title)
                TextField("Reciter", text: $reciter, prompt: Text("Optional"))
            }
            HStack {
                Spacer()
                Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction)
                Button("Save") {
                    imports.update(recording, title: title, reciter: reciter)
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
                .disabled(title.trimmingCharacters(in: .whitespaces).isEmpty)
            }
        }
        .padding(20)
        .frame(width: 400)
        .onAppear {
            title = recording.title
            reciter = recording.reciter ?? ""
        }
    }
}

/// What an imported recording's menu offers, wherever it is listed.
struct ImportActions: View {
    let recording: SurahRecording
    var collectionId: String? = nil
    let play: (() -> Void)?
    var showsQueueInsertion = true

    @EnvironmentObject private var imports: Imports
    @EnvironmentObject private var userLibrary: UserLibrary
    @Environment(\.navigator) private var navigator
    @Environment(\.playbackActions) private var playback

    var body: some View {
        let imported = recording.importId.flatMap(imports.recording)
        let item = recording.importId.flatMap(imports.item)
        Button("Play") { play?() }.disabled(play == nil || item == nil)
        if showsQueueInsertion {
            Button("Play Next") { if let item { playback.enqueue(item, next: true) } }.disabled(item == nil)
            Button("Add to Queue") { if let item { playback.enqueue(item) } }.disabled(item == nil)
        }
        Divider()
        Button(userLibrary.isFavorite(recording) ? "Remove from Favorites" : "Add to Favorites") {
            userLibrary.toggleFavorite(recording)
        }
        Menu("Add to Collection") {
            ForEach(userLibrary.userCollections, id: \.id) { collection in
                Button(collection.name) { userLibrary.add(recording, to: collection.id) }
                    .disabled(userLibrary.contains(recording, in: collection.id))
            }
            if !userLibrary.userCollections.isEmpty { Divider() }
            Button("New Collection…") { navigator.newCollection(adding: recording) }
        }
        if let collectionId, collectionId != userLibrary.favorites.id {
            Button("Remove from Collection") { userLibrary.remove(recording, from: collectionId) }
        }
        Divider()
        Button("Edit Details…") { imports.editing = imported }.disabled(imported == nil)
        Button("Show in Imports") {
            imports.revealing = imported?.id
            navigator.show(.imports)
        }
        if let imported, item == nil {
            // Its file is gone: bring it back from the same video, or let the entry go.
            Button("Reimport") {
                if imports.toolsInstalled { imports.reimport(imported) } else { imports.reimporting = imported }
            }
            .disabled(!imports.canReimport(imported))
        }
        Divider()
        Button("Delete from Library…", role: .destructive) { imports.deleting = imported }.disabled(imported == nil)
    }
}

extension View {
    /// The window's one import sheet, details sheet and delete confirmation, whichever row asked.
    func presentsImports(_ imports: Imports) -> some View { modifier(ImportPresentation(imports: imports)) }
}

private struct ImportPresentation: ViewModifier {
    @ObservedObject var imports: Imports

    func body(content: Content) -> some View {
        let deleting = imports.deleting
        content
            .sheet(isPresented: $imports.isAsking) { ImportSheet() }
            .sheet(isPresented: Binding(get: { imports.reimporting != nil }, set: { if !$0 { imports.reimporting = nil } })) {
                if let reimporting = imports.reimporting { ImportSheet(reimporting: reimporting) }
            }
            .sheet(isPresented: Binding(get: { imports.editing != nil }, set: { if !$0 { imports.editing = nil } })) {
                if let editing = imports.editing { ImportDetailsSheet(recording: editing) }
            }
            .confirmationDialog(
                "Delete “\(deleting?.title ?? "")” from your library?",
                isPresented: Binding(get: { imports.deleting != nil }, set: { if !$0 { imports.deleting = nil } }),
                presenting: deleting
            ) { recording in
                Button("Delete Recording", role: .destructive) { imports.delete(recording) }
            } message: { recording in
                let references = imports.references(to: recording)
                let freed = recording.byteCount.formatted(.byteCount(style: .file, spellsOutZero: false))
                if imports.missing.contains(recording.id) {
                    Text(references.isEmpty
                        ? String(localized: "Its audio file is missing, so this frees no space. It can't be undone.")
                        : String(localized: "Its audio file is missing, so this frees no space. It is also removed from \(references.formatted(.list(type: .and))). It can't be undone."))
                } else { Text(references.isEmpty
                    ? String(localized: "This deletes its audio file and frees \(freed) on this Mac. It can't be undone.")
                    : String(localized: "This deletes its audio file and frees \(freed) on this Mac. It is also removed from \(references.formatted(.list(type: .and))). It can't be undone.")) }
            }
    }
}
