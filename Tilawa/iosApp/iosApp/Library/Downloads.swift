import AVFoundation
import CryptoKit
import Network
import Shared
import SwiftUI
import UIKit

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
    /// The storage limit or the device has no room for it.
    case blocked

    /// Holding a transfer slot, or in line for one.
    var isActive: Bool {
        switch self {
        case .queued, .waitingForNetwork, .downloading, .verifying: true
        default: false
        }
    }
}

/// A surah kept on this device, under the names it was saved with.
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

/// Hands iOS's wake-up for finished transfers to `Downloads`.
final class TilawaAppDelegate: NSObject, UIApplicationDelegate {
    func application(
        _ application: UIApplication, handleEventsForBackgroundURLSession identifier: String,
        completionHandler: @escaping () -> Void
    ) {
        Downloads.backgroundEvents = completionHandler
    }
}

/// Surahs kept on this device: one audio file per recording and surah, whichever
/// list asked for it. The shared core keeps the saved records and resolves a
/// saved surah to its file. This class hands the transfers to a background
/// session, which carries them on while the app is suspended, checks the bytes,
/// and keeps the unfinished transfers in a document of its own.
@MainActor
final class Downloads: NSObject, ObservableObject {
    @Published private(set) var saved: [TrackKey: SavedSurah] = [:]
    /// Every surah that is waiting, transferring, paused or failed. Changes on transitions only.
    @Published private(set) var transfers: [TrackKey: DownloadState] = [:]
    /// Saved copies of a version the catalog has since replaced. They play from Downloads alone.
    @Published private(set) var earlier: Set<TrackKey> = []
    /// Whether there is no connection at all, as opposed to a metered one.
    @Published private(set) var isOffline = false
    let progress = TransferProgress()

    /// Settings: the most room downloads may take, in bytes (0 for no limit), and whether mobile
    /// data may carry them.
    static let limitKey = "downloadLimitBytes"
    static let meteredKey = "downloadsOnMetered"
    /// iOS's completion for a background wake-up, called once the finished transfers are handled.
    static var backgroundEvents: (() -> Void)?
    /// Where Settings keeps the limit and the mobile data choice; a UI test run has its own.
    static var defaults = UserDefaults.standard
    /// Room left alone on the device, whatever the limit says.
    private static let margin: Int64 = 200 << 20
    // ponytail: two tasks are handed to the system at a time, so a long line moves slowly while
    // the app is suspended. Hand over the whole line if background throughput matters.
    private static let maxConcurrent = 2

    /// What a transfer needs to carry on after a pause or a relaunch.
    private struct Attempt: Codable {
        var provider: String
        var editionId: Int32
        var chapterId: Int32
        /// Names its files, so a late write from an abandoned try never lands in a new one.
        var id = UUID().uuidString
        /// What the system gave back when the transfer stopped, to carry on from.
        var resume: String?
        /// The finished file, out of the system's hands and not yet checked.
        var staged: String?
        var expected: Int64?
        /// Where the bytes come from. What was gathered from another address is another version's audio.
        var url: String?
        /// Whether the request was made free to use mobile data, which its resume data repeats.
        var metered = false
        var paused = false
        var blocked = false
        var failure: String?
    }

    private final class Transfer {
        var attempt: Attempt
        /// Nil after a relaunch until the catalog names it again.
        var item: QueueItem?
        var task: URLSessionDownloadTask?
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
    /// False until the tasks the system kept from the last launch are back with their transfers.
    private var adopted = false
    /// Tasks this class has let go of, whose last calls are no longer about any transfer.
    private var released: Set<Int> = []
    /// How many surahs the last request still owes, for one announcement when they are done.
    private var announcedBatch = 0
    private let monitor = NWPathMonitor()
    private var path: NWPath?

