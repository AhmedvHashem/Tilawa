import Foundation
import Shared
@testable import Tilawa
import UIKit
import XCTest

final class LocalizationTests: XCTestCase {
    func testCriticalArabicLocalizationsExistInAppBundle() throws {
        let arPath = try XCTUnwrap(Bundle.main.path(forResource: "ar", ofType: "lproj"), "Arabic localization bundle missing")
        let arBundle = try XCTUnwrap(Bundle(path: arPath))

        let requiredKeys = [
            "Couldn’t reach the catalog",
            "Choose Play Next or Add to Queue from any surah’s ⋯ menu.",
            "Tilawa",
            "Play available surahs",
            "Crash reports, release sessions, and time to first audio, with app and iOS versions and your device’s model. Never what you listen to or search for.",
            "Tilawa can send crash reports, release sessions, and time to first audio, with app and iOS versions and your device’s model, so problems get fixed. They never include what you listen to or search for. You can change this in Settings.",
        ]

        for key in requiredKeys {
            let localized = arBundle.localizedString(forKey: key, value: "__MISSING__", table: nil)
            XCTAssertNotEqual(localized, "__MISSING__", "Missing Arabic localization for key: \(key)")
            XCTAssertNotEqual(localized, key, "Arabic localization fell back to English for key: \(key)")
        }
    }

    func testHistoryProgressPairUsesLeftToRightIsolation() {
        let session = com.hashem.tilawa.domain.model.ListeningSession(
            recording: Fixture.item(1).recording,
            positionMs: 12_000,
            durationMs: 60_000,
            ayah: nil,
            heardFraction: 0.2,
            lastPlayedAtMs: 100
        )
        let formatted = session.positionLabel
        XCTAssertTrue(formatted.hasPrefix("\u{2066}"), "Expected Unicode LRI prefix on history progress pair")
        XCTAssertTrue(formatted.hasSuffix("\u{2069}"), "Expected Unicode PDI suffix on history progress pair")
    }

    func testDiagnosticsUnavailableWithoutSentrySDK() {
        #if !canImport(SentrySwift)
        XCTAssertFalse(Diagnostics.isAvailable, "Diagnostics must stay disabled when Sentry SDK is not linked")
        #endif
    }

    func testDarkStageAccentForegroundPassesWCAGAA() {
        for choice in [AccentChoice.green, AccentChoice.gold] {
            let bg = UIColor(choice.darkStageColor).resolvedColor(with: UITraitCollection(userInterfaceStyle: .dark))
            let fg = UIColor(choice.onDarkStageColor).resolvedColor(with: UITraitCollection(userInterfaceStyle: .dark))
            let ratio = Self.contrastRatio(fg, bg)
            XCTAssertGreaterThanOrEqual(ratio, 4.5, "Dark stage foreground contrast for \(choice) was \(ratio):1 (< 4.5:1)")
        }
    }

    private static func contrastRatio(_ c1: UIColor, _ c2: UIColor) -> Double {
        let l1 = relativeLuminance(c1)
        let l2 = relativeLuminance(c2)
        return (max(l1, l2) + 0.05) / (min(l1, l2) + 0.05)
    }

    private static func relativeLuminance(_ color: UIColor) -> Double {
        var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
        color.getRed(&r, green: &g, blue: &b, alpha: &a)
        func linearize(_ c: CGFloat) -> Double {
            let v = Double(c)
            return v <= 0.03928 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * linearize(r) + 0.7152 * linearize(g) + 0.0722 * linearize(b)
    }
}
