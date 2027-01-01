import AVFoundation
import CryptoKit
import Shared
import SwiftUI

/// What the listener asked to import. Kept on disk while the job runs, so a quit leaves it to retry.
struct ImportRequest: Codable, Equatable {
    var videoId: String
    /// Empty takes the video's own title.
    var title = ""
    var reciter = ""
    /// A collection the finished recording is also added to.
    var collectionId: String?
    /// The entry whose missing file this import brings back.
    var replacing: String?
    /// The entry this import makes, named before it starts so a relaunch can tell whether it did.
    var id: String?
}

/// The one import that is running, or the one that stopped and waits for Retry or Dismiss.
struct ImportJob: Equatable {
    enum Stage: Equatable {
        case installingTools(Double)
        case downloading(received: Int64, total: Int64)
        case checking
        case failed(String)
        /// Tilawa quit while it ran.
        case interrupted
    }

    var request: ImportRequest
    var stage: Stage

    var isRunning: Bool {
        switch stage {
        case .failed, .interrupted: false
        default: true
        }
    }

    /// Which stage this is, whatever has counted up within it.
    fileprivate var step: Int {
        switch stage {
        case .installingTools: 0
        case .downloading: 1
        case .checking: 2
        case .failed: 3
        case .interrupted: 4
        }
    }

    /// The stage in words, with how far it is.
    var status: String {
        switch stage {
        case .installingTools(let fraction):
            String(localized: "Installing tools · \(fraction.formatted(.percent.precision(.fractionLength(0))))")
        case .downloading(let received, let total) where total > 0:
            String(localized: "Downloading · \(received.formatted(.byteCount(style: .file, spellsOutZero: false))) of \(total.formatted(.byteCount(style: .file, spellsOutZero: false)))")
        case .downloading: String(localized: "Downloading")
        case .checking: String(localized: "Checking audio…")
        case .failed(let message): message
        case .interrupted: String(localized: "Interrupted. Tilawa quit during this import; its details are kept.")
        }
    }
}

/// Recordings imported from YouTube: one M4A file each, kept until the listener
/// deletes it. The shared core keeps the entries and every reference to them;
/// this class runs the one import job, checks the audio and owns the files.
///
/// Nothing here reaches diagnostics: no link, title, video id, path or helper output.
@MainActor
final class Imports: ObservableObject {
    @Published private(set) var recordings: [ImportedRecording] = []
    @Published private(set) var job: ImportJob? {
        didSet {
            // Each stage and the failure are said once; the bytes that count up within a stage are not.
            if let job, job.step != oldValue?.step { Self.announce(job.status) }
        }
    }
    /// Entries whose file is gone or damaged. They stay listed, as Unavailable.
    @Published private(set) var missing: Set<String> = []
    /// What the import tools take on disk; zero while they aren't installed.
    @Published private(set) var toolsBytes: Int64 = 0
    /// Something the last import could not do, such as joining a collection deleted meanwhile.
    @Published var notice: String?
    // Asked from any row's menu, shown once by the window.
    @Published var isAsking = false
    @Published var editing: ImportedRecording?
    @Published var deleting: ImportedRecording?
    /// A missing recording to bring back once the listener agrees to the tools it needs.
    @Published var reimporting: ImportedRecording?
    /// The recording the Imports page should bring into view, until it has.
    @Published var revealing: String?

    private let library: api.QuranLibrary
    private let userLibrary: UserLibrary
    private let history: ListeningHistory
    private let nowPlaying: NowPlaying
    private var running: Task<Void, Never>?
    private var process: Process?
    private var quitObserver: NSObjectProtocol?
    /// The video's own title, as the helper reports it before the transfer starts.
    private var videoTitle = ""

