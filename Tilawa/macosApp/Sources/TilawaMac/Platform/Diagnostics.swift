import Foundation
import os
import SentrySwift

/// Local logs always; crash reports and release health only when the listener
/// agrees.
///
/// Read the logs in Console.app or with
/// `log stream --predicate 'subsystem == "com.hashem.tilawa"'`.
/// Sentry needs a DSN: `SentryDSN` in the bundle's Info.plist, else the
/// `SENTRY_DSN` environment variable. Without one Tilawa never asks and shows
/// no setting.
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

    static var isAvailable: Bool { dsn != nil }

    /// Starts or stops Sentry to match the listener's answer.
    static func apply(sharing: Bool) {
        if sharing, let dsn, !SentrySDK.isEnabled {
            SentrySDK.start { configure($0, dsn: dsn) }
        } else if !sharing, SentrySDK.isEnabled {
            SentrySDK.close()
        }
    }

    private static func configure(_ options: Options, dsn: String) {
        options.dsn = dsn
        // Sessions count only under a release; `swift run` has no Info.plist.
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
        options.releaseName = "tilawa-macos@\(version)"
        // Crashes, hangs, sessions and the first-audio timing. Nothing that
        // could carry what someone listens to or where they are: no
        // breadcrumbs, no request URLs, no locale. In 9.x this sees
        // transactions too.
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
}

/// The time from asking for a surah to hearing it: a signpost for Instruments,
/// a log line, and a Sentry transaction when sharing is on. Never which surah.
struct FirstAudio {
    private let start = ContinuousClock.now
    private let interval = Diagnostics.signposter.beginInterval("first-audio")
    private let transaction = SentrySDK.isEnabled
        ? SentrySDK.startTransaction(name: "first-audio", operation: "playback.start")
        : nil

    func end() {
        Diagnostics.signposter.endInterval("first-audio", interval)
        let milliseconds = Int((ContinuousClock.now - start) / .milliseconds(1))
        Diagnostics.log.notice("First audio after \(milliseconds, privacy: .public) ms")
        transaction?.finish()
    }
}
