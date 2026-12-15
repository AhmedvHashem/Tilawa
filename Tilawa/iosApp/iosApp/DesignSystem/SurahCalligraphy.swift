import CoreGraphics
import CoreText
import SwiftUI
import UIKit

/// Vector outlines and lock-screen / Control Center artwork rendered from `surah-name-v4`.
/// Uses `CTFontCreatePathForGlyph` so every surah (including 17, 98, 113) is optically centered
/// by its true ink bounds without clipping.
enum SurahCalligraphy {
    private static let lock = NSLock()
    private static var cachedFont: CTFont?
    private static var pathCache: [Int32: (path: CGPath, bounds: CGRect)] = [:]
    private static let artworkCache: NSCache<NSString, UIImage> = {
        let cache = NSCache<NSString, UIImage>()
        cache.countLimit = 32
        return cache
    }()

    private static func fontLocked() -> CTFont? {
        if let cachedFont { return cachedFont }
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
    ) -> UIImage? {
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
        // CGContext Y-axis points up, matching CoreText outline paths.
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
        let image = UIImage(cgImage: cgImage)
        artworkCache.setObject(image, forKey: cacheKey)
        return image
    }
}

/// Fitted calligraphic surah-name outline drawn centered inside its frame.
struct SurahGlyph: Shape {
    let chapterId: Int32
    var widthFill: CGFloat = 0.80
    var heightFill: CGFloat = 0.62

    /// Arabic calligraphy must never flip horizontally in right-to-left interfaces.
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
