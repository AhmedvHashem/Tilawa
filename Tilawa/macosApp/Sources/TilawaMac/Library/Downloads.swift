import AppKit
import AVFoundation
import CryptoKit
import Network
import Shared
import SwiftUI

typealias DownloadRecord = com.hashem.tilawa.domain.model.DownloadRecord
typealias PlaybackTrack = com.hashem.tilawa.domain.model.PlaybackTrack

/// Where one surah stands between asked for and saved. Every list, the Downloads
/// page and the row menus use these states and their one set of words.
enum DownloadState: Equatable {
    case queued
    case waitingForNetwork
    case downloading
    case paused
    case verifying
    case saved
    case failed(String)
    /// The storage limit or the disk has no room for it.
    case blocked

    /// Holding a transfer slot, or in line for one.
    var isActive: Bool {
        switch self {
        case .queued, .waitingForNetwork, .downloading, .verifying: true
        default: false
        }
    }
}

/// A surah kept on this Mac, under the names it was saved with.
struct SavedSurah: Equatable {
    /// Nil only for a record written before downloads kept their names.
    let recording: SurahRecording?
    let bytes: Int64
    let path: String
    let revision: String?
    let hasTiming: Bool
}

/// How far each running transfer is. Apart from `Downloads`, so a tick
/// re-renders the progress rings and nothing else.
@MainActor
final class TransferProgress: ObservableObject {
    struct Bytes: Equatable {
        var received: Int64
        /// Zero while the server hasn't said.
        var expected: Int64
    }

    @Published fileprivate(set) var bytes: [TrackKey: Bytes] = [:]

    func fraction(_ key: TrackKey) -> Double {
        guard let bytes = bytes[key], bytes.expected > 0 else { return 0 }
        return min(Double(bytes.received) / Double(bytes.expected), 1)
    }
}

/// Surahs kept on this Mac: one audio file per recording and surah, whichever
/// list asked for it. The shared core keeps the saved records and resolves a
/// saved surah to its file; this class moves and checks the bytes, and keeps
/// the unfinished transfers in a document of its own.
@MainActor
final class Downloads: NSObject, ObservableObject {
    @Published private(set) var saved: [TrackKey: SavedSurah] = [:]
    /// Every surah that is waiting, transferring, paused or failed. Changes on transitions only.
    @Published private(set) var transfers: [TrackKey: DownloadState] = [:]
    /// Saved copies of a version the catalog has since replaced. They play from Downloads alone.
    @Published private(set) var earlier: Set<TrackKey> = []
    let progress = TransferProgress()

    /// Settings: the most room downloads may take, in bytes (0 for no limit), and whether a
    /// metered network may carry them.
    static let limitKey = "downloadLimitBytes"
    static let meteredKey = "downloadsOnMetered"
    /// Room left alone on the disk, whatever the limit says.
    private static let margin: Int64 = 200 << 20
    private static let maxConcurrent = 2

    /// What a transfer needs to carry on after a pause or a relaunch.
    private struct Attempt: Codable {
        var provider: String
        var editionId: Int32
        var chapterId: Int32
        /// Names the part file, so a late write from an abandoned try never lands in a new one.
        var id = UUID().uuidString
        var part: String?
        /// The validator the part arrived under. A part is only ever continued under it.
        var etag: String?
        var expected: Int64?
        var paused = false
        var blocked = false
        var failure: String?
    }

    private final class Transfer {
        var attempt: Attempt
        /// Nil after a relaunch until the catalog names it again.
        var item: QueueItem?
        var track: PlaybackTrack?
        var resolving: Task<Void, Never>?
        var task: URLSessionDataTask?
        var handle: FileHandle?
        var received: Int64 = 0
        var allowsMetered = false
        var retries = 0
        var notBefore = Date.distantPast
        /// How long a busy server asked to be left alone, until the next try is planned.
        var busy: TimeInterval?
        var published = Date.distantPast

        init(_ attempt: Attempt) { self.attempt = attempt }
    }

