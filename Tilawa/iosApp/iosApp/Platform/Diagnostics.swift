import Foundation
import os
import SentrySwift

/// Local logs always; crash reports, release health sessions, and `first-audio` timing only
/// when the listener agrees. Without a Sentry DSN (`SentryDSN` in Info.plist or `SENTRY_DSN_IOS`
/// env var), Tilawa never asks and hides the Privacy toggle in Settings.
enum Diagnostics {
    static let log = Logger(subsystem: "com.hashem.tilawa", category: "app")
    static let signposter = OSSignposter(logger: log)

    /// Unset until the listener answers the first-launch question.
    static let consentKey = "shareDiagnostics"

    static let dsn: String? = {
        if let plist = (Bundle.main.object(forInfoDictionaryKey: "SentryDSN") as? String)?
            .trimmingCharacters(in: .whitespacesAndNewlines),
           !plist.isEmpty {
            return plist
        }
        if let env = ProcessInfo.processInfo.environment["SENTRY_DSN_IOS"]?
            .trimmingCharacters(in: .whitespacesAndNewlines),
           !env.isEmpty {
            return env
        }
        return nil
    }()

    static var isAvailable: Bool { dsn != nil }

    static func apply(sharing: Bool) {
        if sharing, let dsn, !SentrySDK.isEnabled {
            SentrySDK.start { configure($0, dsn: dsn) }
        } else if !sharing, SentrySDK.isEnabled {
            SentrySDK.close()
        }
    }

    static func configure(_ options: Options, dsn: String) {
        options.dsn = dsn
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
        options.releaseName = "tilawa-ios@\(version)"
        // Crashes, app hangs, release sessions, and first-audio timing only.
        // Never send breadcrumbs, request URLs, locale, time zone, device/host names, or listening state.
        options.beforeSend = { event in
            scrubEvent(event)
        }
        options.beforeBreadcrumb = { _ in nil }
        options.sendDefaultPii = false
        options.maxBreadcrumbs = 0
        options.enableAutoBreadcrumbTracking = false
        options.enableCaptureFailedRequests = false
        options.enableNetworkTracking = false
        options.enableFileIOTracing = false
        options.enableCoreDataTracing = false
        options.enableUIViewControllerTracing = false
        options.enableUserInteractionTracing = false
        options.enableAutoPerformanceTracing = false
        options.enableAppHangTracking = true
        options.tracesSampleRate = 1
    }

    static func scrubEvent(_ event: Event) -> Event {
        // Provider errors can embed the full recording URL in their message.
        event.message = nil
        event.exceptions?.forEach { $0.value = nil }
        event.serverName = nil
        event.request = nil
        event.breadcrumbs = nil
        event.user = nil
        if var device = event.context?["device"] {
            device["locale"] = nil
            device["timezone"] = nil
            device["name"] = nil
            event.context?["device"] = device
        }
        return event
    }
}

/// Measures time from asking for a surah to hearing audio; logs milliseconds only (never identity/chapter).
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
