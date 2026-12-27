import AppKit
import Shared
import SwiftUI

/// Tokens from the Claude Design canvas "Tilawa Desktop App - Design": the
/// palette in PRODUCT.md and the dark values from the canvas's Appearance tweak.
enum Theme {
    // Light and dark values from the design's Appearance tweak.
    static let content = Color(light: 0xFFFFFF, dark: 0x141416)
    static let card = Color(light: 0xFFFFFF, dark: 0x232326)
    static let labelSecondary = Color(light: 0x606065, dark: 0x98989D)
    static let labelTertiary = Color(light: .black.withAlphaComponent(0.58), dark: .white.withAlphaComponent(0.56))
    static let hairline = Color(light: .black.withAlphaComponent(0.12), dark: .white.withAlphaComponent(0.14))
    static let segment = Color(
        light: NSColor(red: 120 / 255, green: 120 / 255, blue: 128 / 255, alpha: 0.14),
        dark: .white.withAlphaComponent(0.12)
    )

    static let mushafSurface = Color(light: 0xFDFBF7, dark: 0x17140F)
    static let ornamentSurface = Color(light: 0xFBF6EC, dark: 0x211B12)
    static let ornamentBorder = Color(light: 0xB08A3E, dark: 0xC9A45C)
    static let ornamentTitle = Color(light: 0x6B5220, dark: 0xE2C88E)
    static let playerSurface = Color(light: 0xECECEC, dark: 0x232326)

    // Illuminated muṣḥaf artwork palette (Option 3): obsidian base + gold-leaf calligraphy.
    static let artworkObsidian = Color(nsColor: NSColor(hex: 0x121214))
    static let goldLeafTop = Color(nsColor: NSColor(hex: 0xF0DEAE))
    static let goldLeafInk = Color(nsColor: NSColor(hex: 0xE2C88E))
    static let goldLeafBottom = Color(nsColor: NSColor(hex: 0xC9A45C))
    static let goldLeafGradient = LinearGradient(
        colors: [goldLeafTop, goldLeafBottom],
        startPoint: .top,
        endPoint: .bottom
    )

    /// Bundled calligraphic reciter face derived from Aref Ruqaa Ink to follow the text color.
    static let reciterArtworkFont = "TilawaRuqaaInk-Regular"
    /// Bundled QUL calligraphic surah-name face (`U+E001`..`U+E072` for surahs 1..114).
    static let surahNameFont = "surah-name-v4"
    /// The King Fahd Complex font file. The bundled Quran text is encoded for this exact font.
    static let quranTextFontFile = "uthmanic_hafs_v20"
    private static let quranTextFontName = "kfgqpchafsuthmanicscript-Reg"

    /// The Quran text's own font, at a fixed size the reader controls.
    static func quranText(_ size: CGFloat) -> Font {
        // Any other font draws this text with wrong marks and no āyah markers, so a missing font must not pass unseen.
        assert(NSFont(name: quranTextFontName, size: size) != nil, "The Quran font did not load")
        return .custom(quranTextFontName, fixedSize: size)
    }

    private static let fontLock = NSLock()
    private static var fontsRegistered = false

    /// Registers the bundled calligraphy fonts once for this process.
    static func registerBundledFonts() {
        fontLock.lock()
        defer { fontLock.unlock() }
        guard !fontsRegistered else { return }
        fontsRegistered = true
        // Packaged .app bundles place resources directly in Contents/Resources; touching
        // SwiftPM's Bundle.module inside a packaged app crashes when built with Xcode 26's accessor.
        for fontName in [reciterArtworkFont, surahNameFont, quranTextFontFile] {
            let url = Bundle.main.url(forResource: fontName, withExtension: "ttf")
                ?? (Bundle.main.bundleURL.pathExtension != "app"
                    ? Bundle.module.url(forResource: fontName, withExtension: "ttf")
                    : nil)
            if let url {
                CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
            }
        }
    }

    /// Falls back to the system Arabic face when Amiri Quran isn't installed.
    static func arabic(_ size: CGFloat) -> Font { .custom("Amiri Quran", size: size) }

    /// Amiri Quran's natural line is ~2.45 em to leave room for marks; the
    /// design sets Arabic names at 1.5 em. This is the trim per side, per point.
    static let arabicTrim: CGFloat = {
        guard let font = NSFont(name: "Amiri Quran", size: 100) else { return 0 }
        return min(0, (150 - NSLayoutManager().defaultLineHeight(for: font)) / 200)
    }()
}

