import Foundation
import os
#if canImport(Sentry)
import Sentry
#endif

/// Local logs always; crash reports and release health only when the listener agrees.
/// Without a Sentry DSN (`SentryDSN` in Info.plist or `SENTRY_DSN` env var), Tilawa never asks
/// and hides the Privacy toggle in Settings.
enum Diagnostics {
    static let log = Logger(subsystem: "com.hashem.tilawa", category: "app")
    static let signposter = OSSignposter(logger: log)

    /// Unset until the listener answers the first-launch question.
    static let consentKey = "shareDiagnostics"

    static let dsn: String? = {
        let value = Bundle.main.object(forInfoDictionaryKey: "SentryDSN") as? String
            ?? ProcessInfo.processInfo.environment["SENTRY_DSN"]
        return value?.isEmpty == false ? value : nil
    }()

    static var isAvailable: Bool {
        #if canImport(Sentry)
        return dsn != nil
        #else
        return false
        #endif
    }

    static func apply(sharing: Bool) {
        #if canImport(Sentry)
        if sharing, let dsn, !SentrySDK.isEnabled {
            SentrySDK.start { configure($0, dsn: dsn) }
        } else if !sharing, SentrySDK.isEnabled {
            SentrySDK.close()
        }
        #else
        _ = sharing
        #endif
    }

    #if canImport(Sentry)
    private static func configure(_ options: Options, dsn: String) {
        options.dsn = dsn
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
        options.releaseName = "tilawa-ios@\(version)"
        // Strip locale and block listening/search breadcrumbs or URLs.
        options.beforeSend = { event in
            event.context?["device"]?["locale"] = nil
            return event
        }
        options.sendDefaultPii = false
        options.maxBreadcrumbs = 0
        options.enableCaptureFailedRequests = false
        options.enableNetworkTracking = false
        options.enableFileIOTracing = false
        options.enableCoreDataTracing = false
        options.enableAutoPerformanceTracing = false
        options.enableUncaughtNSExceptionReporting = true
        options.tracesSampleRate = 1
    }
    #endif
}

/// Measures time from asking for a surah to hearing audio; logs milliseconds only (never identity/chapter).
struct FirstAudio {
    private let start = ContinuousClock.now
    private let interval = Diagnostics.signposter.beginInterval("first-audio")
    #if canImport(Sentry)
    private let transaction = SentrySDK.isEnabled
        ? SentrySDK.startTransaction(name: "first-audio", operation: "playback.start")
        : nil
    #endif

    func end() {
        Diagnostics.signposter.endInterval("first-audio", interval)
        let milliseconds = Int((ContinuousClock.now - start) / .milliseconds(1))
        Diagnostics.log.notice("First audio after \(milliseconds, privacy: .public) ms")
        #if canImport(Sentry)
        transaction?.finish()
        #endif
    }
}
