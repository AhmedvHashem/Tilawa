import Shared
@testable import TilawaMac

/// Catalog values built in Swift, so tests never reach the network.
enum Fixture {
    static let basit = Reciter(id: 51, name: "Abdul Basit", arabicName: "عبد الباسط", provider: "mp3quran.net")
    /// Another provider's reciter with the same numeric id.
    static let namesake = Reciter(id: 51, name: "Namesake", arabicName: "سمي", provider: "other.provider")
    static let husary = Reciter(id: 118, name: "Al-Husary", arabicName: "الحصري", provider: "mp3quran.net")

    static func edition(_ id: Int32, of reciter: Reciter, style: String, timed: Bool = false, surahs: Set<Int32> = Set(1...114)) -> RecitationEdition {
        RecitationEdition(
            id: id, reciterId: reciter.id,
            riwayah: Riwayah(id: 1, name: "Ḥafṣ ʿan ʿĀṣim", arabicName: "حفص عن عاصم"),
            style: style, serverBaseUrl: "https://example.invalid/\(id)/",
            availableSurahs: surahs, hasTiming: timed, isFeatured: false,
            provider: reciter.provider, revision: "1", arabicStyle: style, variant: nil, arabicVariant: nil
        )
    }

    static func chapter(_ id: Int32) -> Chapter {
        Chapter(id: id, name: "Surah \(id)", translatedName: "Surah \(id)", arabicName: "سورة", versesCount: 7, revelationPlace: .MAKKAH)
    }

    /// A surah of Abdul Basit's untimed Murattal, ready to queue.
    static func item(_ chapterId: Int32) -> QueueItem {
        QueueItem(reciter: basit, edition: edition(53, of: basit, style: "Murattal"), chapter: chapter(chapterId))
    }

    static func key(_ reciter: Reciter) -> CatalogKey {
        CatalogKey(provider: reciter.provider, id: reciter.id)
    }
}
