import AppKit
import SwiftUI

/// The interface language, fixed for the life of the process.
enum Interface {
    /// Quran content names show in Arabic alone, and the layout runs right to left.
    static let isArabic = Bundle.main.preferredLocalizations.first == "ar"
}

/// Settings › General › Language. It is the app's own language list, which
/// System Settings › Language & Region › Applications sets as well. AppKit
/// reads it once, at launch, so a change applies when Tilawa next opens.
enum LanguageChoice: String, CaseIterable {
    case system, english = "en", arabic = "ar"

    private static let languagesKey = "AppleLanguages"
    private static var domain: String { Bundle.main.bundleIdentifier ?? ProcessInfo.processInfo.processName }

    static var saved: LanguageChoice {
        let languages = UserDefaults.standard.persistentDomain(forName: domain)?[languagesKey] as? [String]
        return languages?.first.flatMap { LanguageChoice(rawValue: String($0.prefix(2))) } ?? .system
    }

    /// The choice this process runs in. Settings may hold a newer one.
    static let launched = saved

    /// Each language is named in its own language.
    var title: String {
        switch self {
        case .system: String(localized: "System")
        case .english: "English"
        case .arabic: "العربية"
        }
    }

    func save() {
        if self == .system {
            UserDefaults.standard.removeObject(forKey: Self.languagesKey)
        } else {
            UserDefaults.standard.set([rawValue], forKey: Self.languagesKey)
        }
    }

    /// Run before AppKit and Foundation first read the language. In Arabic,
    /// AppKit lays the window out right to left only when `AppleTextDirection`
    /// is on, and numbers use Arabic-Indic digits whatever the region's default.
    /// Both go in the app's own defaults, recomputed every launch.
    static func applyAtLaunch() {
        _ = launched
        let defaults = UserDefaults.standard
        guard Bundle.preferredLocalizations(from: ["en", "ar"], forPreferences: Locale.preferredLanguages).first == "ar" else {
            defaults.removeObject(forKey: "AppleTextDirection")
            defaults.removeObject(forKey: "AppleLocale")
            return
        }
        let region = CFPreferencesCopyValue(
            "AppleLocale" as CFString, kCFPreferencesAnyApplication, kCFPreferencesCurrentUser, kCFPreferencesAnyHost
        ) as? String
        var locale = Locale.Components(identifier: region ?? "ar")
        locale.languageComponents.languageCode = "ar"
        locale.numberingSystem = "arab"
        defaults.set(true, forKey: "AppleTextDirection")
        defaults.set(Locale(components: locale).identifier, forKey: "AppleLocale")
    }

    /// Opens a new copy of the app and quits this one.
    @MainActor
    static func relaunch() {
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.createsNewApplicationInstance = true
        NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: configuration) { _, _ in
            DispatchQueue.main.async { NSApp.terminate(nil) }
        }
    }
}

@main
enum Launch {
    static func main() {
        LanguageChoice.applyAtLaunch()
        TilawaMacApp.main()
    }
}