    init(library: api.QuranLibrary, userLibrary: UserLibrary, history: ListeningHistory, nowPlaying: NowPlaying) {
        self.library = library
        self.userLibrary = userLibrary
        self.history = history
        self.nowPlaying = nowPlaying
        recordings = LibraryWriteQueue.sync { library.imports() }
        toolsBytes = Self.installedToolsBytes()
        // Only what a quit left half done goes. A recording no entry names stays: the document that
        // named it may be the thing that was damaged.
        try? FileManager.default.removeItem(at: Self.staging)
        missing = Set(recordings.filter { recording in
            Self.fileURL(recording).map(Downloads.size) != recording.byteCount
        }.map(\.id))
        if let request = (try? Data(contentsOf: Self.jobFile)).flatMap({ try? JSONDecoder().decode(ImportRequest.self, from: $0) }) {
            if let id = request.id, recording(id) != nil, !missing.contains(id) {
                // It finished; only its job document was left.
                try? FileManager.default.removeItem(at: Self.jobFile)
            } else {
                // A file already moved into place stays: its entry may be what can't be read, and Retry writes over it.
                job = ImportJob(request: request, stage: .interrupted)
            }
        }
        // The helper goes with Tilawa. The job document stays, for Retry at the next launch.
        quitObserver = NotificationCenter.default.addObserver(
            forName: NSApplication.willTerminateNotification, object: nil, queue: .main
        ) { [weak self] _ in MainActor.assumeIsolated { if let process = self?.process, process.isRunning { process.terminate() } } }
    }

    /// What the recordings take on disk. A missing file takes nothing.
    var totalBytes: Int64 { recordings.filter { !missing.contains($0.id) }.reduce(0) { $0 + $1.byteCount } }
    var toolsInstalled: Bool { toolsBytes > 0 }

    func recording(_ id: String) -> ImportedRecording? { recordings.first { $0.id == id } }

    /// The import as the queue plays it, or nil while its file is missing.
    func item(_ id: String) -> QueueItem? {
        missing.contains(id) ? nil : recording(id).map(QueueItem.init)
    }

    /// The recording already imported from this video, whichever link named it.
    func existing(videoId: String) -> ImportedRecording? { recordings.first { $0.sourceVideoId == videoId } }

    // MARK: - Links

    enum Link: Equatable {
        case video(String)
        case playlist
        case invalid
    }

    /// The one video a pasted link names. Only HTTPS on YouTube's own hosts is read, and only the
    /// video's id is kept: the canonical link is rebuilt from it, so no share parameter survives.
    nonisolated static func link(_ text: String) -> Link {
        guard let components = URLComponents(string: text.trimmingCharacters(in: .whitespacesAndNewlines)),
              components.scheme?.lowercased() == "https", components.user == nil, components.port == nil,
              var host = components.host?.lowercased() else { return .invalid }
        for prefix in ["www.", "m.", "music."] where host.hasPrefix(prefix) { host.removeFirst(prefix.count) }
        let parts = components.path.split(separator: "/").map(String.init)
        let query = { (name: String) in components.queryItems?.first { $0.name == name }?.value }
        let candidate: String?
        switch host {
        case "youtu.be":
            candidate = parts.count == 1 ? parts[0] : nil
        case "youtube.com", "youtube-nocookie.com":
            if parts == ["watch"] {
                candidate = query("v")
            } else if parts.count == 2, ["shorts", "live", "embed"].contains(parts[0]) {
                candidate = parts[1]
            } else if parts == ["playlist"], query("list") != nil {
                return .playlist
            } else {
                candidate = nil
            }
        default:
            return .invalid
        }
        guard let id = candidate, id.count == 11, id.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") })
        else { return .invalid }
        return .video(id)
    }

    // MARK: - The job

    /// Starts the import. One runs at a time; the sheet doesn't offer a second.
    func start(_ request: ImportRequest) {
        guard job?.isRunning != true else { return }
        var request = request
        request.id = request.id ?? request.replacing ?? UUID().uuidString.lowercased()
        notice = nil
        job = ImportJob(request: request, stage: toolsInstalled ? .downloading(received: 0, total: 0) : .installingTools(0))
        try? FileManager.default.createDirectory(at: Downloads.root, withIntermediateDirectories: true)
        try? JSONEncoder().encode(request).write(to: Self.jobFile, options: .atomic)
        running = Task { [request] in
            do {
                try await run(request)
                dismissJob()
            } catch where error is CancellationError || Task.isCancelled {
                // Whatever step it was in, a cancelled import ends as one.
                dismissJob()
            } catch {
                try? FileManager.default.removeItem(at: Self.staging)
                job?.stage = .failed((error as? ImportFailure)?.message ?? String(localized: "The import didn't finish. Try again."))
            }
        }
    }

    func retry() {
        guard let job, !job.isRunning else { return }
        start(job.request)
    }

