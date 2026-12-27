import Combine
import Foundation

enum PlaybackState: Equatable {
    case idle
    case preparing
    case buffering
    case playing
    case paused
    case ended
    case failed(String)
}

struct PlaybackMetadata {
    let chapterId: Int32
    let title: String
    let artist: String
    let album: String
}

/// The playback position ticking 5 times a second and the current āyah at it.
/// Kept separate from `PlaybackController` so only views displaying time/progress re-render at 5 Hz.
@MainActor
final class PlaybackClock: ObservableObject {
    @Published var elapsed: Double = 0 { didSet { tickedAt = Date() } }
    @Published var ayah: Int32?
    /// The āyah whose recitation started last, for the reader. It lasts through the silence after an āyah.
    @Published var recited: Int32?
    private var tickedAt = Date()

    func position(at date: Date, playing: Bool) -> Double {
        playing ? elapsed + min(max(date.timeIntervalSince(tickedAt), 0), 0.25) : elapsed
    }
}