/// A letter or number centred by its ink, not its line box. Amiri Quran keeps
/// a tall ascent for marks, so a plainly centred glyph sits low in its tile.
struct ArabicGlyph: View {
    let text: String
    let size: CGFloat

    var body: some View {
        Text(text).font(Theme.arabic(size)).offset(y: Theme.inkOffset(of: text) * size)
    }
}

/// A tile's letter or number, in the interface language: Arabic in the Quran
/// font, centred on its drawn shape, and anything else in the system serif.
struct TileGlyph: View {
    let text: String
    let size: CGFloat

    var body: some View {
        if text.isArabic {
            ArabicGlyph(text: text, size: size)
        } else {
            Text(text).font(.system(size: size * 0.8, design: .serif))
        }
    }
}

extension Theme {
    @MainActor private static var inkOffsets: [String: CGFloat] = [:]


    /// How far, per point of font size, to move `text` so its drawn shape sits
    /// at the centre of its line box.
    @MainActor
    static func inkOffset(of text: String) -> CGFloat {
        if let cached = inkOffsets[text] { return cached }
        let font = NSFont(name: "Amiri Quran", size: 100) ?? .systemFont(ofSize: 100)
        let line = CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: [.font: font]))
        let ink = CTLineGetBoundsWithOptions(line, .useGlyphPathBounds)
        // The line box puts the baseline `ascender` below its top; `ink` is measured up from the baseline.
        let lineHeight = NSLayoutManager().defaultLineHeight(for: font)
        let offset = ink.isEmpty ? 0 : (lineHeight / 2 - (font.ascender - ink.midY)) / 100
        inkOffsets[text] = offset
        return offset
    }
}

extension View {
    /// An Arabic line at the design's 1.5 line height, like CSS `line-height: 1.5`.
    func arabic(_ size: CGFloat) -> some View {
        font(Theme.arabic(size)).padding(.vertical, Theme.arabicTrim * size)
    }
}

/// Settings › General › Appearance.
enum AppearanceChoice: String, CaseIterable {
    case system, light, dark

    static let key = "appearance"

    var title: LocalizedStringKey {
        switch self {
        case .system: "System"
        case .light: "Light"
        case .dark: "Dark"
        }
    }

    var appKitAppearance: NSAppearance? {
        switch self {
        case .system: nil
        case .light: NSAppearance(named: .aqua)
        case .dark: NSAppearance(named: .darkAqua)
        }
    }
}

/// Settings › General › Accent color.
enum AccentChoice: String, CaseIterable {
    case system, green, gold

    static let key = "accent"

    var title: String {
        switch self {
        case .system: String(localized: "System")
        case .green: String(localized: "Green")
        case .gold: String(localized: "Gold")
        }
    }

    var color: Color {
        switch self {
        case .system: Color(nsColor: .controlAccentColor)
        case .green: Self.greenColor
        case .gold: Self.goldColor
        }
    }

    /// The colour of a label on a fill of this accent. Tilawa's own accents are bright in the dark appearance.
    var onColor: Color {
        switch self {
        case .system: .white
        case .green: Self.onGreenColor
        case .gold: Self.onGoldColor
        }
    }

    static var current: AccentChoice {
        AccentChoice(rawValue: UserDefaults.standard.string(forKey: key) ?? "") ?? .system
    }

    /// Vibrant sRGB accent components used to tint the dark obsidian radial glow on OS artwork.
    func artworkAccentRGB() -> (r: CGFloat, g: CGFloat, b: CGFloat, hex: String) {
        switch self {
        case .green:
            return (0x3F / 255.0, 0xBF / 255.0, 0x8F / 255.0, "3FBF8F")
        case .gold:
            return (0xD8 / 255.0, 0xB4 / 255.0, 0x63 / 255.0, "D8B463")
        case .system:
            var resolved = NSColor(hex: 0x0A84FF)
            if let dark = NSAppearance(named: .darkAqua) {
                dark.performAsCurrentDrawingAppearance {
                    if let srgb = NSColor.controlAccentColor.usingColorSpace(.sRGB) {
                        resolved = srgb
                    }
                }
            }
            let r = resolved.redComponent
            let g = resolved.greenComponent
            let b = resolved.blueComponent
            let hex = String(format: "%02X%02X%02X", Int((r * 255).rounded()), Int((g * 255).rounded()), Int((b * 255).rounded()))
            return (r, g, b, hex)
        }
    }