    private let library: api.QuranLibrary
    private var attempts: [TrackKey: Transfer] = [:]
    /// The order transfers were asked for, which is the order they run in.
    private var order: [TrackKey] = []
    private var keysByTask: [Int: TrackKey] = [:]
    /// How many surahs the last request still owes, for one announcement when they are done.
    private var announcedBatch = 0
    private let monitor = NWPathMonitor()
    private var path: NWPath?

    // ponytail: bytes are written on the main queue as they arrive, which the page cache keeps
    // cheap. A serial queue of its own if a fast link ever makes the interface stutter.
    private lazy var session: URLSession = {
        let configuration = URLSessionConfiguration.default
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 30
        return URLSession(configuration: configuration, delegate: self, delegateQueue: .main)
    }()

    private static var attemptsFile: URL { root.appendingPathComponent("transfers.json") }

    init(library: api.QuranLibrary) {
        self.library = library
        super.init()
        // A record whose file is gone or the wrong size stops counting, and its surah streams
        // again. Size only: hashing the library would hold up every launch.
        saved = LibraryWriteQueue.sync {
            var saved: [TrackKey: SavedSurah] = [:], gone: [DownloadRecord] = []
            for record in library.downloads() {
                let size = record.localPath.flatMap(Self.fileURL)
                    .flatMap { try? $0.resourceValues(forKeys: [.fileSizeKey]).fileSize }
                if record.status == .DOWNLOADED, let path = record.localPath, let bytes = record.byteCount,
                   size.map(Int64.init) == bytes {
                    saved[TrackKey(provider: record.provider, editionId: record.editionId, chapterId: record.chapterId)] = SavedSurah(
                        recording: record.recording, bytes: bytes, path: path,
                        revision: record.identity?.revision, hasTiming: record.hasTiming
                    )
                } else {
                    gone.append(record)
                }
            }
            library.removeDownloads(records: gone)
            return saved
        }
        // Unfinished transfers come back as they were left: paused ones paused, the rest in line
        // once the catalog names their recordings again.
        let kept = (try? Data(contentsOf: Self.attemptsFile)).flatMap { try? JSONDecoder().decode([Attempt].self, from: $0) } ?? []
        for attempt in kept {
            let key = TrackKey(provider: attempt.provider, editionId: attempt.editionId, chapterId: attempt.chapterId)
            let transfer = Transfer(attempt)
            transfer.received = attempt.part.flatMap(Self.fileURL).map(Self.size) ?? 0
            attempts[key] = transfer
            order.append(key)
            transfers[key] = attempt.paused ? .paused : attempt.blocked ? .blocked : attempt.failure.map(DownloadState.failed) ?? .queued
            publish(key, transfer)
        }
        // Before any new transfer can make a part of its own.
        Self.removeStrayParts(keeping: Set(kept.compactMap(\.part)))

        monitor.pathUpdateHandler = { [weak self] path in
            Task { @MainActor in
                self?.path = path
                self?.pump()
            }
        }
        monitor.start(queue: .main)
    }

    // MARK: - What is kept

    /// Saved in the version the catalog lists: what a row's check means.
    func isSaved(_ key: TrackKey) -> Bool { saved[key] != nil && !earlier.contains(key) }

    /// One surah's state for a row: its transfer, else whether the listed version is saved.
    func state(_ key: TrackKey) -> DownloadState? { transfers[key] ?? (isSaved(key) ? .saved : nil) }

    var savedCount: Int { saved.count }
    var savedBytes: Int64 { saved.values.reduce(0) { $0 + $1.bytes } }
    /// Bytes of transfers that haven't finished, which count against the limit too.
    var partialBytes: Int64 { attempts.values.reduce(0) { $0 + $1.received } }

