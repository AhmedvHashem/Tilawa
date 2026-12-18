import SwiftUI

/// Feedback for custom controls. Native bordered and glass buttons keep their system styles.
struct PressFeedback: ButtonStyle {
    enum Kind {
        case icon, favorite, primary, secondary, tab, card, link
    }

    let kind: Kind

    init(_ kind: Kind) {
        self.kind = kind
    }

    func makeBody(configuration: Configuration) -> some View {
        configuration.label.modifier(Feedback(kind: kind, isPressed: configuration.isPressed))
    }

    // Keep hover state local to each label, even when a style is shared by several buttons.
    private struct Feedback: ViewModifier {
        let kind: Kind
        let isPressed: Bool
        @State private var isHovered = false
        @Environment(\.isEnabled) private var isEnabled
        @Environment(\.accessibilityReduceMotion) private var reduceMotion
        @Environment(\.tilawaAccent) private var accent

        private var pressed: Bool { isEnabled && isPressed }
        private var hovered: Bool { isEnabled && isHovered }

        private var scale: CGFloat {
            guard pressed && !reduceMotion else { return 1 }
            switch kind {
            case .link: return 1
            case .card: return 0.98
            case .primary, .secondary, .tab: return 0.97
            case .icon, .favorite: return 0.96
            }
        }

        func body(content: Content) -> some View {
            let label = content
                .overlay { highlight.allowsHitTesting(false) }
                .opacity(opacity)
                .scaleEffect(scale)
                .animation(reduceMotion ? nil : .easeOut(duration: 0.12), value: hovered)
                .animation(pressAnimation, value: pressed)
            // Cards already track hover for their lift and favorite control.
            if kind == .card { label } else { label.trackHover($isHovered) }
        }

        private var opacity: Double {
            if !isEnabled { return 0.45 }
            switch kind {
            case .link: return pressed ? 0.5 : hovered ? 0.75 : 1
            default: return 1
            }
        }

        private var pressAnimation: Animation? {
            guard !reduceMotion, !pressed else { return nil }
            return kind == .favorite ? .snappy(duration: 0.2) : .easeOut(duration: 0.12)
        }

        @ViewBuilder private var highlight: some View {
            let fill = Color.primary.opacity(pressed ? 0.13 : hovered ? 0.07 : 0)
            switch kind {
            case .icon, .secondary:
                Capsule().fill(fill)
            case .favorite:
                Circle()
                    .fill(accent)
                    .frame(width: 24, height: 24)
                    .opacity(pressed ? 0.24 : hovered ? 0.14 : 0)
            case .primary:
                Capsule().fill(pressed ? Color.black.opacity(0.14) : Color.white.opacity(hovered ? 0.1 : 0))
            case .tab:
                RoundedRectangle(cornerRadius: 7).fill(fill)
            case .card:
                RoundedRectangle(cornerRadius: 12).fill(Color.black.opacity(pressed ? 0.09 : 0))
            case .link:
                EmptyView()
            }
        }
    }
}