    // Built once: a new dynamic color never equals the last, so the accent
    // environment changed on every root update and re-rendered every view
    // that reads it.
    private static let greenColor = Color(light: 0x1B7A5A, dark: 0x3FBF8F)
    private static let goldColor = Color(light: 0x97762B, dark: 0xD8B463)
    private static let onGreenColor = Color(light: 0xFFFFFF, dark: 0x062117)
    private static let onGoldColor = Color(light: 0xFFFFFF, dark: 0x211705)
}

private struct TilawaAccentKey: EnvironmentKey {
    static var defaultValue: Color { AccentChoice.system.color }
}

extension EnvironmentValues {
    var tilawaAccent: Color {
        get { self[TilawaAccentKey.self] }
        set { self[TilawaAccentKey.self] = newValue }
    }
}

extension Color {
    /// A color that follows the light or dark appearance it is drawn in.
    init(light: NSColor, dark: NSColor) {
        self.init(nsColor: NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? dark : light
        })
    }

    init(light: UInt32, dark: UInt32) {
        self.init(light: NSColor(hex: light), dark: NSColor(hex: dark))
    }
}

extension NSColor {
    convenience init(hex: UInt32) {
        self.init(
            srgbRed: CGFloat((hex >> 16) & 0xFF) / 255,
            green: CGFloat((hex >> 8) & 0xFF) / 255,
            blue: CGFloat(hex & 0xFF) / 255,
            alpha: 1
        )
    }
}

extension Double {
    /// `0:22`, `2:12:40`, or `--:--` while an item is still loading.
    var clockTime: String {
        guard isFinite, self >= 0 else { return "--:--" }
        let total = Int(self)
        return total >= 3600
            ? String(format: "%d:%02d:%02d", locale: .current, total / 3600, total / 60 % 60, total % 60)
            : String(format: "%d:%02d", locale: .current, total / 60, total % 60)
    }
}

extension String {
    /// Written in Arabic script, so drawn in the Quran font.
    var isArabic: Bool { unicodeScalars.first.map { (0x0600...0x06FF).contains($0.value) } ?? false }

    /// Localizes ASCII digits embedded in provider labels, without adding separators.
    var arabicIndicDigits: String {
        String(String.UnicodeScalarView(unicodeScalars.map { scalar in
            guard (0x30...0x39).contains(scalar.value) else { return scalar }
            return Unicode.Scalar(scalar.value - 0x30 + 0x0660)!
        }))
    }

    var searchKey: String { Catalog.rules.searchKey(value: self) }

    func matches(_ query: String) -> Bool {
        query.isEmpty || Catalog.rules.matches(value: self, query: query)
    }
}

// MARK: - Surfaces

extension View {
    /// The design's raised card on the white content surface. Content is
    /// clipped to the corners; only the card itself casts the shadow.
    func card(radius: CGFloat = 12, raised: Bool = false) -> some View {
        clipShape(RoundedRectangle(cornerRadius: radius))
            .background {
                RoundedRectangle(cornerRadius: radius)
                    .fill(Theme.card)
                    .shadow(color: .black.opacity(0.05), radius: 1.5, y: 1)
                    .shadow(color: .black.opacity(raised ? 0.16 : 0.09), radius: raised ? 16 : 12, y: raised ? 10 : 8)
            }
            .overlay(RoundedRectangle(cornerRadius: radius).strokeBorder(Theme.hairline.opacity(0.5), lineWidth: 0.5))
    }
}

// MARK: - Artwork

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

/// Calligraphic reciter artwork set in Tilawa Ruqaa Ink with gold-leaf ink over the accent-tinted
/// dark obsidian radial backdrop.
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
            // CoreText COLR palette 0xFFFF reads a solid foreground color; the font's own COLR
            // layers provide the brushed ink shading.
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
        .clipShape(RoundedRectangle(cornerRadius: radius))
        .overlay {
            if radius > 0 {
                RoundedRectangle(cornerRadius: radius)
                    .strokeBorder(
                        accent.opacity(contrast == .increased ? 0.7 : 0.28),
                        lineWidth: contrast == .increased ? 1 : 0.5
                    )
            } else if contrast == .increased {
                Rectangle()
                    .strokeBorder(accent.opacity(0.6), lineWidth: 1)
            }
        }
        .accessibilityHidden(true)
    }
}

