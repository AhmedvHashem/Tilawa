import SwiftUI
import UIKit

/// Settings › Appearance › Appearance.
enum AppearanceChoice: String, CaseIterable {
    case system, light, dark

    static let key = "appearance"

    var title: LocalizedStringKey {
        switch self {
        case .system: "Automatic"
        case .light: "Light"
        case .dark: "Dark"
        }
    }

    var preferredColorScheme: ColorScheme? {
        switch self {
        case .system: nil
        case .light: .light
        case .dark: .dark
        }
    }
}

/// Settings › Appearance › Accent color.
enum AccentChoice: String, CaseIterable {
    case system, green, gold

    static let key = "accent"

    var title: LocalizedStringKey {
        switch self {
        case .system: "System"
        case .green: "Green"
        case .gold: "Gold"
        }
    }

    var accessibilityName: String {
        switch self {
        case .system: String(localized: "System")
        case .green: String(localized: "Green")
        case .gold: String(localized: "Gold")
        }
    }

    // Constructed once as static values so SwiftUI environment equality stays stable.
    private static let systemColor = Color(light: 0x007AFF, dark: 0x0A84FF)
    private static let greenColor = Color(light: 0x1B7A5A, dark: 0x3FBF8F)
    private static let goldColor = Color(light: 0x97762B, dark: 0xD8B463)

    private static let onSystemColor = Color(light: 0xFFFFFF, dark: 0xFFFFFF)
    private static let onGreenColor = Color(light: 0xFFFFFF, dark: 0x062117)
    private static let onGoldColor = Color(light: 0xFFFFFF, dark: 0x211705)

    private static let darkObsidianAccentColor = Color(light: 0x3FBF8F, dark: 0x3FBF8F)
    private static let darkGoldStageAccentColor = Color(light: 0xD8B463, dark: 0xD8B463)
    private static let darkSystemStageAccentColor = Color(light: 0x0A84FF, dark: 0x0A84FF)

    private static let onDarkStageSystemColor = Color(hex: 0xFFFFFF)
    private static let onDarkStageGreenColor = Color(hex: 0x062117)
    private static let onDarkStageGoldColor = Color(hex: 0x211705)

    var color: Color {
        switch self {
        case .system: Self.systemColor
        case .green: Self.greenColor
        case .gold: Self.goldColor
        }
    }

    /// High-contrast foreground rendered on top of `color` fills (matching `design/tokens.json`).
    var onColor: Color {
        switch self {
        case .system: Self.onSystemColor
        case .green: Self.onGreenColor
        case .gold: Self.onGoldColor
        }
    }

    /// Accent suitable on the permanently dark Now Playing / Reciter Detail obsidian stage.
    var darkStageColor: Color {
        switch self {
        case .system: Self.darkSystemStageAccentColor
        case .green: Self.darkObsidianAccentColor
        case .gold: Self.darkGoldStageAccentColor
        }
    }

    /// High-contrast foreground rendered on top of `darkStageColor` fills.
    var onDarkStageColor: Color {
        switch self {
        case .system: Self.onDarkStageSystemColor
        case .green: Self.onDarkStageGreenColor
        case .gold: Self.onDarkStageGoldColor
        }
    }

    static var current: AccentChoice {
        AccentChoice(rawValue: UserDefaults.standard.string(forKey: key) ?? "") ?? .system
    }

    /// Vibrant sRGB accent components used to tint the obsidian radial glow on Lock Screen / Control Center artwork.
    func artworkAccentRGB() -> (r: CGFloat, g: CGFloat, b: CGFloat, hex: String) {
        switch self {
        case .green:
            return (0x3F / 255.0, 0xBF / 255.0, 0x8F / 255.0, "3FBF8F")
        case .gold:
            return (0xD8 / 255.0, 0xB4 / 255.0, 0x63 / 255.0, "D8B463")
        case .system:
            return (0x0A / 255.0, 0x84 / 255.0, 0xFF / 255.0, "0A84FF")
        }
    }
}

private struct TilawaAccentKey: EnvironmentKey {
    static var defaultValue: Color { AccentChoice.system.color }
}

private struct TilawaAccentChoiceKey: EnvironmentKey {
    static var defaultValue: AccentChoice { .system }
}

extension EnvironmentValues {
    var tilawaAccent: Color {
        get { self[TilawaAccentKey.self] }
        set { self[TilawaAccentKey.self] = newValue }
    }

    var tilawaAccentChoice: AccentChoice {
        get { self[TilawaAccentChoiceKey.self] }
        set { self[TilawaAccentChoiceKey.self] = newValue }
    }
}
