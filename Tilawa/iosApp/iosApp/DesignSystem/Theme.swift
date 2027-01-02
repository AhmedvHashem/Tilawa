import SwiftUI
import UIKit

/// Tokens matching `design/ios/` and the illuminated muṣḥaf palette shared across Tilawa platforms.
enum Theme {
    static let background = Color(uiColor: .systemGroupedBackground)
    static let content = Color(light: 0xFFFFFF, dark: 0x1C1C1E)
    static let card = Color(uiColor: .secondarySystemGroupedBackground)
    static let sheetCard = Color(uiColor: .tertiarySystemGroupedBackground)
    /// The system's secondary label, darker in light mode: on a grouped background it is 3.3:1, and small text needs 4.5:1.
    static let labelSecondary = Color(uiColor: UIColor { traits in
        traits.userInterfaceStyle == .dark || traits.accessibilityContrast == .high
            ? .secondaryLabel : UIColor(red: 60 / 255, green: 60 / 255, blue: 67 / 255, alpha: 0.75)
    })
    static let labelTertiary = Color(uiColor: .tertiaryLabel)
    static let hairline = Color(uiColor: .separator)
    static let segment = Color(
        light: UIColor(red: 118 / 255, green: 118 / 255, blue: 128 / 255, alpha: 0.12),
        dark: UIColor(red: 118 / 255, green: 118 / 255, blue: 128 / 255, alpha: 0.24)
    )
    static let danger = Color(light: 0xFF3B30, dark: 0xFF453A)

    static let mushafSurface = Color(light: 0xFDFBF7, dark: 0x17140F)
    static let ornamentSurface = Color(light: 0xFBF6EC, dark: 0x211B12)
    static let ornamentBorder = Color(light: 0xB08A3E, dark: 0xC9A45C)
    static let ornamentTitle = Color(light: 0x6B5220, dark: 0xE2C88E)

    // Illuminated muṣḥaf artwork + dark stage palette.
    static let artworkObsidian = Color(hex: 0x121214)
    static let stageTop = Color(hex: 0x121315)
    static let stageBottom = Color(hex: 0x070708)
    static let stageSecondaryLabel = Color.white.opacity(0.62)
    static let goldLeafTop = Color(hex: 0xF0DEAE)
    static let goldLeafInk = Color(hex: 0xE2C88E)
    static let goldLeafBottom = Color(hex: 0xC9A45C)
    static let goldLeafGradient = LinearGradient(
        colors: [goldLeafTop, goldLeafBottom],
        startPoint: .top,
        endPoint: .bottom
    )

    static let reciterArtworkFont = "TilawaRuqaaInk-Regular"
    static let surahNameFont = "surah-name-v4"
    /// The King Fahd Complex font (`uthmanic_hafs_v20.ttf`). The bundled Quran text is encoded for this exact font.
    private static let quranTextFont = "kfgqpchafsuthmanicscript-Reg"

    /// The Quran text's own font, at a fixed size the reader controls.
    static func quranText(_ size: CGFloat) -> Font {
        // Any other font draws this text with wrong marks and no āyah markers, so a missing font must not pass unseen.
        assert(UIFont(name: quranTextFont, size: size) != nil, "The Quran font did not load")
        return .custom(quranTextFont, fixedSize: size)
    }

    static func arabic(_ size: CGFloat, relativeTo style: Font.TextStyle = .body) -> Font {
        if UIFont(name: "Amiri Quran", size: size) != nil {
            return .custom("Amiri Quran", size: size, relativeTo: style)
        }
        return .system(style)
    }
}

extension Color {
    init(hex: UInt32, alpha: Double = 1) {
        self.init(
            .sRGB,
            red: Double((hex >> 16) & 0xFF) / 255,
            green: Double((hex >> 8) & 0xFF) / 255,
            blue: Double(hex & 0xFF) / 255,
            opacity: alpha
        )
    }

    init(light: UIColor, dark: UIColor) {
        self.init(uiColor: UIColor { traits in
            traits.userInterfaceStyle == .dark ? dark : light
        })
    }

    init(light: UInt32, dark: UInt32) {
        self.init(light: UIColor(hex: light), dark: UIColor(hex: dark))
    }
}

