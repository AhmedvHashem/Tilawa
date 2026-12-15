import Foundation
import Shared

extension Double {
    /// `0:22`, `2:12:40`, or `--:--` while an item is still loading.
    var clockTime: String {
        guard isFinite, self >= 0 else { return "--:--" }
        let total = Int(self)
        let formatted: String = total >= 3600
            ? String(format: "%d:%02d:%02d", locale: Interface.numberLocale, total / 3600, total / 60 % 60, total % 60)
            : String(format: "%d:%02d", locale: Interface.numberLocale, total / 60, total % 60)
        return Interface.isArabic ? formatted.arabicIndicDigits : formatted
    }
}

extension Int {
    var localizedString: String {
        let base = formatted(.number.locale(Interface.numberLocale))
        return Interface.isArabic ? base.arabicIndicDigits : base
    }
}

extension Int32 {
    var localizedString: String {
        Int(self).localizedString
    }
}

extension String {
    /// Written in Arabic script, so rendered RTL and without secondary Arabic duplication.
    var isArabic: Bool {
        unicodeScalars.first.map { (0x0600...0x06FF).contains($0.value) } ?? false
    }

    /// Replaces ASCII digits with Arabic-Indic digits for RTL Arabic UI consistency.
    var arabicIndicDigits: String {
        String(String.UnicodeScalarView(unicodeScalars.map { scalar in
            guard (0x30...0x39).contains(scalar.value) else { return scalar }
            return Unicode.Scalar(scalar.value - 0x30 + 0x0660) ?? scalar
        }))
    }

    /// Converts ASCII digits to Arabic-Indic digits when the interface is Arabic.
    var localizedDigits: String {
        Interface.isArabic ? arabicIndicDigits : self
    }
}

extension Reciter {
    /// The family name for compact spots: e.g. "Al-Husary" or "الحصري".
    var shortName: String {
        if Interface.isArabic {
            return arabicName.split(separator: " ").last.map(String.init) ?? arabicName
        }
        let words = name.split(separator: " ")
        guard words.count > 1 else { return name }
        let keep = ["Al", "Abdul", "El"].contains(String(words[words.count - 2])) ? 2 : 1
        return keep < words.count ? words.suffix(keep).joined(separator: " ") : name
    }
}

extension ListeningSession {
    /// "12:40 / 1:58:20" isolated left-to-right so Arabic RTL never reverses elapsed/duration order.
    var positionLabel: String {
        let elapsed = Double(positionMs) / 1000
        let duration = Double(durationMs) / 1000
        return "\u{2066}\(elapsed.clockTime) / \(duration.clockTime)\u{2069}"
    }
}

extension Date {
    init(milliseconds: Int64) {
        self.init(timeIntervalSince1970: Double(milliseconds) / 1000)
    }
}

enum HistoryTimeFormatting {
    private static let monthYearFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Interface.numberLocale
        formatter.setLocalizedDateFormatFromTemplate("MMMMy")
        return formatter
    }()

    private static let shortTimeFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Interface.numberLocale
        formatter.dateStyle = .none
        formatter.timeStyle = .short
        return formatter
    }()

    private static let weekdayFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Interface.numberLocale
        formatter.setLocalizedDateFormatFromTemplate("EEE")
        return formatter
    }()

    private static let monthDayFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Interface.numberLocale
        formatter.setLocalizedDateFormatFromTemplate("MMMd")
        return formatter
    }()

    private static let updatedFormatter: RelativeDateTimeFormatter = {
        let formatter = RelativeDateTimeFormatter()
        formatter.locale = Interface.numberLocale
        formatter.dateTimeStyle = .named
        return formatter
    }()

    static func dayGroupTitle(for date: Date, now: Date = Date(), calendar: Calendar = .current) -> String {
        if calendar.isDateInToday(date) { return String(localized: "Today") }
        if calendar.isDateInYesterday(date) { return String(localized: "Yesterday") }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 {
            return String(localized: "Earlier this week")
        }
        return monthYearFormatter.string(from: date).localizedDigits
    }

    static func timeLabel(for date: Date, now: Date = Date(), calendar: Calendar = .current) -> String {
        let oneMinuteAgo = now.addingTimeInterval(-60)
        let oneHourAgo = now.addingTimeInterval(-3600)
        if date > oneMinuteAgo { return String(localized: "Just now") }
        if date > oneHourAgo {
            let minutes = max(1, Int(now.timeIntervalSince(date) / 60))
            return String(localized: "\(minutes) min ago").localizedDigits
        }
        if calendar.isDateInToday(date) || calendar.isDateInYesterday(date) {
            return shortTimeFormatter.string(from: date).localizedDigits
        }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 {
            return weekdayFormatter.string(from: date)
        }
        return monthDayFormatter.string(from: date).localizedDigits
    }

    static func addedLabel(milliseconds: Int64, now: Date = Date(), calendar: Calendar = .current) -> String {
        let date = Date(milliseconds: milliseconds)
        if calendar.isDateInToday(date) { return String(localized: "Today") }
        if calendar.isDateInYesterday(date) { return String(localized: "Yesterday") }
        if let days = calendar.dateComponents([.day], from: date, to: now).day, days < 7 {
            return String(localized: "\(days) days ago").localizedDigits
        }
        return monthDayFormatter.string(from: date).localizedDigits
    }

    static func updatedLabel(milliseconds: Int64, now: Date = Date()) -> String {
        let relative = updatedFormatter.localizedString(for: Date(milliseconds: milliseconds), relativeTo: now)
        return String(localized: "updated \(relative)").localizedDigits
    }
}