extension Reciter {
    /// The family name for tight spots, like the design's "Al-Husary":
    /// the last word, with a leading "Al" or "Abdul" kept.
    var shortName: String {
        if Interface.isArabic { return arabicName.split(separator: " ").last.map(String.init) ?? arabicName }
        let words = name.split(separator: " ")
        guard words.count > 1 else { return name }
        let keep = ["Al", "Abdul", "El"].contains(words[words.count - 2]) ? 2 : 1
        return keep < words.count ? words.suffix(keep).joined(separator: " ") : name
    }
}

/// Vector outlines and OS Now Playing artwork rendered from the bundled `surah-name-v4` font.
/// Uses `CTFontCreatePathForGlyph` so every surah (including right-overhanging 17, 98, 113) is
/// optically centered by its true ink bounds without clipping.
enum SurahCalligraphy {
    private static let lock = NSLock()
    private static var cachedFont: CTFont?
    private static var pathCache: [Int32: (path: CGPath, bounds: CGRect)] = [:]
    private static let artworkCache: NSCache<NSString, NSImage> = {
        let cache = NSCache<NSString, NSImage>()
        cache.countLimit = 32
        return cache
    }()

    private static func fontLocked() -> CTFont? {
        if let cachedFont { return cachedFont }
        Theme.registerBundledFonts()
        let font = CTFontCreateWithName(Theme.surahNameFont as CFString, 100, nil)
        let family = CTFontCopyFamilyName(font) as String
        guard family.caseInsensitiveCompare(Theme.surahNameFont) == .orderedSame else { return nil }
        cachedFont = font
        return font
    }

    static func glyphPath(for chapterId: Int32) -> (path: CGPath, bounds: CGRect)? {
        guard (1...114).contains(chapterId) else { return nil }
        lock.lock()
        defer { lock.unlock() }
        if let cached = pathCache[chapterId] { return cached }
        guard let font = fontLocked() else { return nil }
        var scalar = UniChar(0xE000 + chapterId)
        var glyph: CGGlyph = 0
        guard CTFontGetGlyphsForCharacters(font, &scalar, &glyph, 1), glyph != 0,
              let path = CTFontCreatePathForGlyph(font, glyph, nil) else { return nil }
        let bounds = path.boundingBoxOfPath
        guard !bounds.isEmpty, bounds.width > 0, bounds.height > 0 else { return nil }
        let entry = (path, bounds)
        pathCache[chapterId] = entry
        return entry
    }

    static func artworkImage(
        for chapterId: Int32,
        accent: (r: CGFloat, g: CGFloat, b: CGFloat, hex: String) = AccentChoice.current.artworkAccentRGB(),
        size: Int = 512
    ) -> NSImage? {
        guard (1...114).contains(chapterId) else { return nil }
        let cacheKey = "\(chapterId)-\(accent.hex)" as NSString
        if let cached = artworkCache.object(forKey: cacheKey) {
            return cached
        }

        guard let (path, bounds) = glyphPath(for: chapterId) else { return nil }
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: size,
            height: size,
            bitsPerComponent: 8,
            bytesPerRow: size * 4,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) else { return nil }

        let side = CGFloat(size)
        let obsR: CGFloat = 0x12 / 255.0
        let obsG: CGFloat = 0x12 / 255.0
        let obsB: CGFloat = 0x14 / 255.0
        func mix(_ t: CGFloat) -> CGColor {
            CGColor(
                srgbRed: obsR + (accent.r - obsR) * t,
                green: obsG + (accent.g - obsG) * t,
                blue: obsB + (accent.b - obsB) * t,
                alpha: 1
            )
        }
        let bgColors = [mix(0.16), mix(0.03)] as CFArray
        if let bgGrad = CGGradient(colorsSpace: colorSpace, colors: bgColors, locations: [0, 1]) {
            let center = CGPoint(x: side / 2, y: side / 2)
            ctx.drawRadialGradient(
                bgGrad,
                startCenter: center,
                startRadius: 0,
                endCenter: center,
                endRadius: side * 0.72,
                options: [.drawsAfterEndLocation]
            )
        }

