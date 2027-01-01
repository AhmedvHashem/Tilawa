import Foundation
import SwiftUI

@main
struct TilawaApp: App {
    @UIApplicationDelegateAdaptor(TilawaAppDelegate.self) private var appDelegate
    @State private var dependencies: AppDependencies
    @StateObject private var router = AppRouter()
    private let appStorageDefaults: UserDefaults

    init() {
        #if DEBUG
        let isolationID = ProcessInfo.processInfo.environment["TILAWA_TEST_ISOLATION_ID"]?
            .trimmingCharacters(in: .whitespacesAndNewlines)
        if let isolationID, !isolationID.isEmpty {
            let isolatedDir = FileManager.default.temporaryDirectory
                .appendingPathComponent("tilawa-ui-test-\(isolationID)", isDirectory: true)
            try? FileManager.default.createDirectory(at: isolatedDir, withIntermediateDirectories: true)
            setenv("TILAWA_STATE_DIR", isolatedDir.path, 1)
            let suiteName = "com.hashem.Tilawa.uitest.\(isolationID)"
            appStorageDefaults = UserDefaults(suiteName: suiteName) ?? .standard
            Downloads.defaults = appStorageDefaults
        } else {
            appStorageDefaults = .standard
            Self.prepareStorageDirectory()
        }
        #else
        appStorageDefaults = .standard
        Self.prepareStorageDirectory()
        #endif

        Diagnostics.apply(sharing: appStorageDefaults.bool(forKey: Diagnostics.consentKey))
        LibraryWriteQueue.install()
        _dependencies = State(initialValue: AppDependencies())
    }

    var body: some Scene {
        WindowGroup {
            RootView(dependencies: dependencies, router: router)
                .defaultAppStorage(appStorageDefaults)
        }
    }

    /// Ensures `Application Support/Tilawa` exists and is excluded from iCloud Backup
    /// so local listening history, queue, and collections stay on-device only.
    static func prepareStorageDirectory() {
        guard var directory = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first?
            .appendingPathComponent("Tilawa", isDirectory: true) else { return }
        do {
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
            var values = URLResourceValues()
            values.isExcludedFromBackup = true
            try directory.setResourceValues(values)
        } catch {
            let err = error as NSError
            Diagnostics.log.error("Failed to prepare storage directory: \(err.domain, privacy: .public) \(err.code, privacy: .public)")
        }
    }
}
