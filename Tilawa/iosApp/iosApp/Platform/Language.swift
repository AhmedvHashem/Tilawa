import Foundation

/// The interface language, determined at process launch by iOS per-app language settings.
enum Interface {
    /// Quran content names show in Arabic alone, and the layout runs right to left.
    static let isArabic = Bundle.main.preferredLocalizations.first == "ar"

    /// Locale used for numbers and durations so Arabic displays Arabic-Indic digits.
    static let numberLocale: Locale = isArabic ? Locale(identifier: "ar@numbers=arab") : .current

    /// Human-readable name of the currently active language in Settings › Language.
    static var currentLanguageDisplayName: String {
        isArabic ? String(localized: "العربية") : String(localized: "English")
    }
}