extension UIColor {
    convenience init(hex: UInt32, alpha: CGFloat = 1) {
        self.init(
            red: CGFloat((hex >> 16) & 0xFF) / 255,
            green: CGFloat((hex >> 8) & 0xFF) / 255,
            blue: CGFloat(hex & 0xFF) / 255,
            alpha: alpha
        )
    }
}

extension View {
    func arabic(_ size: CGFloat, relativeTo style: Font.TextStyle = .body) -> some View {
        font(Theme.arabic(size, relativeTo: style))
    }

    func tilawaCard(radius: CGFloat = 16) -> some View {
        background(Theme.card, in: RoundedRectangle(cornerRadius: radius, style: .continuous))
            .clipShape(RoundedRectangle(cornerRadius: radius, style: .continuous))
    }
}

/// Shared Option 3 artwork backdrop: dark obsidian base with an accent-tinted radial glow.
struct ArtworkBackdrop: View {
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let centerOpacity: Double = colorScheme == .dark ? 0.16 : 0.22
        Canvas { context, size in
            let rect = CGRect(origin: .zero, size: size)
            context.fill(Path(rect), with: .color(Theme.artworkObsidian))
            let gradient = Gradient(colors: [accent.opacity(centerOpacity), accent.opacity(0.03)])
            let center = CGPoint(x: size.width / 2, y: size.height / 2)
            context.fill(
                Path(rect),
                with: .radialGradient(
                    gradient,
                    center: center,
                    startRadius: 0,
                    endRadius: max(size.width, size.height) * 0.72
                )
            )
        }
    }
}

/// Full-screen obsidian stage background used by Reciter Detail and Now Playing across Light and Dark modes.
struct NowPlayingStageBackground: View {
    static let centerGlow = UnitPoint(x: 0.5, y: 0.24)
    /// Where the accent's glow sits: behind the calligraphy.
    var glow = centerGlow
    @Environment(\.tilawaAccentChoice) private var accentChoice

    var body: some View {
        let stageAccent = accentChoice.darkStageColor
        ZStack {
            LinearGradient(
                colors: [Theme.stageTop, Theme.stageBottom],
                startPoint: .top,
                endPoint: .bottom
            )
            RadialGradient(
                colors: [stageAccent.opacity(0.30), .clear],
                center: glow,
                startRadius: 0,
                endRadius: 340
            )
        }
        .ignoresSafeArea()
    }
}

/// Calligraphic reciter artwork set in Tilawa Ruqaa Ink with gold-leaf ink over the obsidian glow backdrop.
struct ReciterTile: View {
    let artworkName: String
    var size: CGFloat? = nil
    var fontSize: CGFloat = 54
    var radius: CGFloat = 0

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let compact = (size ?? 168) < 96
        let wraps = !compact && artworkName.count > 12 && artworkName.contains(" ")
        let effectiveSize = wraps ? fontSize * 0.72 : fontSize
        let horizontalPadding = compact ? 5 : max(14, fontSize * 0.30)

        ZStack {
            ArtworkBackdrop()
            Text(artworkName)
                .font(.custom(Theme.reciterArtworkFont, size: effectiveSize))
                .foregroundStyle(Theme.goldLeafInk)
                .multilineTextAlignment(.center)
                .lineSpacing(wraps ? -effectiveSize * 0.42 : 0)
                .lineLimit(wraps ? 2 : 1)
                .minimumScaleFactor(0.28)
                .allowsTightening(false)
                .padding(.horizontal, horizontalPadding)
                .offset(y: -effectiveSize * 0.11)
                .environment(\.layoutDirection, artworkName.isArabic ? .rightToLeft : .leftToRight)
        }
        .frame(width: size, height: size)
        .clipShape(RoundedRectangle(cornerRadius: radius, style: .continuous))
        .overlay {
            if radius > 0 {
                RoundedRectangle(cornerRadius: radius, style: .continuous)
                    .strokeBorder(
                        accent.opacity(contrast == .increased ? 0.7 : 0.28),
                        lineWidth: contrast == .increased ? 1 : 0.5
                    )
            } else if contrast == .increased {
                Rectangle().strokeBorder(accent.opacity(0.6), lineWidth: 1)
            }
        }
        .accessibilityHidden(true)
    }
}