    /// Stops a running import and clears what it staged; dismisses one that stopped.
    func cancel() {
        running?.cancel()
        if job?.isRunning != true { dismissJob() }
    }

    private func dismissJob() {
        job = nil
        running = nil
        try? FileManager.default.removeItem(at: Self.jobFile)
        try? FileManager.default.removeItem(at: Self.staging)
    }

    private func run(_ request: ImportRequest) async throws {
        if !toolsInstalled { try await installTools() }
        try Task.checkCancellation()
        guard await Task.detached(priority: .utility, operation: { Self.toolsVerified() }).value else {
            // Changed since they were installed: they are never run, and the next import installs them again.
            discardTools()
            throw ImportFailure(String(localized: "The import tools couldn't be verified. Try again to install them."))
        }
        try Task.checkCancellation()
        job?.stage = .downloading(received: 0, total: 0)
        let staging = Self.staging
        try FileManager.default.createDirectory(at: staging.appendingPathComponent("tmp"), withIntermediateDirectories: true)

        videoTitle = ""
        let result = try await helper(videoId: request.videoId, staging: staging) { [weak self] line in
            if let title = line.removingPrefix("TILAWA_TITLE ") {
                self?.videoTitle = title
            } else if let progress = line.removingPrefix("TILAWA_PROGRESS ") {
                let numbers = progress.split(separator: " ").map { Int64(Double($0) ?? 0) }
                guard numbers.count == 3 else { return }
                self?.job?.stage = .downloading(received: numbers[0], total: numbers[1] > 0 ? numbers[1] : numbers[2])
            }
        }
        try Task.checkCancellation()
        let audio = staging.appendingPathComponent("audio.m4a")
        guard result.status == 0, FileManager.default.fileExists(atPath: audio.path) else {
            throw ImportFailure(Self.explain(result.errors))
        }

        job?.stage = .checking
        guard let checked = await Task.detached(priority: .utility, operation: {
            await Self.settle(audio) ? await Self.check(audio) : nil
        }).value else {
            throw ImportFailure(String(localized: "This Mac couldn't play the audio it received, so nothing was kept. Try another video."))
        }
        try Task.checkCancellation()

        let previous = request.replacing.flatMap(recording)
        let id = request.id ?? UUID().uuidString.lowercased()
        let title = request.title.trimmingCharacters(in: .whitespacesAndNewlines)
        let reciter = request.reciter.trimmingCharacters(in: .whitespacesAndNewlines)
        let imported = ImportedRecording(
            id: id,
            sourceVideoId: request.videoId,
            fileName: "\(id).m4a",
            title: !title.isEmpty ? title : !videoTitle.isEmpty ? videoTitle : String(localized: "Imported recording"),
            reciter: reciter.isEmpty ? nil : reciter,
            durationMs: checked.durationMs,
            byteCount: checked.bytes,
            checksumSha256: checked.sha256,
            importedAtMs: Int64(Date().timeIntervalSince1970 * 1000)
        )
        // The file is in place before the entry names it; after a quit in between, the job document names the file.
        guard let file = Self.fileURL(imported) else { throw ImportFailure(String(localized: "The import didn't finish. Try again.")) }
        try FileManager.default.createDirectory(at: Self.folder, withIntermediateDirectories: true)
        try? FileManager.default.removeItem(at: file)
        try FileManager.default.moveItem(at: audio, to: file)
        guard LibraryWriteQueue.sync({ library.addImport(recording: imported) }) else {
            try? FileManager.default.removeItem(at: file)
            throw ImportFailure(String(localized: "The import didn't finish. Try again."))
        }
        recordings = LibraryWriteQueue.sync { library.imports() }
        missing.remove(id)
        // An entry that was already there kept its names.
        let kept = recording(id) ?? imported
        if let previous, previous.checksumSha256 != kept.checksumSha256,
           let session = history.sessions.first(where: { $0.recording.sameTrack(other: kept.recording) }) {
            // Other bytes: the saved place no longer points at the same moment.
            history.remove(session)
        }
        if let collectionId = request.collectionId {
            if userLibrary.collection(collectionId) != nil {
                userLibrary.add(kept.recording, to: collectionId)
            } else {
                notice = String(localized: "The recording is in Imports. Its collection was deleted, so it wasn't added to one.")
            }
        }
        Self.announce(String(localized: "\(kept.title) imported"))
    }

