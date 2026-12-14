import Combine
import Foundation
import Sparkle

/// Ed25519-verified in-app updates via Sparkle 2 for direct macOS `.app` builds
/// (both notarized Developer ID releases and ad-hoc preview releases).
///
/// Updates activate only inside a packaged `.app` bundle carrying both an HTTPS
/// `SUFeedURL` and `SUPublicEDKey` in `Info.plist`. Local `swift run` builds
/// and bundles without Sparkle keys stay quiet and hide the update controls.
@MainActor
final class AppUpdater: ObservableObject {
    @Published private(set) var canCheckForUpdates = false
    @Published private(set) var automaticallyChecksForUpdates = false

    private let controller: SPUStandardUpdaterController?
    private var cancellables: Set<AnyCancellable> = []

    var isAvailable: Bool { controller != nil }

    static var isConfigured: Bool {
        guard Bundle.main.bundleURL.pathExtension == "app" else { return false }
        guard let feed = (Bundle.main.object(forInfoDictionaryKey: "SUFeedURL") as? String)?
            .trimmingCharacters(in: .whitespacesAndNewlines),
            !feed.isEmpty,
            let url = URL(string: feed),
            url.scheme == "https"
        else { return false }
        guard let key = (Bundle.main.object(forInfoDictionaryKey: "SUPublicEDKey") as? String)?
            .trimmingCharacters(in: .whitespacesAndNewlines),
            !key.isEmpty
        else { return false }
        return true
    }

    init() {
        guard Self.isConfigured else {
            controller = nil
            return
        }
        let controller = SPUStandardUpdaterController(
            startingUpdater: true,
            updaterDelegate: nil,
            userDriverDelegate: nil
        )
        self.controller = controller
        let updater = controller.updater
        canCheckForUpdates = updater.canCheckForUpdates
        automaticallyChecksForUpdates = updater.automaticallyChecksForUpdates
        updater.publisher(for: \.canCheckForUpdates)
            .receive(on: RunLoop.main)
            .sink { [weak self] value in self?.canCheckForUpdates = value }
            .store(in: &cancellables)
        updater.publisher(for: \.automaticallyChecksForUpdates)
            .receive(on: RunLoop.main)
            .sink { [weak self] value in self?.automaticallyChecksForUpdates = value }
            .store(in: &cancellables)
    }

    func setAutomaticallyChecksForUpdates(_ enabled: Bool) {
        controller?.updater.automaticallyChecksForUpdates = enabled
        automaticallyChecksForUpdates = enabled
    }

    func checkForUpdates() {
        controller?.checkForUpdates(nil)
    }
}
