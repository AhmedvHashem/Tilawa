import AVFoundation
import SwiftUI

/// Surah lengths read from the audio files, since the provider lists none.
/// AVFoundation's reading is the same length the player bar shows. It matched
/// a full frame count on constant-bitrate files; a file that changes bitrate
/// part-way can be off by a few seconds.
actor SurahLengths {
    private struct InFlightLoad {
        let id: UUID
        let asset: AVURLAsset
        let task: Task<Double?, Never>
        var waiters: Int
    }

    private let maxConcurrent = 3
    private var active = 0
    private var waiters: [(id: UUID, continuation: CheckedContinuation<Bool, Never>)] = []
    // ponytail: kept for the session only; persist it if re-reading on launch shows up.
    private var known: [URL: Double] = [:]
    private var inFlight: [URL: InFlightLoad] = [:]

    func seconds(for url: URL) async -> Double? {
        if let seconds = known[url] { return seconds }
        if inFlight[url] != nil {
            return await joinInFlight(url: url)
        }

        guard await acquireSlot() else { return nil }
        if Task.isCancelled {
            releaseSlot()
            return nil
        }
        if let seconds = known[url] {
            releaseSlot()
            return seconds
        }
        if inFlight[url] != nil {
            releaseSlot()
            return await joinInFlight(url: url)
        }

        let loadID = UUID()
        let asset = AVURLAsset(url: url)
        let task = Task<Double?, Never> {
            guard !Task.isCancelled,
                  let time = try? await asset.load(.duration),
                  time.isNumeric else { return nil }
            return time.seconds
        }
        inFlight[url] = InFlightLoad(id: loadID, asset: asset, task: task, waiters: 1)

        let result = await withTaskCancellationHandler {
            await task.value
        } onCancel: {
            Task { await self.cancelCaller(url: url, loadID: loadID) }
        }
        finishLoad(url: url, loadID: loadID, result: result)
        return result
    }

    private func joinInFlight(url: URL) async -> Double? {
        guard var existing = inFlight[url] else { return known[url] }
        let loadID = existing.id
        let task = existing.task
        existing.waiters += 1
        inFlight[url] = existing
        return await withTaskCancellationHandler {
            await task.value
        } onCancel: {
            Task { await self.cancelCaller(url: url, loadID: loadID) }
        }
    }

    private func cancelCaller(url: URL, loadID: UUID) {
        guard var load = inFlight[url], load.id == loadID else { return }
        load.waiters -= 1
        if load.waiters <= 0 {
            inFlight[url] = nil
            load.task.cancel()
            load.asset.cancelLoading()
            releaseSlot()
        } else {
            inFlight[url] = load
        }
    }

    private func finishLoad(url: URL, loadID: UUID, result: Double?) {
        if inFlight[url]?.id == loadID {
            inFlight[url] = nil
            releaseSlot()
        }
        if let result { known[url] = result }
    }

    private func acquireSlot() async -> Bool {
        if Task.isCancelled { return false }
        if active < maxConcurrent {
            active += 1
            return true
        }
        let id = UUID()
        return await withTaskCancellationHandler {
            await self.enqueueWaiter(id)
        } onCancel: {
            Task { await self.cancelWaiter(id) }
        }
    }

    private func enqueueWaiter(_ id: UUID) async -> Bool {
        await withCheckedContinuation { continuation in
            if Task.isCancelled {
                continuation.resume(returning: false)
            } else if active < maxConcurrent {
                active += 1
                continuation.resume(returning: true)
            } else {
                waiters.append((id, continuation))
            }
        }
    }

    private func cancelWaiter(_ id: UUID) {
        guard let index = waiters.firstIndex(where: { $0.id == id }) else { return }
        let waiter = waiters.remove(at: index)
        waiter.continuation.resume(returning: false)
    }

    private func releaseSlot() {
        if !waiters.isEmpty {
            let next = waiters.removeFirst()
            next.continuation.resume(returning: true)
        } else {
            active = max(0, active - 1)
        }
    }
}

extension EnvironmentValues {
    /// The app's one reader of surah lengths, shared so each file is read once.
    @Entry var surahLengths: SurahLengths? = nil
}
