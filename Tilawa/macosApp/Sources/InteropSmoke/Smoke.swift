import Foundation
import Shared

@main
struct InteropSmoke {
    static func main() async throws {
        if CommandLine.arguments.count == 4, CommandLine.arguments[1] == "--library-probe" {
            try checkLibrary(marker: CommandLine.arguments[2], phase: CommandLine.arguments[3])
            return
        }
        try runLibraryProbe()
        let rules = api.ListeningRules()
        precondition(rules.matches(value: "الْإِخْلَاص", query: "الاخلاص"))
        precondition(rules.searchKey(value: "١۱٤") == "114")
        precondition(rules.matchesEdition(riwayah: "1", style: "Mujawwad", timed: true,
                                         selectedRiwayah: nil, selectedStyle: "Mujawwad", syncOnly: true))
        let order = rules.shuffleOrder(size: 114, seed: 9)
        precondition(order.map(Int.init).sorted() == Array(0..<114))
        let library = api.QuranLibrary()
        let chapters = try await library.chapters()
        precondition(chapters.count == 114)
        let reciters = try await library.reciters()
        precondition(reciters.failure == nil && !reciters.reciters.isEmpty)
        let snapshot = try await library.allEditions()
        precondition(snapshot.failure == nil)
        let ordered = snapshot.editions
        func selectedIds(_ style: String?) -> [Int32] {
            snapshot.matchingEditionIndices(selectedRiwayah: nil, selectedStyle: style, syncOnly: false)
                .map { ordered[Int($0)] }
                .filter { $0.provider == "mp3quran.net" && $0.reciterId == 51 }
                .map { $0.id }
        }
        precondition(selectedIds(nil) == [53] && selectedIds("Mujawwad") == [51])
        print("Recording selection passed (default 53, Mujawwad 51).")
        let editions = try await library.editions(reciterId: 123)
        precondition(editions.failure == nil)
        precondition(editions.editions.contains { $0.id == 123 })
        let streamResult = try await library.surahStream(chapterId: 1, editionId: 123)
        precondition(streamResult.failure == nil && streamResult.track != nil)
        let asyncTiming = try await library.surahTiming(chapterId: 1, editionId: 123)
        precondition(asyncTiming.count == 7)
        // Āyah lookups read the timing the core cached above; an edition without any answers nil.
        let (first, second, last) = (asyncTiming[0], asyncTiming[1], asyncTiming[6])
        precondition(library.ayahAt(editionId: 123, chapterId: 1, positionMs: first.startMs) == first.verseNumber)
        precondition(library.recitedAyahAt(editionId: 123, chapterId: 1, positionMs: first.startMs) == first.verseNumber)
        precondition(library.nextAyahStartMs(editionId: 123, chapterId: 1, positionMs: first.startMs) == second.startMs)
        precondition(library.previousAyahStartMs(editionId: 123, chapterId: 1, positionMs: second.startMs) == first.startMs)
        precondition(library.nextAyahStartMs(editionId: 123, chapterId: 1, positionMs: last.startMs) == nil)
        precondition(library.ayahAt(editionId: 999_999, chapterId: 1, positionMs: first.startMs) == nil)
        precondition(rules.previousSurahGoesBack(positionMs: 3_000, queueIndex: 1)
            && !rules.previousSurahGoesBack(positionMs: 3_001, queueIndex: 1)
            && !rules.previousSurahGoesBack(positionMs: 0, queueIndex: 0))
        precondition(rules.recordsSession(positionMs: 1_001, durationMs: 60_000)
            && !rules.recordsSession(positionMs: 1_000, durationMs: 60_000)
            && !rules.recordsSession(positionMs: 5_000, durationMs: 0))
        precondition(rules.periodicSaveDue(sinceLastSaveMs: 10_001) && !rules.periodicSaveDue(sinceLastSaveMs: 10_000))
        print("Playback rules and cached āyah navigation passed.")
        let result = try await library.surah(chapterId: 1, editionId: 123)
        precondition(result.failure == nil)
        let track = result.track!
        precondition(track.verses.count == 7)
        // The reader's text: all of Al-Baqarah crosses the bridge with its markers and plain spelling intact.
        let baqarah = try await library.surahStream(chapterId: 2, editionId: 123).track!
        let reader = library.readerText(track: baqarah)!
        precondition(reader.verses.count == 286 && reader.basmalah?.isEmpty == false)
        precondition(reader.verses.allSatisfy {
            !$0.plain.isEmpty && $0.text.unicodeScalars.last?.value == 0xFC00 + UInt32($0.number) - 1
        })
        print("Reader text round-tripped 286 āyāt of Al-Baqarah.")
        if let timing = track.timing, let first = timing.first {
            precondition(library.verseAt(positionMs: first.startMs, timing: timing) == first.verseNumber)
        }
        let invalid = try await library.surah(chapterId: 115, editionId: 123)
        precondition(invalid.failure?.code == .SURAH_UNAVAILABLE && invalid.failure?.retryable == false)
        print("Swift Export catalog, models and structured failures passed (\(reciters.reciters.count) reciters, \(track.timing?.count ?? 0) timing segments).")
    }

    private static func runLibraryProbe() throws {
        let files = FileManager.default
        let marker = UUID().uuidString
        let root = files.temporaryDirectory.appendingPathComponent(marker)
        let folder = root.appendingPathComponent("Library/Application Support/Tilawa")
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? files.removeItem(at: root) }
        let seed = """
        [{"recording":{"editionId":123,"chapterId":1,"reciterId":123,"reciterName":"Test","style":"Murattal","riwayah":"Hafs","revision":"\(marker)"},"positionMs":0,"durationMs":60000,"heardFraction":0,"lastPlayedAtMs":0}]
        """
        try seed.write(to: folder.appendingPathComponent("sessions.json"), atomically: true, encoding: .utf8)
        for phase in ["write", "read"] {
            let child = Process()
            child.executableURL = Bundle.main.executableURL
            child.environment = ProcessInfo.processInfo.environment.merging(["CFFIXED_USER_HOME": root.path]) { _, new in new }
            child.arguments = ["--library-probe", marker, phase]
            try child.run()
            child.waitUntilExit()
            precondition(child.terminationStatus == 0, "Library \(phase) failed")
        }
        print("Cross-process replay, revision and collection checks passed.")
    }

    private static func checkLibrary(marker: String, phase: String) throws {
        let library = api.QuranLibrary()
        let sessions = library.sessions()
        // A private fixture must be visible through the native bridge before any write.
        guard sessions.count == 1, let session = sessions.first, session.recording.revision == marker else {
            throw CocoaError(.fileReadCorruptFile)
        }
        if phase == "write" {
            for (index, position) in [60_000, 59_000, 30_000].enumerated() {
                library.recordSession(recording: session.recording, positionMs: Int64(position),
                                      durationMs: 60_000, ayah: nil, playedAtMs: Int64(index + 1))
            }
            guard let collection = library.createCollection(name: marker, nowMs: 4),
                  library.addToCollection(id: collection.id, recording: session.recording, nowMs: 5) else {
                throw CocoaError(.fileWriteUnknown)
            }
        } else {
            precondition(session.resumePositionMs(currentRevision: marker) == 30_000)
            precondition(session.resumePositionMs(currentRevision: "changed") == 0 && session.heardFraction == 1)
            let collection = library.collections().first { $0.name == marker }
            precondition(collection?.items.count == 1 && collection?.items.first?.recording.revision == marker)
        }
    }
}