    // MARK: - The library

    func update(_ recording: ImportedRecording, title: String, reciter: String) {
        _ = LibraryWriteQueue.sync { library.updateImport(id: recording.id, title: title, reciter: reciter) }
        recordings = LibraryWriteQueue.sync { library.imports() }
        if let updated = self.recording(recording.id) { nowPlaying.refresh(updated) }
    }

    /// Deletes the file and every place that held it. A deleted recording that was playing stops,
    /// and nothing starts in its place.
    func delete(_ recording: ImportedRecording) {
        // An import that would bring this recording back stops with it.
        if job?.request.replacing == recording.id { cancel() }
        if let file = Self.fileURL(recording) {
            try? FileManager.default.removeItem(at: file)
            // The entry is the only way back to a file that wouldn't go, so it stays with it.
            guard !FileManager.default.fileExists(atPath: file.path) else {
                let message = String(localized: "“\(recording.title)” couldn't be deleted. Try again.")
                notice = message
                return Self.announce(message)
            }
        }
        nowPlaying.forget(recording)
        _ = LibraryWriteQueue.sync { library.removeImport(id: recording.id) }
        recordings = LibraryWriteQueue.sync { library.imports() }
        missing.remove(recording.id)
        userLibrary.reload()
        history.reload()
    }

    /// Whether the one job is free for this recording: another that stopped keeps its details until it is dismissed.
    func canReimport(_ recording: ImportedRecording) -> Bool {
        job.map { !$0.isRunning && $0.request.replacing == recording.id } ?? true
    }

    /// Brings a missing file back from the same video, under the entry's own names.
    func reimport(_ recording: ImportedRecording) {
        start(ImportRequest(
            videoId: recording.sourceVideoId, title: recording.title, reciter: recording.reciter ?? "", replacing: recording.id
        ))
    }

    /// Where every place that holds a recording is named, for the delete confirmation.
    func references(to recording: ImportedRecording) -> [String] {
        let reference = recording.recording
        var names = userLibrary.collections.filter { collection in
            collection.items.contains { $0.recording.sameTrack(other: reference) }
        }.map(\.title)
        if history.sessions.contains(where: { $0.recording.sameTrack(other: reference) }) { names.append(String(localized: "History")) }
        if nowPlaying.holds(reference) { names.append(String(localized: "Queue")) }
        return names
    }

    // MARK: - Tools

    private struct Tool {
        let file: String
        let url: String
        let sha256: String
        let bytes: Int64
    }

    /// The exact builds the importer runs. Nothing else is ever executed: a download that doesn't
    /// match is discarded, and the installed files are checked again before every run.
    nonisolated private static let tools: [Tool] = {
        let ytdlp = Tool(
            file: "yt-dlp",
            url: "https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp_macos",
            sha256: "1f5896e8d8f6a29c97ce1b9831923284cbe852d086a52b9d7286065e5bbed619", bytes: 37_929_376
        )
        #if arch(arm64)
        let quickjs = Tool(
            file: "qjs",
            url: "https://github.com/quickjs-ng/quickjs/releases/download/v0.19.0/qjs-darwin-arm64",
            sha256: "7d5cb645b74e3c3f69b5b3b1c0467851d8d6e597c6edff12f60492a5af09e662", bytes: 1_414_128
        )
        #else
        let quickjs = Tool(
            file: "qjs",
            url: "https://github.com/quickjs-ng/quickjs/releases/download/v0.19.0/qjs-darwin-x86_64",
            sha256: "e1238931b00aa6957cd47d87708d01004c316be42e35bc973e54b519f75ea0a1", bytes: 1_236_048
        )
        #endif
        return [ytdlp, quickjs]
    }()

    /// What installing the tools downloads, for the sheet that asks first.
    nonisolated static var toolsDownloadBytes: Int64 { tools.reduce(0) { $0 + $1.bytes } }

    nonisolated private static func installedToolsBytes() -> Int64 {
        let sizes = tools.map { Downloads.size(toolsFolder.appendingPathComponent($0.file)) }
        return zip(sizes, tools).allSatisfy { $0 == $1.bytes } ? sizes.reduce(0, +) : 0
    }

    nonisolated private static func toolsVerified() -> Bool {
        tools.allSatisfy { sha256(of: toolsFolder.appendingPathComponent($0.file))?.sha256 == $0.sha256 }
    }

