import SwiftUI
import UIKit

/// Re-renders its content as `object` changes without causing outer views to re-evaluate.
struct Watching<Object: ObservableObject, Content: View>: View {
    @ObservedObject var object: Object
    let content: (Object) -> Content

    init(_ object: Object, @ViewBuilder content: @escaping (Object) -> Content) {
        self.object = object
        self.content = content
    }

    var body: some View { content(object) }
}

/// Calligraphic surah artwork tile matching Lock Screen Now Playing artwork.
struct SurahTile: View {
    let chapterId: Int32?
    var size: CGFloat = 62
    var radius: CGFloat = 12
    var shadowed: Bool = false
    /// Off while a copy of the calligraphy flies in from or out to this tile.
    var showsGlyph: Bool = true

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        ZStack {
            if let chapterId {
                ArtworkBackdrop()
                if SurahCalligraphy.glyphPath(for: chapterId) != nil {
                    SurahGlyph(chapterId: chapterId)
                        .fill(Theme.goldLeafGradient)
                        .opacity(showsGlyph ? 1 : 0)
                } else {
                    Text(chapterId.localizedString)
                        .font(.system(size: size * 0.42, design: .serif))
                        .foregroundStyle(Theme.goldLeafTop)
                }
            } else {
                Theme.mushafSurface
                Image(systemName: "music.note")
                    .font(.system(size: size * 0.34))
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

/// Large ornament tile heading Favorites or a user collection.
struct OrnamentTile<Content: View>: View {
    var surface = Theme.ornamentSurface
    var ink = Theme.ornamentBorder
    var size: CGFloat = 96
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
            .padding(.horizontal, 12)
            .padding(.bottom, 10)
        }
        .frame(width: size, height: size)
        .background(surface, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 20, style: .continuous)
                .strokeBorder(Theme.hairline.opacity(0.5), lineWidth: 0.5)
        )
        .accessibilityHidden(true)
    }
}

/// Capsule button matching `design/ios/` primary/secondary action capsules.
struct PillButton: View {
    let title: LocalizedStringKey
    var symbol: String? = nil
    var isPrimary = false
    let action: () -> Void

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.tilawaAccentChoice) private var accentChoice
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            HStack(spacing: 7) {
                if let symbol {
                    Image(systemName: symbol)
                        .font(.footnote.weight(.semibold))
                }
                Text(title)
                    .font(.subheadline.weight(.semibold))
            }
            .foregroundStyle(isPrimary ? accentChoice.onColor : Color.primary)
            .padding(.horizontal, 20)
            .padding(.vertical, 10)
            .frame(minHeight: 44)
            .background(
                Capsule().fill(isPrimary ? accent : Theme.segment)
            )
            .opacity(isEnabled ? 1 : 0.45)
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
    }
}

/// Circular icon button (toolbar/hero secondary actions) adapting to iOS 26 Liquid Glass & Reduce Transparency.
struct GlassCircleIconButton: View {
    let systemName: String
    let label: LocalizedStringKey
    var size: CGFloat = 44
    var foreground: Color? = nil
    var onDarkStage: Bool = false
    let action: () -> Void

    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency

    var body: some View {
        let effectiveSize = max(size, 44)
        Button(action: action) {
            Image(systemName: systemName)
                .font(.body.weight(.semibold))
                .foregroundStyle(foreground ?? (onDarkStage ? Color.white : .primary))
                .frame(width: effectiveSize, height: effectiveSize)
                .background { circleBackground }
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(label)
    }

    @ViewBuilder
    private var circleBackground: some View {
        if onDarkStage {
            if #available(iOS 26.0, *), !reduceTransparency {
                Color.clear
                    .glassEffect(.regular.interactive(), in: .circle)
            } else {
                Circle()
                    .fill(reduceTransparency ? Color(hex: 0x262629) : Color.white.opacity(0.16))
                    .overlay(Circle().strokeBorder(Color.white.opacity(0.22), lineWidth: 0.5))
            }
        } else if #available(iOS 26.0, *), !reduceTransparency {
            Color.clear
                .glassEffect(.regular.interactive(), in: .circle)
        } else if !reduceTransparency {
            Circle()
                .fill(.ultraThinMaterial)
                .overlay(Circle().strokeBorder(Theme.hairline.opacity(0.6), lineWidth: 0.5))
        } else {
            Circle()
                .fill(Theme.card)
                .overlay(Circle().strokeBorder(Theme.hairline, lineWidth: 0.5))
        }
    }
}