        let scale = min((side * 0.80) / bounds.width, (side * 0.62) / bounds.height)
        var transform = CGAffineTransform.identity
        transform = transform.translatedBy(x: side / 2, y: side / 2)
        transform = transform.scaledBy(x: scale, y: scale)
        transform = transform.translatedBy(x: -bounds.midX, y: -bounds.midY)
        if let fitted = path.copy(using: &transform) {
            ctx.saveGState()
            ctx.addPath(fitted)
            ctx.clip()
            let goldColors = [
                CGColor(srgbRed: 0xF0 / 255.0, green: 0xDE / 255.0, blue: 0xAE / 255.0, alpha: 1),
                CGColor(srgbRed: 0xC9 / 255.0, green: 0xA4 / 255.0, blue: 0x5C / 255.0, alpha: 1),
            ] as CFArray
            if let goldGrad = CGGradient(colorsSpace: colorSpace, colors: goldColors, locations: [0, 1]) {
                let fittedBounds = fitted.boundingBoxOfPath
                ctx.drawLinearGradient(
                    goldGrad,
                    start: CGPoint(x: fittedBounds.midX, y: fittedBounds.maxY),
                    end: CGPoint(x: fittedBounds.midX, y: fittedBounds.minY),
                    options: [.drawsBeforeStartLocation, .drawsAfterEndLocation]
                )
            }
            ctx.restoreGState()
        }

        guard let cgImage = ctx.makeImage() else { return nil }
        let image = NSImage(cgImage: cgImage, size: NSSize(width: size, height: size))
        artworkCache.setObject(image, forKey: cacheKey)
        return image
    }
}

/// Fitted calligraphic surah-name outline drawn centered inside its frame.
struct SurahGlyph: Shape {
    let chapterId: Int32
    var widthFill: CGFloat = 0.80
    var heightFill: CGFloat = 0.62

    /// Calligraphy keeps its strokes in right-to-left layouts; shapes mirror by default.
    var layoutDirectionBehavior: LayoutDirectionBehavior { .fixed }

    func path(in rect: CGRect) -> Path {
        guard let (cgPath, bounds) = SurahCalligraphy.glyphPath(for: chapterId) else { return Path() }
        let scale = min((rect.width * widthFill) / bounds.width, (rect.height * heightFill) / bounds.height)
        var transform = CGAffineTransform.identity
        transform = transform.translatedBy(x: rect.midX, y: rect.midY)
        // CoreText glyph outlines are Y-up; SwiftUI Shape coordinates are Y-down.
        transform = transform.scaledBy(x: scale, y: -scale)
        transform = transform.translatedBy(x: -bounds.midX, y: -bounds.midY)
        guard let fitted = cgPath.copy(using: &transform) else { return Path() }
        return Path(fitted)
    }
}

/// Calligraphic surah artwork tile matching the OS Now Playing thumbnail (dark obsidian base,
/// accent-tinted radial glow, and gold-leaf surah-name calligraphy). Shared by PlayerBar and History.
struct SurahTile: View {
    let chapterId: Int32?
    var size: CGFloat = 62
    var radius: CGFloat = 10
    var shadowed: Bool = false

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius)
        ZStack {
            if let chapterId {
                ArtworkBackdrop()
                if SurahCalligraphy.glyphPath(for: chapterId) != nil {
                    SurahGlyph(chapterId: chapterId)
                        .fill(Theme.goldLeafGradient)
                } else {
                    TileGlyph(text: chapterId.formatted(), size: size * 0.42)
                        .foregroundStyle(Theme.goldLeafTop)
                }
            } else {
                Theme.mushafSurface
                Image(systemName: "music.note")
                    .font(.system(size: size * 0.30))
                    .foregroundStyle(Theme.labelTertiary)
            }
        }
        .frame(width: size, height: size)
        .clipShape(shape)
        .overlay(
            shape.strokeBorder(
                chapterId != nil
                    ? accent.opacity(contrast == .increased ? 0.7 : 0.28)
                    : Theme.hairline,
                lineWidth: contrast == .increased ? 1 : 0.5
            )
        )
        .shadow(color: shadowed ? .black.opacity(0.22) : .clear, radius: shadowed ? 3 : 0, y: shadowed ? 1.5 : 0)
        .accessibilityHidden(true)
    }
}

