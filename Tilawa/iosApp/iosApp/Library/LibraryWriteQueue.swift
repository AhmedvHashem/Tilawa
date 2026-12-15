import Foundation
import UIKit

/// Serializes all `QuranLibrary` mutations and disk writes on a utility queue so
/// playback saves and collection edits never block the main thread or race.
enum LibraryWriteQueue {
    private static let queue = DispatchQueue(label: "com.hashem.tilawa.library-write", qos: .utility)

    private static let lifecycleObservers: [NSObjectProtocol] = {
        let center = NotificationCenter.default
        let termObserver = center.addObserver(
            forName: UIApplication.willTerminateNotification,
            object: nil,
            queue: .main
        ) { _ in
            flush()
        }
        return [termObserver]
    }()

    static func install() {
        _ = lifecycleObservers
    }

    static func async(_ work: @escaping () -> Void) {
        install()
        queue.async(execute: work)
    }

    static func sync<T>(_ work: () -> T) -> T {
        install()
        return queue.sync(execute: work)
    }

    static func flush() {
        queue.sync {}
    }
}