/// A small pill/rounded tag (`Verse Sync`, `Full Audio`, `Default`, `Sync`).
struct Tag: View {
    let title: LocalizedStringKey
    var symbol: String? = nil
    var tint: Color? = nil
    var fill: Color? = nil

    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        HStack(spacing: 3) {
            if let symbol {
                Image(systemName: symbol)
                    .font(.caption2.weight(.semibold))
            }
            Text(title)
                .font(.caption2.weight(.semibold))
        }
        .foregroundStyle(tint ?? accent)
        .padding(.horizontal, 6)
        .padding(.vertical, 2)
        .background(fill ?? accent.opacity(0.14), in: RoundedRectangle(cornerRadius: 6, style: .continuous))
    }
}

/// Three equalizer bars indicating the active surah row.
struct PlayingBars: View {
    var color: Color? = nil
    @Environment(\.tilawaAccent) private var accent

    var body: some View {
        HStack(alignment: .bottom, spacing: 2) {
            ForEach([6.0, 12.0, 8.5], id: \.self) { height in
                RoundedRectangle(cornerRadius: 1)
                    .frame(width: 2.2, height: height)
            }
        }
        .foregroundStyle(color ?? accent)
        .frame(height: 13)
        .accessibilityLabel("Current surah")
    }
}

/// Thin progress track for Continue Listening cards and History rows; explicitly LTR when representing media progress.
struct ProgressTrack: View {
    let fraction: Double
    var height: CGFloat = 3
    var forceLTR: Bool = true

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.layoutDirection) private var layoutDirection

    var body: some View {
        GeometryReader { geo in
            let clamped = min(max(fraction, 0), 1)
            ZStack(alignment: .leading) {
                Capsule().fill(Theme.segment)
                Capsule()
                    .fill(accent)
                    .frame(width: geo.size.width * clamped)
            }
        }
        .frame(height: height)
        .environment(\.layoutDirection, forceLTR ? .leftToRight : layoutDirection)
        .accessibilityHidden(true)
    }
}

/// Section header matching iOS bold section titles with optional count.
struct SectionHeading: View {
    let title: LocalizedStringKey
    var detail: String? = nil

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Text(title)
                .font(.title3.weight(.bold))
            if let detail {
                Text(detail)
                    .font(.subheadline.monospacedDigit())
                    .foregroundStyle(Theme.labelSecondary)
            }
        }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
    }
}

/// Translucent glass container surface that degrades cleanly when Reduce Transparency is enabled.
struct GlassContainerModifier<S: InsettableShape>: ViewModifier {
    let shape: S
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency

    func body(content: Content) -> some View {
        if #available(iOS 26.0, *), !reduceTransparency {
            content
                .glassEffect(.regular, in: shape)
        } else if !reduceTransparency {
            content
                .background(.regularMaterial, in: shape)
                .overlay(shape.strokeBorder(Theme.hairline.opacity(0.6), lineWidth: 0.5))
                .shadow(color: .black.opacity(0.10), radius: 12, y: 4)
        } else {
            content
                .background(Theme.card, in: shape)
                .overlay(shape.strokeBorder(Theme.hairline, lineWidth: 0.5))
                .shadow(color: .black.opacity(0.10), radius: 8, y: 2)
        }
    }
}

extension View {
    func tilawaGlass<S: InsettableShape>(in shape: S) -> some View {
        modifier(GlassContainerModifier(shape: shape))
    }
}

enum TilawaHaptics {
    static func impact(_ style: UIImpactFeedbackGenerator.FeedbackStyle = .light) {
        let generator = UIImpactFeedbackGenerator(style: style)
        generator.impactOccurred()
    }
}