/// The large ornament tile heading an edition or a collection.
struct OrnamentTile<Content: View>: View {
    var surface = Theme.ornamentSurface
    var ink = Theme.ornamentBorder
    @ViewBuilder let content: Content

    var body: some View {
        ZStack(alignment: .bottom) {
            content.frame(maxWidth: .infinity, maxHeight: .infinity)
            HStack(spacing: 4) {
                Rectangle().frame(height: 1).opacity(0.4)
                Circle().frame(width: 4, height: 4).opacity(0.5)
                Rectangle().frame(height: 1).opacity(0.4)
            }
            .foregroundStyle(ink)
            .padding(.horizontal, 14)
            .padding(.bottom, 12)
        }
        .frame(width: 148, height: 148)
        .background(surface)
        .card(radius: 14)
        .accessibilityHidden(true)
    }
}

// MARK: - Controls

/// The design's capsule actions: accent for the primary one, card for the rest.
/// Liquid Glass buttons on macOS 26; the design's flat capsules below it.
struct PillButton: View {
    let title: LocalizedStringKey
    let symbol: String?
    var isPrimary = false
    let action: () -> Void
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        if #available(macOS 26, *) {
            let button = Button(action: action) { label.padding(.horizontal, 3) }
                .controlSize(.large)
                .buttonBorderShape(.capsule)
            // Clear glass stays neutral; only the primary action takes the accent.
            if isPrimary { button.buttonStyle(.glassProminent) } else { button.buttonStyle(.glass).tint(nil) }
        } else {
            Button(action: action) {
                label
                    .foregroundStyle(isPrimary ? Color.white : Color.primary)
                    .padding(.leading, symbol == nil ? 14 : 13)
                    .padding(.trailing, 15)
                    .frame(height: 30)
                    .background {
                        if isPrimary {
                            Capsule().fill(accent).shadow(color: accent.opacity(0.35), radius: 4, y: 2)
                        } else {
                            Capsule().fill(Theme.card).overlay(Capsule().strokeBorder(Theme.hairline, lineWidth: 0.5))
                                .shadow(color: .black.opacity(0.06), radius: 2, y: 1)
                        }
                    }
                    .contentShape(Capsule())
            }
            .buttonStyle(PressFeedback(isPrimary ? .primary : .secondary))
        }
    }

    private var label: some View {
        HStack(spacing: 7) {
            if let symbol { Image(systemName: symbol).font(.system(size: 11, weight: .semibold)) }
            Text(title).font(.system(size: 12, weight: isPrimary ? .semibold : .medium))
        }
    }
}

extension View {
    /// A menu or button in the same glass capsule as a secondary `PillButton`.
    @ViewBuilder
    func glassPill() -> some View {
        if #available(macOS 26, *) {
            controlSize(.large).buttonBorderShape(.capsule).buttonStyle(.glass).tint(nil)
        } else {
            buttonStyle(.bordered)
        }
    }
}

/// A status capsule: "Āyah timing verified", the player's ayah position.
struct CapsuleTag: View {
    let title: LocalizedStringKey
    var symbol: String? = nil
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        HStack(spacing: 5) {
            if let symbol { Image(systemName: symbol).font(.system(size: 9, weight: .semibold)) }
            Text(title).font(.system(size: 10, weight: .semibold).monospacedDigit())
        }
        .foregroundStyle(accent)
        .padding(.horizontal, 9)
        .frame(height: 24)
        .background(accent.opacity(0.12), in: Capsule())
        .overlay(Capsule().strokeBorder(accent.opacity(0.35), lineWidth: 0.5))
    }
}

/// A small tag: Verse Sync, Featured, Full Audio.
struct Tag: View {
    let title: LocalizedStringKey
    var symbol: String? = nil
    var tint: Color? = nil
    var fill: Color? = nil
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        HStack(spacing: 3) {
            if let symbol { Image(systemName: symbol).font(.system(size: 8, weight: .semibold)) }
            Text(title).font(.system(size: 10, weight: .semibold))
        }
        .foregroundStyle(tint ?? accent)
        .padding(.horizontal, 5)
        .padding(.vertical, 1)
        .background(fill ?? accent.opacity(0.12), in: RoundedRectangle(cornerRadius: 4))
    }
}