    private lazy var session: URLSession = {
        // One session per state folder, so a test's transfers never meet the listener's.
        let configuration = URLSessionConfiguration.background(
            withIdentifier: "com.hashem.tilawa.downloads" + (Self.isIsolated ? "." + Self.root.lastPathComponent : "")
        )
        configuration.sessionSendsLaunchEvents = true
        configuration.isDiscretionary = false
        configuration.urlCache = nil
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
                let size = record.localPath.flatMap(Self.fileURL).map(Self.size)
                if record.status == .DOWNLOADED, let path = record.localPath, let bytes = record.byteCount, size == bytes {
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
            transfer.received = attempt.staged.flatMap(Self.fileURL).map(Self.size) ?? 0
            attempts[key] = transfer
            order.append(key)
            transfers[key] = attempt.paused ? .paused : attempt.blocked ? .blocked : attempt.failure.map(DownloadState.failed) ?? .queued
        }
        Self.removeStrayParts(keeping: Set(kept.flatMap { [$0.resume, $0.staged].compactMap { $0 } }))

        monitor.pathUpdateHandler = { [weak self] path in
            Task { @MainActor in
                self?.path = path
                self?.isOffline = path.status != .satisfied
                self?.pump()
            }
        }
        monitor.start(queue: .main)
        // Transfers the system carried on with while the app was away return to their rows.
        session.getAllTasks { [weak self] tasks in
            let running = tasks.compactMap { $0 as? URLSessionDownloadTask }
            Task { @MainActor in self?.adopt(running) }
        }
    }

    // MARK: - What is kept

    /// Saved in the version the catalog lists: what a row's check means.
    func isSaved(_ key: TrackKey) -> Bool { saved[key] != nil && !earlier.contains(key) }

    /// One surah's state for a row: its transfer, else whether the listed version is saved.
    func state(_ key: TrackKey) -> DownloadState? { transfers[key] ?? (isSaved(key) ? .saved : nil) }

    var savedBytes: Int64 { saved.values.reduce(0) { $0 + $1.bytes } }
    /// Bytes of transfers that haven't finished, which count against the limit too.
    var partialBytes: Int64 { attempts.values.reduce(0) { $0 + $1.received } }

