import Foundation
import Shared

/// Owns the single shared `QuranLibrary` instance and application-scoped services for the iOS app.
@MainActor
final class AppDependencies {
    private let library: api.QuranLibrary
    let catalog: Catalog
    let userLibrary: UserLibrary
    let history: ListeningHistory
    let player: PlaybackController
    let nowPlaying: NowPlaying
    let surahLengths: SurahLengths
    let playbackActions: PlaybackActions
    let downloads: Downloads

    init() {
        let library = api.QuranLibrary()
        let userLibrary = UserLibrary(library: library)
        let history = ListeningHistory(library: library)
        let downloads = Downloads(library: library)
        self.downloads = downloads

        #if DEBUG
        if ProcessInfo.processInfo.environment["TILAWA_TEST_LOCAL_FIXTURE"] == "1" {
            let fixture = LocalUITestFixture.make()
            if ProcessInfo.processInfo.environment["TILAWA_TEST_ROW_PREVIEWS"] == "1",
               ProcessInfo.processInfo.environment["TILAWA_TEST_ISOLATION_ID"]?.isEmpty == false {
                _ = userLibrary.create(named: "Morning")
                _ = userLibrary.create(named: "Evening")
                for chapter in fixture.chapters {
                    let recording = QueueItem(reciter: fixture.reciters[0], edition: fixture.editions[0], chapter: chapter).recording
                    history.record(recording, positionMs: 5000, durationMs: 25000, ayah: 1)
                    userLibrary.toggleFavorite(recording)
                }
            }
            let catalog = Catalog(
                library: library,
                chaptersProvider: { fixture.chapters },
                recitersProvider: { com.hashem.tilawa.domain.model.RecitersResult(reciters: fixture.reciters, failure: nil) },
                editionsProvider: {
                    EditionsResult(
                        editions: fixture.editions,
                        failure: nil,
                        filterRiwayat: [fixture.riwayah],
                        moreRiwayat: [],
                        filterStyles: ["Murattal"],
                        moreStyles: []
                    )
                }
            )
            let player = PlaybackController(configuresAudioSession: false, registersSystemControls: false)
            player.volume = 0
            let nowPlaying = NowPlaying(
                library: library,
                player: player,
                history: history,
                stream: fixture.stream
            )
            self.library = library
            self.userLibrary = userLibrary
            self.catalog = catalog
            self.history = history
            self.player = player
            self.nowPlaying = nowPlaying
            self.surahLengths = SurahLengths()
            self.playbackActions = PlaybackActions(nowPlaying)
            return
        }
        #endif

        let catalog = Catalog(library: library)
        let player = PlaybackController()
        let nowPlaying = NowPlaying(library: library, player: player, history: history)
        nowPlaying.isSaved = {
            let key = TrackKey($0.recording)
            return $0.playsSavedCopy ? downloads.saved[key] != nil : downloads.isSaved(key)
        }
        nowPlaying.isOffline = { downloads.isOffline }

        self.library = library
        self.userLibrary = userLibrary
        self.catalog = catalog
        self.history = history
        self.player = player
        self.nowPlaying = nowPlaying
        self.surahLengths = SurahLengths()
        self.playbackActions = PlaybackActions(nowPlaying)
    }
}

#if DEBUG
private enum LocalUITestFixture {
    struct BundleData {
        let riwayah: Riwayah
        let chapters: [Chapter]
        let reciters: [Reciter]
        let editions: [RecitationEdition]
        let stream: StreamSource
    }

    static func make() -> BundleData {
        // Long enough that a slow CI simulator can't play through to the next surah mid-test.
        let wavURL = createSilentWAV(seconds: 180)
        let riwayah = Riwayah(id: 1, name: "Ḥafṣ ʿan ʿĀṣim", arabicName: "حفص عن عاصم")
        let basit = Reciter(
            id: 51,
            name: "Abdul Basit Abdul Samad",
            arabicName: "عبد الباسط عبد الصمد",
            provider: "mp3quran.net"
        )
        let edition = RecitationEdition(
            id: 53,
            reciterId: basit.id,
            riwayah: riwayah,
            style: "Murattal",
            serverBaseUrl: wavURL.deletingLastPathComponent().absoluteString,
            availableSurahs: Set([1, 2]),
            hasTiming: false,
            isFeatured: true,
            provider: "mp3quran.net",
            revision: "local-fixture-v1",
            arabicStyle: "مرتل",
            variant: nil,
            arabicVariant: nil
        )
        let chapters = [
            Chapter(id: 1, name: "Al-Fatihah", translatedName: "The Opener", arabicName: "الفاتحة", versesCount: 7, revelationPlace: .MAKKAH),
            Chapter(id: 2, name: "Al-Baqarah", translatedName: "The Cow", arabicName: "البقرة", versesCount: 286, revelationPlace: .MADINAH),
        ]
        let stream: StreamSource = { chapterId, editionId in
            let identity = com.hashem.tilawa.domain.model.RecordingIdentity(
                provider: basit.provider,
                editionId: editionId,
                reciterId: basit.id,
                riwayahId: 1,
                style: "Murattal",
                revision: "local-fixture-v1"
            )
            return SurahResult(
                track: com.hashem.tilawa.domain.model.PlaybackTrack(
                    identity: identity,
                    chapterId: chapterId,
                    trackUrl: wavURL.absoluteString,
                    verses: [],
                    timing: nil,
                    textAvailability: .AUDIO_ONLY
                ),
                failure: nil
            )
        }
        return BundleData(
            riwayah: riwayah,
            chapters: chapters,
            reciters: [basit],
            editions: [edition],
            stream: stream
        )
    }

    private static func createSilentWAV(seconds: Int) -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("tilawa-ui-fixture.wav")
        if FileManager.default.fileExists(atPath: url.path) { return url }
        let sampleRate = 8_000
        let sampleCount = sampleRate * seconds
        let dataSize = sampleCount * 2
        var data = Data(capacity: 44 + dataSize)
        func appendLE32(_ v: UInt32) {
            withUnsafeBytes(of: v.littleEndian) { data.append(contentsOf: $0) }
        }
        func appendLE16(_ v: UInt16) {
            withUnsafeBytes(of: v.littleEndian) { data.append(contentsOf: $0) }
        }
        data.append(contentsOf: "RIFF".utf8)
        appendLE32(UInt32(36 + dataSize))
        data.append(contentsOf: "WAVE".utf8)
        data.append(contentsOf: "fmt ".utf8)
        appendLE32(16)
        appendLE16(1)
        appendLE16(1)
        appendLE32(UInt32(sampleRate))
        appendLE32(UInt32(sampleRate * 2))
        appendLE16(2)
        appendLE16(16)
        data.append(contentsOf: "data".utf8)
        appendLE32(UInt32(dataSize))
        data.append(Data(count: dataSize))
        try? data.write(to: url, options: .atomic)
        return url
    }
}
#endif