    private func installTools() async throws {
        let failure = ImportFailure(String(localized: "The import tools couldn't be installed. Check your connection and try again."))
        if let free = Downloads.freeBytes, free < Self.toolsDownloadBytes * 2 {
            throw ImportFailure(String(localized: "Not enough space on this Mac to install the import tools."))
        }
        let total = Double(Self.toolsDownloadBytes)
        var done: Int64 = 0
        try FileManager.default.createDirectory(at: Self.toolsFolder, withIntermediateDirectories: true)
        // One tool without the other is of no use, and nothing would show the room it takes.
        defer { if !toolsInstalled { discardTools() } }
        for tool in Self.tools {
            guard let url = URL(string: tool.url) else { throw failure }
            let base = done
            let watcher = DownloadWatcher { [weak self] received in
                Task { @MainActor in self?.job?.stage = .installingTools(Double(base + received) / total) }
            }
            let location: URL
            do {
                location = try await URLSession.shared.download(from: url, delegate: watcher).0
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                if (error as? URLError)?.code == .cancelled { throw CancellationError() }
                throw failure
            }
            guard await Task.detached(priority: .utility, operation: { Self.sha256(of: location) }).value?.sha256 == tool.sha256 else {
                try? FileManager.default.removeItem(at: location)
                throw ImportFailure(String(localized: "The import tools couldn't be verified. Try again to install them."))
            }
            let file = Self.toolsFolder.appendingPathComponent(tool.file)
            try? FileManager.default.removeItem(at: file)
            try FileManager.default.moveItem(at: location, to: file)
            try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: file.path)
            done += tool.bytes
        }
        toolsBytes = Self.installedToolsBytes()
    }

    /// Removes the tools. Every imported recording stays and plays: the system decodes them.
    func removeTools() {
        if job?.isRunning != true { discardTools() }
    }

    private func discardTools() {
        try? FileManager.default.removeItem(at: Self.toolsFolder)
        toolsBytes = 0
    }

    // MARK: - The helper

    private struct ImportFailure: Error {
        let message: String
        init(_ message: String) { self.message = message }
    }

    /// Runs the pinned helper for one video. Arguments are passed apart, never through a shell;
    /// its home, temporary files and output all stay inside the staging folder; it reads no
    /// configuration, follows no playlist and takes exactly one format or nothing.
    private func helper(
        videoId: String, staging: URL, onLine: @escaping @MainActor (String) -> Void
    ) async throws -> (status: Int32, errors: String) {
        let process = Process()
        process.executableURL = Self.toolsFolder.appendingPathComponent("yt-dlp")
        process.currentDirectoryURL = staging
        process.environment = [
            "HOME": staging.path, "TMPDIR": staging.appendingPathComponent("tmp").path,
            "PATH": "/usr/bin:/bin", "LANG": "en_US.UTF-8",
        ]
        process.arguments = [
            "--ignore-config", "--no-cache-dir", "--no-playlist", "--no-update", "--color", "never",
            // Nothing but the two pinned files runs: no plugins, no fetched components, and no other
            // JavaScript runtime the Mac happens to have, which would otherwise be preferred.
            "--no-plugin-dirs", "--no-remote-components", "--no-js-runtimes",
            "--js-runtimes", "quickjs:\(Self.toolsFolder.appendingPathComponent("qjs").path)",
            // AAC-LC in an M4A container, mono or stereo, or nothing: no fallback, no merging.
            "--format", "bestaudio[ext=m4a][acodec=mp4a.40.2][audio_channels<=2]",
            "--match-filters", "!is_live & live_status!=is_upcoming",
            // The stream is kept as it arrives: no fixing up, re-muxing or re-encoding.
            "--fixup", "never", "--no-part", "--no-mtime",
            "--paths", staging.path, "--output", "audio.%(ext)s",
            "--print", "before_dl:TILAWA_TITLE %(title)s", "--no-simulate",
            "--progress", "--newline",
            "--progress-template", "download:TILAWA_PROGRESS %(progress.downloaded_bytes|0)s %(progress.total_bytes|0)s %(progress.total_bytes_estimate|0)s",
            "--", "https://www.youtube.com/watch?v=\(videoId)",
        ]
        let output = Pipe(), errors = Pipe()
        process.standardOutput = output
        process.standardError = errors
        process.standardInput = FileHandle.nullDevice
        let lines = LineReader(onLine: onLine)
        output.fileHandleForReading.readabilityHandler = { handle in lines.feed(handle.availableData) }
        let collected = ErrorText()
        errors.fileHandleForReading.readabilityHandler = { handle in collected.append(handle.availableData) }
        self.process = process
        defer { self.process = nil }
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                process.terminationHandler = { finished in
                    output.fileHandleForReading.readabilityHandler = nil
                    errors.fileHandleForReading.readabilityHandler = nil
                    continuation.resume(returning: (finished.terminationStatus, collected.text))
                }
                do {
                    try process.run()
                    if Task.isCancelled { process.terminate() }
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        } onCancel: {
            // Ending a process that hasn't started is a crash.
            if process.isRunning { process.terminate() }
        }
    }

    /// The helper's last words as something a listener can act on. Its own text is never shown or logged.
    nonisolated static func explain(_ errors: String) -> String {
        let text = errors.lowercased()
        if text.contains("no space left") {
            return String(localized: "Not enough space on this Mac to finish the import. Nothing saved was removed.")
        }
        if text.contains("requested format is not available") || text.contains("no video formats") {
            return String(localized: "This video has no compatible M4A audio. Try another video.")
        }
        if text.contains("does not pass filter") || text.contains("live event") || text.contains("is live") || text.contains("premieres in") {
            return String(localized: "A live or upcoming video can't be imported. Try again once it has ended, or use another link.")
        }
        if text.contains("private video") || text.contains("sign in") || text.contains("members-only") || text.contains("confirm your age") || text.contains("age-restricted") {
            return String(localized: "This video needs a sign-in, so it can't be imported. Try another link.")
        }
        if text.contains("unavailable") || text.contains("not available") || text.contains("removed") {
            return String(localized: "This video is unavailable. Try another link.")
        }
        if text.contains("unable to download") || text.contains("timed out") || text.contains("connection") || text.contains("resolve") {
            return String(localized: "Could not connect. Please try again.")
        }
        return String(localized: "The import didn't finish. Try again.")
    }

    // MARK: - Checks

    /// YouTube serves its M4A audio in fragments, which the system player reads at twice its length
    /// and can't seek across. The same AAC frames are written out as a plain M4A file: copied by the
    /// system, never decoded or encoded again. A file that is already whole is left as it arrived.
    nonisolated static func settle(_ file: URL) async -> Bool {
        let asset = AVURLAsset(url: file)
        guard (try? await asset.load(.containsFragments)) == true else { return true }
        let whole = file.deletingLastPathComponent().appendingPathComponent("whole.m4a")
        try? FileManager.default.removeItem(at: whole)
        guard let session = AVAssetExportSession(asset: asset, presetName: AVAssetExportPresetPassthrough),
              (try? await session.export(to: whole, as: .m4a)) != nil else { return false }
        return (try? FileManager.default.replaceItemAt(file, withItemAt: whole)) != nil
    }

    /// The file's size, checksum and length when it is what Tilawa keeps: a whole, unprotected,
    /// audio-only MPEG-4 file with one AAC-LC track, mono or stereo at 44.1 or 48 kHz, that this
    /// Mac decodes at its start and again after a seek. The name is no evidence, so the file is read.
    nonisolated static func check(_ file: URL) async -> (sha256: String, bytes: Int64, durationMs: Int64)? {
        guard let header = try? FileHandle(forReadingFrom: file).read(upToCount: 12), header.count == 12,
              header[4..<8].elementsEqual("ftyp".utf8) else { return nil }
        let asset = AVURLAsset(url: file, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])
        guard let (tracks, duration, protected) = try? await asset.load(.tracks, .duration, .hasProtectedContent),
              !protected, tracks.count == 1, let track = tracks.first, track.mediaType == .audio,
              duration.isNumeric, duration.seconds > 0, duration.seconds.isFinite,
              let formats = try? await track.load(.formatDescriptions), formats.count == 1,
              let format = CMAudioFormatDescriptionGetStreamBasicDescription(formats[0])?.pointee,
              format.mFormatID == kAudioFormatMPEG4AAC, (1...2).contains(format.mChannelsPerFrame),
              [44_100, 48_000].contains(format.mSampleRate) else { return nil }
        // Decoded at the start and from the middle, apart from the player.
        for start in [CMTime.zero, CMTime(seconds: duration.seconds / 2, preferredTimescale: 600)] {
            guard let reader = try? AVAssetReader(asset: asset) else { return nil }
            let output = AVAssetReaderTrackOutput(track: track, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM])
            reader.add(output)
            reader.timeRange = CMTimeRange(start: start, duration: .positiveInfinity)
            guard reader.startReading(), output.copyNextSampleBuffer() != nil else { return nil }
            reader.cancelReading()
        }
        guard let hashed = sha256(of: file) else { return nil }
        return (hashed.sha256, hashed.bytes, Int64(duration.seconds * 1000))
    }

    nonisolated private static func sha256(of file: URL) -> (sha256: String, bytes: Int64)? {
        guard let handle = try? FileHandle(forReadingFrom: file) else { return nil }
        defer { try? handle.close() }
        var hasher = SHA256(), bytes: Int64 = 0
        while let chunk = try? handle.read(upToCount: 1 << 20), !chunk.isEmpty {
            hasher.update(data: chunk)
            bytes += Int64(chunk.count)
        }
        return (hasher.finalize().map { String(format: "%02x", $0) }.joined(), bytes)
    }

    // MARK: - Files

    nonisolated static var folder: URL { Downloads.root.appendingPathComponent("imports") }
    nonisolated private static var staging: URL { folder.appendingPathComponent(".staging") }
    nonisolated private static var toolsFolder: URL { Downloads.root.appendingPathComponent("import-tools") }
    nonisolated private static var jobFile: URL { Downloads.root.appendingPathComponent("import-job.json") }

    /// The recording's file, or nil when its name would lead anywhere but the imports folder.
    nonisolated static func fileURL(_ recording: ImportedRecording) -> URL? {
        let name = recording.fileName
        guard !name.isEmpty, !name.hasPrefix("."), (name as NSString).lastPathComponent == name else { return nil }
        return folder.appendingPathComponent(name)
    }

    private static func announce(_ text: String) {
        guard let window = NSApp?.mainWindow else { return }
        NSAccessibility.post(element: window, notification: .announcementRequested, userInfo: [
            .announcement: text, .priority: NSAccessibilityPriorityLevel.medium.rawValue,
        ])
    }
}

