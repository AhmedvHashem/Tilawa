import SentrySwift
@testable import Tilawa
import XCTest

final class DiagnosticsTests: XCTestCase {
    func testDiagnosticsRemainsUnavailableWithoutConfiguredDsn() {
        XCTAssertFalse(Diagnostics.isAvailable)
        XCTAssertFalse(SentrySDK.isEnabled)
    }

    func testConfigureEnforcesPrivacyConstraints() {
        let options = Options()
        Diagnostics.configure(options, dsn: "https://public@example.ingest.sentry.io/1")

        XCTAssertEqual(options.dsn, "https://public@example.ingest.sentry.io/1")
        XCTAssertTrue(options.releaseName?.hasPrefix("tilawa-ios@") == true)
        XCTAssertFalse(options.sendDefaultPii)
        XCTAssertEqual(options.maxBreadcrumbs, 0)
        XCTAssertFalse(options.enableAutoBreadcrumbTracking)
        XCTAssertFalse(options.enableCaptureFailedRequests)
        XCTAssertFalse(options.enableNetworkTracking)
        XCTAssertFalse(options.enableFileIOTracing)
        XCTAssertFalse(options.enableCoreDataTracing)
        XCTAssertFalse(options.enableUIViewControllerTracing)
        XCTAssertFalse(options.enableUserInteractionTracing)
        XCTAssertFalse(options.enableAutoPerformanceTracing)
        XCTAssertTrue(options.enableAppHangTracking)
        XCTAssertEqual(options.tracesSampleRate, 1)
        XCTAssertNil(options.beforeBreadcrumb?(Breadcrumb()))
        XCTAssertNotNil(options.beforeSend)
    }

    func testBeforeSendScrubsLocaleTimezoneDeviceNameHostRequestBreadcrumbsAndUser() {
        let options = Options()
        Diagnostics.configure(options, dsn: "https://public@example.ingest.sentry.io/1")

        let event = Event()
        event.exceptions = [Exception(value: "Failed to play /001.mp3", type: "PlaybackError")]
        event.serverName = "iphone-host"
        let request = SentryRequest()
        request.url = "https://mp3quran.net/surah/001.mp3"
        event.request = request
        let crumb = Breadcrumb()
        crumb.message = "Opened Al-Fatihah"
        event.breadcrumbs = [crumb]
        let user = User()
        user.ipAddress = "1.2.3.4"
        event.user = user
        event.context = [
            "device": [
                "name": "Hashem's iPhone",
                "locale": "ar_EG",
                "timezone": "Africa/Cairo",
                "model": "iPhone14,3",
            ]
        ]

        let scrubbed = options.beforeSend?(event)
        XCTAssertNotNil(scrubbed)
        XCTAssertEqual(scrubbed?.exceptions?.first?.type, "PlaybackError")
        XCTAssertNil(scrubbed?.exceptions?.first?.value)
        XCTAssertNil(scrubbed?.serverName)
        XCTAssertNil(scrubbed?.request)
        XCTAssertNil(scrubbed?.breadcrumbs)
        XCTAssertNil(scrubbed?.user)
        XCTAssertNil(scrubbed?.context?["device"]?["name"])
        XCTAssertNil(scrubbed?.context?["device"]?["locale"])
        XCTAssertNil(scrubbed?.context?["device"]?["timezone"])
        XCTAssertEqual(scrubbed?.context?["device"]?["model"] as? String, "iPhone14,3")
    }
}