/// Section title with a quiet count beside it.
struct SectionHeading: View {
    let title: LocalizedStringKey
    var detail: String? = nil
    var size: CGFloat = 20

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: size > 16 ? 10 : 8) {
            Text(title).font(.system(size: size, weight: .semibold))
            if let detail {
                Text(detail).font(.system(size: 12)).foregroundStyle(Theme.labelSecondary)
            }
        }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
    }
}

/// Three little bars marking the row that is playing.
struct PlayingBars: View {
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        HStack(alignment: .bottom, spacing: 2) {
            ForEach([6.0, 11, 8], id: \.self) { height in
                RoundedRectangle(cornerRadius: 1).frame(width: 2, height: height)
            }
        }
        .foregroundStyle(accent)
        .frame(height: 12)
        .accessibilityLabel("Current surah")
    }
}

/// A thin progress track.
struct ProgressTrack: View {
    let fraction: Double
    var height: CGFloat = 3
    @Environment(\.tilawaAccent) private var accent
    @Environment(\.layoutDirection) private var layoutDirection

    var body: some View {
        ProgressTrackLayout(fraction: fraction, isRTL: layoutDirection == .rightToLeft) {
            Capsule().fill(Theme.segment)
            Capsule().fill(accent)
        }
        .frame(height: height)
        .accessibilityHidden(true)
    }
}

private struct ProgressTrackLayout: Layout {
    let fraction: Double
    let isRTL: Bool

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        proposal.replacingUnspecifiedDimensions()
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        subviews[0].place(
            at: bounds.origin,
            proposal: ProposedViewSize(width: bounds.width, height: bounds.height)
        )
        let clamped = min(max(fraction, 0), 1)
        let fillWidth = bounds.width * clamped
        let x = isRTL ? bounds.maxX - fillWidth : bounds.minX
        subviews[1].place(
            at: CGPoint(x: x, y: bounds.minY),
            proposal: ProposedViewSize(width: fillWidth, height: bounds.height)
        )
    }
}

/// Loading, empty, no-results and failure states, centered in the content area.
struct StateMessage: View {
    let icon: Image
    let title: LocalizedStringKey
    var message: LocalizedStringKey? = nil
    var actionTitle: LocalizedStringKey? = nil
    var action: (() -> Void)? = nil

    var body: some View {
        VStack(spacing: 10) {
            icon
                .font(.system(size: 18))
                .foregroundStyle(Theme.labelSecondary)
                .frame(width: 40, height: 40)
                .background(Theme.segment, in: Circle())
            Text(title).font(.system(size: 14, weight: .semibold))
            if let message {
                Text(message)
                    .font(.system(size: 12))
                    .foregroundStyle(Theme.labelSecondary)
                    .multilineTextAlignment(.center)
                    .frame(maxWidth: 300)
            }
            if let actionTitle, let action {
                PillButton(title: actionTitle, symbol: nil, isPrimary: true, action: action).padding(.top, 4)
            }
        }
        .padding(28)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

extension StateMessage {
    init(
        symbol: String, title: LocalizedStringKey, message: LocalizedStringKey? = nil,
        actionTitle: LocalizedStringKey? = nil, action: (() -> Void)? = nil
    ) {
        self.init(icon: Image(systemName: symbol), title: title, message: message, actionTitle: actionTitle, action: action)
    }
}

extension Image {
    /// The reader's mark: one line in focus between two faded ones, as the panel shows the ayah being recited.
    /// A template image, so a toolbar draws it as it draws a symbol.
    static func reader(size: CGFloat = 22) -> Image {
        let image = NSImage(size: NSSize(width: size, height: size), flipped: false) { _ in
            for (width, height, center, alpha) in [(0.41, 0.075, 0.27, 0.4), (0.77, 0.105, 0.5, 1), (0.41, 0.075, 0.73, 0.4)] {
                NSColor.black.withAlphaComponent(alpha).setFill()
                let line = NSRect(
                    x: (1 - width) / 2 * size, y: (center - height / 2) * size, width: width * size, height: height * size
                )
                NSBezierPath(roundedRect: line, xRadius: line.height / 2, yRadius: line.height / 2).fill()
            }
            return true
        }
        image.isTemplate = true
        return Image(nsImage: image)
    }
}