private extension String {
    func removingPrefix(_ prefix: String) -> String? { hasPrefix(prefix) ? String(dropFirst(prefix.count)) : nil }
}

/// Reports how much of a tools download has arrived.
private final class DownloadWatcher: NSObject, URLSessionTaskDelegate {
    private let onProgress: (Int64) -> Void
    private var observation: NSKeyValueObservation?

    init(onProgress: @escaping (Int64) -> Void) { self.onProgress = onProgress }

    func urlSession(_ session: URLSession, didCreateTask task: URLSessionTask) {
        observation = task.observe(\.countOfBytesReceived) { [onProgress] task, _ in onProgress(task.countOfBytesReceived) }
    }
}

/// Splits the helper's output into lines as it arrives and hands each to the main actor.
private final class LineReader: @unchecked Sendable {
    private var buffer = Data()
    private let lock = NSLock()
    private let onLine: @MainActor (String) -> Void

    init(onLine: @escaping @MainActor (String) -> Void) { self.onLine = onLine }

    func feed(_ data: Data) {
        lock.lock()
        buffer.append(data)
        var lines: [String] = []
        while let newline = buffer.firstIndex(of: 0x0A) {
            lines.append(String(decoding: buffer[buffer.startIndex..<newline], as: UTF8.self))
            buffer.removeSubrange(buffer.startIndex...newline)
        }
        lock.unlock()
        guard !lines.isEmpty else { return }
        let onLine = onLine
        Task { @MainActor in lines.forEach(onLine) }
    }
}

/// The end of what the helper wrote to its error stream, which only `explain` reads.
private final class ErrorText: @unchecked Sendable {
    private var data = Data()
    private let lock = NSLock()

    func append(_ more: Data) {
        lock.lock()
        data.append(more)
        if data.count > 16_384 { data.removeFirst(data.count - 16_384) }
        lock.unlock()
    }

    var text: String {
        lock.lock()
        defer { lock.unlock() }
        return String(decoding: data, as: UTF8.self)
    }
}