    /// Room left on the device.
    static var freeBytes: Int64? {
        try? URL(fileURLWithPath: NSHomeDirectory())
            .resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]).volumeAvailableCapacityForImportantUsage
    }

    static var limit: Int64? {
        let bytes = Int64(defaults.integer(forKey: limitKey))
        return bytes > 0 ? bytes : nil
    }

    private var isMetered: Bool { path.map { $0.isExpensive || $0.isConstrained } ?? false }

    // MARK: - Requests

    /// Saves each surah that isn't saved or on its way, so two lists asking for one surah transfer
    /// it once. A surah that stopped (paused, failed, out of room) goes back in line.
    func download(_ items: [QueueItem]) {
        var started: [QueueItem] = []
        for item in items where !item.playsSavedCopy {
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
            detach(transfer, keeping: true)
            transfer.attempt.paused = true
            transfers[key] = .paused
        }
        if !keys.isEmpty { announce(String(localized: "Downloads paused")) }
        pump()
    }

    /// Lets waiting transfers use mobile data this once.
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

    /// Tries transfers again that stopped for room, after the limit or the storage changed.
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

    private func adopt(_ tasks: [URLSessionDownloadTask]) {
        for task in tasks {
            guard let key = Self.key(task.taskDescription), let transfer = attempts[key], transfer.task == nil,
                  awaitsTask(key), transfer.attempt.staged == nil, task.state == .running else {
                released.insert(task.taskIdentifier)
                task.cancel()
                continue
            }
            transfer.task = task
            // With mobile data off, a task free to use it was allowed to once.
            transfer.allowsMetered = transfer.attempt.metered && !Self.defaults.bool(forKey: Self.meteredKey)
            transfer.received = task.countOfBytesReceived
            if transfers[key] != .waitingForNetwork { transfers[key] = .downloading }
        }
        // A task that reported bytes before this and didn't last goes back in line.
        for (key, transfer) in attempts where transfer.task == nil && transfers[key] == .downloading {
            transfers[key] = .queued
        }
        adopted = true
        pump()
    }

    /// Starts what is in line, two at a time, and saves the line.
    private func pump() {
        guard adopted else { return }
        let usesMetered = Self.defaults.bool(forKey: Self.meteredKey)
        for (key, transfer) in attempts where transfer.task != nil && Self.mustAskAgain(
            metered: transfer.attempt.metered, allowed: usesMetered || transfer.allowsMetered,
            isHeld: transfers[key] == .waitingForNetwork && isMetered && !isOffline
        ) {
            detach(transfer)
            discard(transfer)
            transfers[key] = .queued
        }
        var running = attempts.values.filter { $0.task != nil }.count + transfers.values.filter { $0 == .verifying }.count
        let metered = isMetered && !usesMetered
        let now = Date()
        for key in order {
            guard let transfer = attempts[key], let item = transfer.item, transfer.task == nil,
                  transfers[key] == .queued || transfers[key] == .waitingForNetwork else { continue }
            // A file that has arrived needs only its check, which takes no connection.
            if transfer.attempt.staged == nil, isOffline || (metered && !transfer.allowsMetered) {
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
            start(transfer, key, item)
        }
        persist()
    }

    /// Whether a task has to be asked for again. The system holds it to the terms of its request, so
    /// turning mobile data off stops one that may use it, and allowing it frees one held for want of it.
    nonisolated static func mustAskAgain(metered: Bool, allowed: Bool, isHeld: Bool) -> Bool {
        metered ? !allowed : allowed && isHeld
    }

    /// Whether `more` bytes fit under the limit and on the device, beside what running transfers still expect.
    private func hasRoom(for more: Int64, apartFrom key: TrackKey) -> Bool {
        let reserved = attempts.reduce(Int64(0)) { total, entry in
            guard entry.key != key, transfers[entry.key] == .downloading, let expected = entry.value.attempt.expected else { return total }
            return total + max(0, expected - entry.value.received)
        }
        if let limit = Self.limit, savedBytes + partialBytes + reserved + more > limit { return false }
        if let free = Self.freeBytes, reserved + more + Self.margin > free { return false }
        return true
    }

    private func start(_ transfer: Transfer, _ key: TrackKey, _ item: QueueItem) {
        guard let url = URL(string: item.edition.audioUrl(chapterId: item.chapter.id)), url.scheme?.hasPrefix("http") == true,
              Self.relativePath(for: item) != nil else {
            return fail(key, String(localized: "This surah can't be downloaded right now."))
        }
        if transfer.attempt.url != url.absoluteString { discard(transfer) }
        transfer.attempt.url = url.absoluteString
        // A file that arrived while its check couldn't run needs only the check.
        if transfer.attempt.staged != nil { return verify(key, transfer, item) }
        let metered = transfer.allowsMetered || Self.defaults.bool(forKey: Self.meteredKey)
        // Resume data repeats the request it came from, so new terms start the transfer over.
        if transfer.attempt.metered != metered { discard(transfer) }
        let task: URLSessionDownloadTask
        if let resume = transfer.attempt.resume.flatMap(Self.fileURL), let data = try? Data(contentsOf: resume) {
            task = session.downloadTask(withResumeData: data)
        } else {
            var request = URLRequest(url: url)
            // The bytes on disk must be the file's own, so no encoding is negotiated.
            request.setValue("identity", forHTTPHeaderField: "Accept-Encoding")
            // Off Wi-Fi the system holds the transfer itself, while the app is suspended too.
            request.allowsExpensiveNetworkAccess = metered
            request.allowsConstrainedNetworkAccess = metered
            task = session.downloadTask(with: request)
            transfer.attempt.metered = metered
            transfer.attempt.expected = nil
            transfer.received = 0
        }
        task.taskDescription = Self.describe(key)
        // Streaming a surah comes before saving one.
        task.priority = URLSessionTask.lowPriority
        transfer.task = task
        transfers[key] = .downloading
        task.resume()
    }

    /// The transfer a delegate call is about: the one holding the task, or after a relaunch the
    /// one in line under its name.
    private func owner(_ description: String?, _ id: Int) -> (TrackKey, Transfer)? {
        guard !released.contains(id), let key = Self.key(description), let transfer = attempts[key] else { return nil }
        if let task = transfer.task { return task.taskIdentifier == id ? (key, transfer) : nil }
        return awaitsTask(key) ? (key, transfer) : nil
    }

    /// Whether a transfer is one a task may be carrying: in line, running or held for a network.
    private func awaitsTask(_ key: TrackKey) -> Bool {
        transfers[key] == .queued || transfers[key] == .downloading || transfers[key] == .waitingForNetwork
    }

    private func wrote(_ description: String?, _ id: Int, received: Int64, expected: Int64) {
        guard let (key, transfer) = owner(description, id) else { return }
        transfer.received = received
        if expected > 0 { transfer.attempt.expected = expected }
        if transfers[key] != .downloading { transfers[key] = .downloading }
        // Four times a second at most: a ring shows no more, and each step redraws it.
        guard Date().timeIntervalSince(transfer.published) >= 0.25 else { return }
        guard hasRoom(for: max(0, expected - received), apartFrom: key) else { return block(key) }
        publish(key, transfer)
    }

    /// Takes the finished file before the system removes it. An error page finishes this way too.
    private func stage(_ description: String?, _ id: Int, response: URLResponse?, from location: URL) {
        guard !released.contains(id), let key = Self.key(description), let transfer = attempts[key], awaitsTask(key),
              let http = response as? HTTPURLResponse else { return }
        transfer.busy = Self.busy(http)
        guard (200...299).contains(http.statusCode), http.mimeType?.hasPrefix("text/") != true else { return }
        // A transfer that finished while the app was away can report after its surah was asked
        // for again. Its file is the surah all the same, so the second request stops.
        if let task = transfer.task, task.taskIdentifier != id { detach(transfer) }
        let path = "audio/parts/\(transfer.attempt.id).part"
        guard let part = Self.fileURL(path) else { return }
        Self.prepare(part)
        try? FileManager.default.removeItem(at: part)
        guard (try? FileManager.default.moveItem(at: location, to: part)) != nil else { return }
        transfer.attempt.staged = path
        transfer.received = Self.size(part)
    }

    private func finish(_ description: String?, _ id: Int, error: NSError?) {
        guard released.remove(id) == nil, let (key, transfer) = owner(description, id) else { return }
        transfer.task = nil
        publish(key, transfer)
        let busy = transfer.busy
        transfer.busy = nil
        if error == nil, busy == nil {
            if let resume = transfer.attempt.resume.flatMap(Self.fileURL) { try? FileManager.default.removeItem(at: resume) }
            transfer.attempt.resume = nil
            guard transfer.attempt.staged != nil else { return fail(key, String(localized: "The download didn't finish. Try again.")) }
            transfers[key] = .queued
            return pump()
        }
        if let resume = error?.userInfo[NSURLSessionDownloadTaskResumeData] as? Data { keep(resume, for: transfer.attempt.id) }
        transfers[key] = .queued
        // The system ended it, as it does when the app is swiped away: it goes back in line.
        guard error?.code != NSURLErrorCancelled else { return pump() }
        // A busy server is tried again like a dropped connection, which keeps what arrived, a few times before it asks.
        // The system's own words for a dropped connection are no use to a listener.
        guard transfer.retries < 3 else {
            return fail(key, busy == nil ? String(localized: "The connection was lost.") : String(localized: "The download didn't finish. Try again."))
        }
        transfer.retries += 1
        let delay = max(pow(4, Double(transfer.retries - 1)), busy ?? 0)
        transfer.notBefore = Date().addingTimeInterval(delay)
        Task {
            try? await Task.sleep(nanoseconds: UInt64((delay + 0.1) * 1_000_000_000))
            pump()
        }
        pump()
    }

    private func waiting(_ description: String?, _ id: Int) {
        guard let (key, _) = owner(description, id) else { return }
        transfers[key] = .waitingForNetwork
    }

    /// Checks the finished file off the main thread, then puts it in place and tells the core.
    private func verify(_ key: TrackKey, _ transfer: Transfer, _ item: QueueItem) {
        guard let path = Self.relativePath(for: item), let file = Self.fileURL(path),
              let part = transfer.attempt.staged.flatMap(Self.fileURL) else {
            return fail(key, String(localized: "This surah can't be downloaded right now."))
        }
        transfers[key] = .verifying
        Task {
            // The core names the version this is and brings the timing a saved surah keeps.
            let result = try? await library.remoteSurah(chapterId: key.chapterId, editionId: key.editionId)
            guard attempts[key] === transfer, transfers[key] == .verifying else { return }
            guard let track = result?.track else {
                return fail(key, result?.failure?.localizedMessage ?? String(localized: "This surah can't be downloaded right now."))
            }
            let checked = await Task.detached(priority: .utility) { await Self.check(part) }.value
            guard attempts[key] === transfer, transfers[key] == .verifying else { return }
            guard let checked else {
                // Not whole, playable audio: nothing of it is worth keeping.
                discard(transfer)
                return fail(key, String(localized: "The download didn't finish. Try again."))
            }
            do {
                Self.prepare(file)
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

    /// Lets go of a transfer's task. With `keeping`, what has arrived is kept to carry on from.
    private func detach(_ transfer: Transfer, keeping: Bool = false) {
        guard let task = transfer.task else { return }
        transfer.task = nil
        released.insert(task.taskIdentifier)
        guard keeping else { return task.cancel() }
        let id = transfer.attempt.id
        task.cancel(byProducingResumeData: { [weak self] resume in
            Task { @MainActor in
                if let resume { self?.keep(resume, for: id) }
            }
        })
    }

    private func keep(_ resume: Data, for id: String) {
        // A transfer that has moved on since has no use for it.
        guard let transfer = attempts.values.first(where: { $0.attempt.id == id }), transfer.task == nil,
              transfer.attempt.staged == nil else { return }
        let path = "audio/parts/\(id).resume"
        guard let file = Self.fileURL(path) else { return }
        Self.prepare(file)
        guard (try? resume.write(to: file, options: .atomic)) != nil else { return }
        transfer.attempt.resume = path
        persist()
    }

    /// Drops what a transfer has gathered, so its next try starts from nothing.
    private func discard(_ transfer: Transfer) {
        for path in [transfer.attempt.resume, transfer.attempt.staged] {
            if let file = path.flatMap(Self.fileURL) { try? FileManager.default.removeItem(at: file) }
        }
        transfer.attempt.resume = nil
        transfer.attempt.staged = nil
        transfer.attempt.expected = nil
        transfer.received = 0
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
        detach(transfer, keeping: true)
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
        UIAccessibility.post(notification: .announcement, argument: text)
    }

    // MARK: - Checks

    /// How long to leave a server alone that can't answer for now, or nil when it did answer. A minute
    /// at most: past that the listener is asked instead.
    nonisolated static func busy(_ response: HTTPURLResponse) -> TimeInterval? {
        guard response.statusCode == 408 || response.statusCode == 429 || response.statusCode >= 500 else { return nil }
        return min(max(response.value(forHTTPHeaderField: "Retry-After").flatMap(Double.init) ?? 0, 0), 60)
    }

    /// The file's size and SHA-256 when it is playable audio; nil for anything else. The system
    /// has already held the transfer to the length the server gave.
    nonisolated private static func check(_ file: URL) async -> (sha256: String, bytes: Int64)? {
        guard let handle = try? FileHandle(forReadingFrom: file) else { return nil }
        defer { try? handle.close() }
        var hasher = SHA256(), bytes: Int64 = 0
        while let chunk = try? handle.read(upToCount: 1 << 20), !chunk.isEmpty {
            hasher.update(data: chunk)
            bytes += Int64(chunk.count)
        }
        // The part has no audio extension, so the asset is told what it holds.
        let asset = AVURLAsset(url: file, options: [AVURLAssetOverrideMIMETypeKey: "audio/mpeg"])
        guard bytes > 0, (try? await asset.load(.isPlayable)) == true else { return nil }
        return (hasher.finalize().map { String(format: "%02x", $0) }.joined(), bytes)
    }

    // MARK: - Files

    private static let isIsolated = ProcessInfo.processInfo.environment["TILAWA_STATE_DIR"]?.isEmpty == false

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

    func savedFile(_ key: TrackKey) -> URL? { saved[key].flatMap { Self.fileURL($0.path) } }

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

    /// Makes the folder a file goes in. Audio that can be downloaded again stays out of backups.
    nonisolated private static func prepare(_ file: URL) {
        try? FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        var audio = root.appendingPathComponent("audio"), values = URLResourceValues()
        values.isExcludedFromBackup = true
        try? audio.setResourceValues(values)
    }

    /// A task's name is its surah, which is all that survives a relaunch with it.
    nonisolated static func describe(_ key: TrackKey) -> String { "\(key.provider)|\(key.editionId)|\(key.chapterId)" }

    nonisolated static func key(_ description: String?) -> TrackKey? {
        let parts = (description ?? "").split(separator: "|")
        guard parts.count == 3, let edition = Int32(parts[1]), let chapter = Int32(parts[2]) else { return nil }
        return TrackKey(provider: String(parts[0]), editionId: edition, chapterId: chapter)
    }

    /// Files no transfer owns any more, left by a quit between a cancel and its cleanup.
    nonisolated private static func removeStrayParts(keeping owned: Set<String>) {
        let parts = root.appendingPathComponent("audio/parts")
        for file in (try? FileManager.default.contentsOfDirectory(at: parts, includingPropertiesForKeys: nil)) ?? []
        where !owned.contains("audio/parts/" + file.lastPathComponent) {
            try? FileManager.default.removeItem(at: file)
        }
    }
}

extension Downloads: URLSessionDownloadDelegate {
    nonisolated func urlSession(
        _ session: URLSession, downloadTask: URLSessionDownloadTask, didWriteData bytesWritten: Int64,
        totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64
    ) {
        let name = downloadTask.taskDescription, id = downloadTask.taskIdentifier
        MainActor.assumeIsolated { wrote(name, id, received: totalBytesWritten, expected: totalBytesExpectedToWrite) }
    }

    nonisolated func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo location: URL) {
        let name = downloadTask.taskDescription, id = downloadTask.taskIdentifier, response = downloadTask.response
        MainActor.assumeIsolated { stage(name, id, response: response, from: location) }
    }

    nonisolated func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        let name = task.taskDescription, id = task.taskIdentifier, error = error as NSError?
        MainActor.assumeIsolated { finish(name, id, error: error) }
    }

    nonisolated func urlSession(_ session: URLSession, taskIsWaitingForConnectivity task: URLSessionTask) {
        let name = task.taskDescription, id = task.taskIdentifier
        MainActor.assumeIsolated { waiting(name, id) }
    }

    nonisolated func urlSessionDidFinishEvents(forBackgroundURLSession session: URLSession) {
        MainActor.assumeIsolated {
            Self.backgroundEvents?()
            Self.backgroundEvents = nil
        }
    }
}