    /// Room left on the volume that holds the downloads.
    static var freeBytes: Int64? {
        try? FileManager.default.homeDirectoryForCurrentUser
            .resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]).volumeAvailableCapacityForImportantUsage
    }

    static var limit: Int64? {
        let bytes = Int64(UserDefaults.standard.integer(forKey: limitKey))
        return bytes > 0 ? bytes : nil
    }

    private var isMetered: Bool { path.map { $0.isExpensive || $0.isConstrained } ?? false }
    /// Whether transfers wait because there is no connection at all, not because it is metered.
    var isOffline: Bool { path.map { $0.status != .satisfied } ?? false }

    // MARK: - Requests

    /// Saves each surah that isn't saved or on its way, so two lists asking for one surah transfer
    /// it once. A surah that stopped (paused, failed, out of room) goes back in line.
    func download(_ items: [QueueItem]) {
        var started: [QueueItem] = []
        for item in items where item.imported == nil {
            let key = TrackKey(item.recording)
            if isSaved(key) || transfers[key]?.isActive == true { continue }
            let transfer = attempts[key] ?? {
                let transfer = Transfer(Attempt(provider: key.provider, editionId: key.editionId, chapterId: key.chapterId))
                attempts[key] = transfer
                order.append(key)
                return transfer
            }()
            transfer.item = item
            requeue(key, transfer)
            started.append(item)
        }
        guard !started.isEmpty else { return }
        announcedBatch = started.count
        announce(started.count == 1
            ? String(localized: "Downloading \(started[0].chapter.displayName)")
            : String(localized: "Downloading \(started.count) surahs"))
        pump()
    }

    /// Puts stopped transfers back in line: paused, failed, or blocked for room.
    func resume(_ keys: [TrackKey]) {
        for key in keys {
            guard let transfer = attempts[key], transfers[key]?.isActive == false else { continue }
            requeue(key, transfer)
        }
        pump()
    }

    /// Stops transfers and keeps what has arrived, to carry on from later.
    func pause(_ keys: [TrackKey]) {
        for key in keys {
            guard let transfer = attempts[key], transfers[key]?.isActive == true else { continue }
            detach(transfer)
            transfer.attempt.paused = true
            transfers[key] = .paused
        }
        if !keys.isEmpty { announce(String(localized: "Downloads paused")) }
        pump()
    }

    /// Lets waiting transfers use the metered network this once.
    func allowOnce(_ keys: [TrackKey]) {
        keys.forEach { attempts[$0]?.allowsMetered = true }
        pump()
    }

    /// Stops transfers and discards what has arrived. Saved surahs stay.
    func cancel(_ keys: [TrackKey]) {
        for key in keys {
            guard let transfer = attempts.removeValue(forKey: key) else { continue }
            detach(transfer)
            discard(transfer)
            order.removeAll { $0 == key }
            transfers[key] = nil
            progress.bytes[key] = nil
        }
        pump()
    }

    /// Deletes saved audio. Collections and history keep their rows, which stream again.
    func remove(_ keys: [TrackKey]) {
        let removed = keys.compactMap { key in saved.removeValue(forKey: key).map { (key, $0) } }
        earlier.subtract(keys)
        LibraryWriteQueue.async { [library] in
            for (_, copy) in removed {
                // A file still playing is freed when the player lets go of it.
                if let file = Self.fileURL(copy.path) { try? FileManager.default.removeItem(at: file) }
            }
            library.removeDownloads(records: removed.map { key, _ in
                library.download(provider: key.provider, editionId: key.editionId, chapterId: key.chapterId)
            })
        }
        // The room it freed may be what a blocked transfer was waiting for.
        retryBlocked()
    }

    /// Tries transfers again that stopped for room, after the limit or the disk changed.
    func retryBlocked() {
        resume(transfers.filter { $0.value == .blocked }.map(\.key))
    }

    /// Once the catalog has loaded: transfers left from the last launch get their recordings back,
    /// and saved copies learn whether the catalog still lists their version.
    func attach(_ catalog: Catalog) {
        for (key, transfer) in attempts where transfer.item == nil {
            transfer.item = catalog.item(for: key)
        }
        // Nothing can finish a transfer whose recording left the catalog.
        cancel(attempts.filter { $0.value.item == nil }.map(\.key))
        earlier = Set(saved.compactMap { key, copy in
            guard let revision = copy.revision, let listed = catalog.item(for: key)?.edition.revision else { return nil }
            return listed == revision ? nil : key
        })
        pump()
    }

    // MARK: - Transfers

    private func requeue(_ key: TrackKey, _ transfer: Transfer) {
        transfer.attempt.paused = false
        transfer.attempt.blocked = false
        transfer.attempt.failure = nil
        transfer.retries = 0
        transfer.notBefore = .distantPast
        transfers[key] = .queued
    }

    /// Starts what is in line, two at a time, and saves the line.
    private func pump() {
        let metered = isMetered && !UserDefaults.standard.bool(forKey: Self.meteredKey)
        if metered {
            // The network or the setting changed under these. They keep what has arrived.
            for (key, transfer) in attempts where transfers[key] == .downloading && !transfer.allowsMetered {
                detach(transfer)
                transfers[key] = .waitingForNetwork
            }
        }
        var running = transfers.values.filter { $0 == .downloading || $0 == .verifying }.count
        let now = Date()
        for key in order {
            guard let transfer = attempts[key], let item = transfer.item,
                  transfers[key] == .queued || transfers[key] == .waitingForNetwork else { continue }
            if isOffline || (metered && !transfer.allowsMetered) {
                transfers[key] = .waitingForNetwork
                continue
            }
            if transfers[key] == .waitingForNetwork { transfers[key] = .queued }
            guard running < Self.maxConcurrent, transfer.notBefore <= now else { continue }
            guard hasRoom(for: 0, apartFrom: key) else {
                block(key)
                continue
            }
            running += 1
            transfers[key] = .downloading
            transfer.resolving = Task { await start(transfer, key, item) }
        }
        persist()
    }

    /// Whether `more` bytes fit under the limit and on the disk, beside what running transfers still expect.
    private func hasRoom(for more: Int64, apartFrom key: TrackKey) -> Bool {
        let reserved = attempts.reduce(Int64(0)) { total, entry in
            guard entry.key != key, transfers[entry.key] == .downloading, let expected = entry.value.attempt.expected else { return total }
            return total + max(0, expected - entry.value.received)
        }
        if let limit = Self.limit, savedBytes + partialBytes + reserved + more > limit { return false }
        if let free = Self.freeBytes, reserved + more + Self.margin > free { return false }
        return true
    }

    /// The core names the provider's own file and brings the timing a saved surah keeps.
    private func start(_ transfer: Transfer, _ key: TrackKey, _ item: QueueItem) async {
        do {
            let result = try await library.remoteSurah(chapterId: key.chapterId, editionId: key.editionId)
            // Paused and resumed while this resolved: a later start has the transfer.
            guard !Task.isCancelled, attempts[key] === transfer, transfers[key] == .downloading else { return }
            guard let track = result.track, let url = URL(string: track.trackUrl), url.scheme?.hasPrefix("http") == true,
                  let path = Self.relativePath(for: item) else {
                return fail(key, result.failure?.localizedMessage ?? String(localized: "This surah can't be downloaded right now."))
            }
            let partPath = (path as NSString).deletingPathExtension + ".\(transfer.attempt.id).part"
            // Each version has a folder of its own, and a part is only ever continued as the version it began.
            if transfer.attempt.part != partPath { discard(transfer) }
            guard let part = Self.fileURL(partPath) else { return fail(key, String(localized: "This surah can't be downloaded right now.")) }
            transfer.attempt.part = partPath
            transfer.track = track
            try FileManager.default.createDirectory(at: part.deletingLastPathComponent(), withIntermediateDirectories: true)
            // Audio that can be downloaded again stays out of backups.
            var audio = Self.root.appendingPathComponent("audio"), values = URLResourceValues()
            values.isExcludedFromBackup = true
            try? audio.setResourceValues(values)

            var request = URLRequest(url: url)
            // The bytes on disk must be the file's own, so no encoding is negotiated.
            request.setValue("identity", forHTTPHeaderField: "Accept-Encoding")
            let size = Self.size(part)
            if size > 0, let etag = transfer.attempt.etag {
                request.setValue("bytes=\(size)-", forHTTPHeaderField: "Range")
                request.setValue(etag, forHTTPHeaderField: "If-Range")
                transfer.received = size
            } else {
                // Nothing vouches for a part without its validator, so it starts again.
                try? FileManager.default.removeItem(at: part)
                transfer.received = 0
                transfer.attempt.expected = nil
            }
            let task = session.dataTask(with: request)
            // Streaming a surah comes before saving one.
            task.priority = URLSessionTask.lowPriority
            transfer.task = task
            keysByTask[task.taskIdentifier] = key
            task.resume()
        } catch is CancellationError {
            return
        } catch {
            guard !Task.isCancelled, attempts[key] === transfer, transfers[key] == .downloading else { return }
            // The system's own words are no use to a listener.
            fail(key, String(localized: "This surah can't be downloaded right now."))
        }
    }

    /// Reads the response before any byte is kept. Returns whether the body should arrive.
    private func accept(_ response: URLResponse, task id: Int) -> Bool {
        guard let key = keysByTask[id], let transfer = attempts[key],
              let part = transfer.attempt.part.flatMap(Self.fileURL) else { return false }
        let incomplete = String(localized: "The download didn't finish. Try again.")
        guard let http = response as? HTTPURLResponse else {
            fail(key, incomplete)
            return false
        }
        if let wait = Self.busy(http) {
            // Its answer isn't kept, and the task it ends goes back in line.
            transfer.busy = wait
            return false
        }
        let etag = http.value(forHTTPHeaderField: "ETag")
        switch Self.resumption(
            status: http.statusCode, contentRange: http.value(forHTTPHeaderField: "Content-Range"),
            have: transfer.received, expected: transfer.attempt.expected
        ) {
        case .append where etag != nil && etag != transfer.attempt.etag:
            // More of another file than the one the part began.
            restart(key, transfer)
            return false
        case .append(let total):
            transfer.attempt.expected = total
        case .whole:
            // The whole file: a first request, or a server that ignored the range or changed the file.
            try? FileManager.default.removeItem(at: part)
            transfer.received = 0
            transfer.attempt.expected = http.expectedContentLength > 0 ? http.expectedContentLength : nil
            // A weak validator doesn't promise the same bytes.
            transfer.attempt.etag = etag.flatMap { $0.hasPrefix("W/") ? nil : $0 }
        case .restart:
            restart(key, transfer)
            return false
        case .reject:
            fail(key, incomplete)
            return false
        }
        // An error page arrives with a good status too.
        guard http.mimeType?.hasPrefix("text/") != true else {
            fail(key, incomplete)
            return false
        }
        guard hasRoom(for: max(0, (transfer.attempt.expected ?? 0) - transfer.received), apartFrom: key) else {
            block(key)
            return false
        }
        if !FileManager.default.fileExists(atPath: part.path) { FileManager.default.createFile(atPath: part.path, contents: nil) }
        guard let handle = try? FileHandle(forWritingTo: part), (try? handle.seekToEnd()) != nil else {
            fail(key, incomplete)
            return false
        }
        transfer.handle = handle
        publish(key, transfer)
        persist()
        return true
    }

    private func append(_ data: Data, task id: Int) {
        guard let key = keysByTask[id], let transfer = attempts[key], let handle = transfer.handle else { return }
        do {
            try handle.write(contentsOf: data)
        } catch {
            // The disk filled under the transfer.
            return (error as NSError).code == NSFileWriteOutOfSpaceError ? block(key) : fail(key, String(localized: "The download didn't finish. Try again."))
        }
        transfer.received += Int64(data.count)
        // Four times a second at most: a ring shows no more, and each step redraws it.
        guard Date().timeIntervalSince(transfer.published) >= 0.25 else { return }
        publish(key, transfer)
        // No length was given to hold room for, so the room is checked as the bytes arrive.
        if transfer.attempt.expected == nil, !hasRoom(for: 0, apartFrom: key) { block(key) }
    }

    private func finish(task id: Int, error: Error?) {
        // A transfer that was paused, cancelled or failed has already given up its task.
        guard let key = keysByTask.removeValue(forKey: id), let transfer = attempts[key] else { return }
        try? transfer.handle?.close()
        transfer.handle = nil
        transfer.task = nil
        publish(key, transfer)
        guard error != nil else { return verify(key, transfer) }
        // A dropped connection keeps its part and tries again a few times before it asks.
        // The system's own words for a dropped connection are no use to a listener.
        let busy = transfer.busy
        transfer.busy = nil
        guard transfer.retries < 3 else {
            return fail(key, busy == nil ? String(localized: "The connection was lost.") : String(localized: "The download didn't finish. Try again."))
        }
        transfer.retries += 1
        let delay = max(pow(4, Double(transfer.retries - 1)), busy ?? 0)
        transfer.notBefore = Date().addingTimeInterval(delay)
        transfers[key] = .queued
        Task {
            try? await Task.sleep(nanoseconds: UInt64((delay + 0.1) * 1_000_000_000))
            pump()
        }
        pump()
    }

    /// Checks the finished part off the main thread, then puts it in place and tells the core.
    private func verify(_ key: TrackKey, _ transfer: Transfer) {
        guard let item = transfer.item, let track = transfer.track, let path = Self.relativePath(for: item),
              let file = Self.fileURL(path), let part = transfer.attempt.part.flatMap(Self.fileURL) else {
            return fail(key, String(localized: "This surah can't be downloaded right now."))
        }
        transfers[key] = .verifying
        let expected = transfer.attempt.expected ?? -1
        Task {
            let checked = await Task.detached(priority: .utility) { await Self.check(part, expectedBytes: expected) }.value
            guard attempts[key] === transfer, transfers[key] == .verifying else { return }
            guard let checked else {
                // Not whole, playable audio: nothing of it is worth continuing.
                discard(transfer)
                return fail(key, String(localized: "The download didn't finish. Try again."))
            }
            do {
                try? FileManager.default.removeItem(at: file)
                try FileManager.default.moveItem(at: part, to: file)
            } catch {
                return fail(key, String(localized: "The download didn't finish. Try again."))
            }
            let recording = item.recording, replaced = saved[key]
            LibraryWriteQueue.async { [library] in
                let isRecorded = library.completeDownload(
                    chapterId: key.chapterId, track: track, localPath: path,
                    checksumSha256: checked.sha256, byteCount: checked.bytes, recording: recording
                )
                // An earlier version goes only once the new one is on record. Without a record the new one goes.
                if replaced?.path != path, let stale = isRecorded ? replaced.flatMap({ Self.fileURL($0.path) }) : file {
                    try? FileManager.default.removeItem(at: stale)
                }
                if !isRecorded { Task { @MainActor in self.unrecorded(key, item, path: path, replaced: replaced) } }
            }
            saved[key] = SavedSurah(
                recording: recording, bytes: checked.bytes, path: path,
                revision: track.identity.revision, hasTiming: track.timing != nil
            )
            earlier.remove(key)
            attempts[key] = nil
            order.removeAll { $0 == key }
            transfers[key] = nil
            progress.bytes[key] = nil
            if !transfers.values.contains(where: \.isActive) {
                announce(announcedBatch > 1
                    ? String(localized: "Downloads finished")
                    : String(localized: "\(item.chapter.displayName) downloaded"))
                announcedBatch = 0
            }
            pump()
        }
    }

    /// The disk refused the record, so the surah isn't saved: what was there before still is, and
    /// Retry fetches the new one again.
    private func unrecorded(_ key: TrackKey, _ item: QueueItem, path: String, replaced: SavedSurah?) {
        guard saved[key]?.path == path, attempts[key] == nil else { return }
        saved[key] = replaced
        if let replaced, replaced.path != path { earlier.insert(key) }
        let transfer = Transfer(Attempt(provider: key.provider, editionId: key.editionId, chapterId: key.chapterId))
        transfer.item = item
        attempts[key] = transfer
        order.append(key)
        fail(key, String(localized: "The download didn't finish. Try again."))
    }

    /// Lets go of a transfer's request and file handle. Its part stays for whoever decides next.
    private func detach(_ transfer: Transfer) {
        transfer.resolving?.cancel()
        transfer.resolving = nil
        if let task = transfer.task {
            keysByTask[task.taskIdentifier] = nil
            task.cancel()
            transfer.task = nil
        }
        try? transfer.handle?.close()
        transfer.handle = nil
    }

    /// Drops what a transfer has gathered, so its next try starts from nothing.
    private func discard(_ transfer: Transfer) {
        if let part = transfer.attempt.part.flatMap(Self.fileURL) { try? FileManager.default.removeItem(at: part) }
        transfer.attempt.part = nil
        transfer.attempt.etag = nil
        transfer.attempt.expected = nil
        transfer.received = 0
    }

    /// Starts a transfer again from nothing: its part can't be continued.
    private func restart(_ key: TrackKey, _ transfer: Transfer) {
        detach(transfer)
        discard(transfer)
        transfers[key] = .queued
        DispatchQueue.main.async { self.pump() }
    }

    private func fail(_ key: TrackKey, _ message: String) {
        guard let transfer = attempts[key] else { return }
        detach(transfer)
        transfer.attempt.failure = message
        transfers[key] = .failed(message)
        announce(String(localized: "Download of \(transfer.item?.chapter.displayName ?? "") failed"))
        DispatchQueue.main.async { self.pump() }
    }

    private func block(_ key: TrackKey) {
        guard let transfer = attempts[key] else { return }
        detach(transfer)
        transfer.attempt.blocked = true
        if transfers[key] != .blocked { announce(String(localized: "Not enough space to download")) }
        transfers[key] = .blocked
        DispatchQueue.main.async { self.pump() }
    }

    private func publish(_ key: TrackKey, _ transfer: Transfer) {
        transfer.published = Date()
        progress.bytes[key] = .init(received: transfer.received, expected: transfer.attempt.expected ?? 0)
    }

    /// Transitions only: the line is written when it changes, never per byte.
    private var persisted = Data()
    private func persist() {
        guard let data = try? JSONEncoder().encode(order.compactMap { attempts[$0]?.attempt }), data != persisted else { return }
        persisted = data
        // In line behind the core's own writes: a finished surah leaves this document only once it is on record.
        LibraryWriteQueue.async {
            try? FileManager.default.createDirectory(at: Self.root, withIntermediateDirectories: true)
            try? data.write(to: Self.attemptsFile, options: .atomic)
        }
    }

    /// One spoken line per change that matters, never per percent.
    private func announce(_ text: String) {
        guard let window = NSApp?.mainWindow else { return }
        NSAccessibility.post(element: window, notification: .announcementRequested, userInfo: [
            .announcement: text, .priority: NSAccessibilityPriorityLevel.medium.rawValue,
        ])
    }

    // MARK: - Checks

    enum Resumption: Equatable {
        /// The response continues the part; the whole file is this long.
        case append(total: Int64)
        /// The response is the whole file from its first byte.
        case whole
        /// The part can't be continued; ask again without it.
        case restart
        case reject
    }

    /// What a response means for a part of `have` bytes. Bytes are appended only to a 206 that
    /// starts exactly where the part ends, of a file as long as it was before.
    nonisolated static func resumption(status: Int, contentRange: String?, have: Int64, expected: Int64? = nil) -> Resumption {
        switch status {
        case 200: return .whole
        case 206 where have > 0:
            // "bytes 100-999/1000"
            let parts = (contentRange ?? "").split(whereSeparator: { " -/".contains($0) })
            guard parts.count == 4, parts[0] == "bytes", let start = Int64(parts[1]), let end = Int64(parts[2]),
                  let total = Int64(parts[3]), start == have, end == total - 1,
                  expected == nil || expected == total else { return .restart }
            return .append(total: total)
        case 416 where have > 0: return .restart
        default: return .reject
        }
    }

    /// How long to leave a server alone that can't answer for now, or nil when it did answer. A minute
    /// at most: past that the listener is asked instead.
    nonisolated static func busy(_ response: HTTPURLResponse) -> TimeInterval? {
        guard response.statusCode == 408 || response.statusCode == 429 || response.statusCode >= 500 else { return nil }
        return min(max(response.value(forHTTPHeaderField: "Retry-After").flatMap(Double.init) ?? 0, 0), 60)
    }

    /// The file's size and SHA-256 when it is whole, playable audio; nil for anything else.
    nonisolated private static func check(_ file: URL, expectedBytes: Int64) async -> (sha256: String, bytes: Int64)? {
        guard let handle = try? FileHandle(forReadingFrom: file) else { return nil }
        defer { try? handle.close() }
        var hasher = SHA256(), bytes: Int64 = 0
        while let chunk = try? handle.read(upToCount: 1 << 20), !chunk.isEmpty {
            hasher.update(data: chunk)
            bytes += Int64(chunk.count)
        }
        // The part has no audio extension, so the asset is told what it holds.
        let asset = AVURLAsset(url: file, options: [AVURLAssetOverrideMIMETypeKey: "audio/mpeg"])
        guard bytes > 0, expectedBytes < 0 || bytes == expectedBytes,
              (try? await asset.load(.isPlayable)) == true else { return nil }
        return (hasher.finalize().map { String(format: "%02x", $0) }.joined(), bytes)
    }

    // MARK: - Files

    /// Tilawa's own folder in Application Support, where the core keeps its documents. Never a
    /// cache directory, which the system may empty.
    nonisolated static let root: URL = {
        let override = ProcessInfo.processInfo.environment["TILAWA_STATE_DIR"].flatMap { $0.isEmpty ? nil : $0 }
        let directory = override.map { URL(fileURLWithPath: $0) }
            ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Tilawa")
        return directory.standardizedFileURL
    }()

    /// Where a surah's audio is kept, under `root`. Built from ids and a hash alone, so no name,
    /// remote path or raw revision reaches the file system.
    nonisolated static func relativePath(for item: QueueItem) -> String? {
        guard item.edition.provider == "mp3quran.net" else { return nil }
        let revision = SHA256.hash(data: Data(item.edition.revision.utf8)).map { String(format: "%02x", $0) }.joined()
        return "audio/v1/mp3quran.net/\(item.edition.id)/\(revision)/\(String(format: "%03d", item.chapter.id)).mp3"
    }

    /// The file a saved path names, or nil when it would land outside `root`.
    nonisolated static func fileURL(_ relativePath: String) -> URL? {
        let file = root.appendingPathComponent(relativePath).standardizedFileURL
        return file.path.hasPrefix(root.path + "/") ? file : nil
    }

    /// What the player opens: a stream's address, or the saved file when the core resolved a download.
    nonisolated static func playbackURL(_ trackUrl: String) -> URL? {
        if let url = URL(string: trackUrl), url.scheme != nil { return url }
        return fileURL(trackUrl)
    }

    nonisolated static func size(_ file: URL) -> Int64 {
        Int64((try? file.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0)
    }

    /// A saved surah's file, which its length is read from without a connection.
    func savedFile(_ key: TrackKey) -> URL? { saved[key].flatMap { Self.fileURL($0.path) } }

    /// Parts no transfer owns any more, left by a quit between a cancel and its cleanup.
    nonisolated private static func removeStrayParts(keeping owned: Set<String>) {
        let audio = root.appendingPathComponent("audio")
        guard let files = FileManager.default.enumerator(at: audio, includingPropertiesForKeys: nil) else { return }
        for case let file as URL in files where file.pathExtension == "part" {
            let relative = String(file.standardizedFileURL.path.dropFirst(root.path.count + 1))
            if !owned.contains(relative) { try? FileManager.default.removeItem(at: file) }
        }
    }
}

extension Downloads: URLSessionDataDelegate {
    nonisolated func urlSession(
        _ session: URLSession, dataTask: URLSessionDataTask, didReceive response: URLResponse,
        completionHandler: @escaping (URLSession.ResponseDisposition) -> Void
    ) {
        let id = dataTask.taskIdentifier
        completionHandler(MainActor.assumeIsolated { accept(response, task: id) } ? .allow : .cancel)
    }

    nonisolated func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        let id = dataTask.taskIdentifier
        MainActor.assumeIsolated { append(data, task: id) }
    }

    nonisolated func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        let id = task.taskIdentifier
        MainActor.assumeIsolated { finish(task: id, error: error) }
    }
}
