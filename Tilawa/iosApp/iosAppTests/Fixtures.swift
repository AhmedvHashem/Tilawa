import AVFoundation
import Foundation
import Shared
@testable import Tilawa
import XCTest

enum Fixture {
    static let basit = Reciter(id: 51, name: "Abdul Basit", arabicName: "عبد الباسط", provider: "mp3quran.net")
    static let namesake = Reciter(id: 51, name: "Namesake", arabicName: "سمي", provider: "other.provider")
    static let husary = Reciter(id: 118, name: "Al-Husary", arabicName: "الحصري", provider: "mp3quran.net")

    static func edition(
        _ id: Int32,
        of reciter: Reciter,
        style: String,
        timed: Bool = false,
        surahs: Set<Int32> = Set(1...114)
    ) -> RecitationEdition {
        RecitationEdition(
            id: id,
            reciterId: reciter.id,
            riwayah: Riwayah(id: 1, name: "Ḥafṣ ʿan ʿĀṣim", arabicName: "حفص عن عاصم"),
            style: style,
            serverBaseUrl: "https://example.invalid/\(id)/",
            availableSurahs: surahs,
            hasTiming: timed,
            isFeatured: false,
            provider: reciter.provider,
            revision: "1",
            arabicStyle: style,
            variant: nil,
            arabicVariant: nil
        )
    }

    static func chapter(_ id: Int32) -> Chapter {
        Chapter(id: id, name: "Surah \(id)", translatedName: "Surah \(id)", arabicName: "سورة", versesCount: 7, revelationPlace: .MAKKAH)
    }

    static func item(_ chapterId: Int32) -> QueueItem {
        QueueItem(reciter: basit, edition: edition(53, of: basit, style: "Murattal"), chapter: chapter(chapterId))
    }

    static func key(_ reciter: Reciter) -> CatalogKey {
        CatalogKey(provider: reciter.provider, id: reciter.id)
    }

    static func silenceWAV(in directory: URL, seconds: Double = 30) throws -> URL {
        let url = directory.appendingPathComponent("silence-\(UUID().uuidString).wav")
        let file = try AVAudioFile(
            forWriting: url,
            settings: [
                AVFormatIDKey: kAudioFormatLinearPCM,
                AVSampleRateKey: 8000,
                AVNumberOfChannelsKey: 1,
                AVLinearPCMBitDepthKey: 16,
                AVLinearPCMIsFloatKey: false,
            ]
        )
        let frames = AVAudioFrameCount(8000 * seconds)
        let buffer = try XCTUnwrap(AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: frames))
        buffer.frameLength = frames
        if let channel = buffer.floatChannelData?[0] {
            memset(channel, 0, Int(frames) * MemoryLayout<Float>.size)
        }
        try file.write(from: buffer)
        return url
    }
}
