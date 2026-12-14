import SwiftUI

/// A row's ⋯ menu. The dots take the accent while the pointer is over the
/// row, which says so through `isRowHovered`.
struct RowMenu<Actions: View>: View {
    let label: LocalizedStringKey
    var width: CGFloat = 28
    @State private var isHovered = false
    @ViewBuilder let actions: () -> Actions

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.isRowHovered) private var isRowHovered

    var body: some View {
        // AppKit draws a borderless menu's label and repaints it only under
        // the pointer, so the dots are drawn over an invisible label instead.
        Menu { actions() } label: {
            Image(systemName: "ellipsis").opacity(0)
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .frame(width: width, height: 28)
        .background(Color.primary.opacity(isHovered ? 0.07 : 0), in: Capsule())
        .onHover { isHovered = $0 }
        .overlay {
            Image(systemName: "ellipsis")
                .foregroundStyle(isRowHovered ? accent : Theme.labelSecondary)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
        .help("More actions")
        .accessibilityLabel(label)
    }
}

extension EnvironmentValues {
    /// Whether the pointer is over the row around this view.
    @Entry var isRowHovered = false
}

extension View {
    /// Tracks the pointer over a row or card for its ⋯ menu, when the row
    /// keeps no hover state of its own.
    func tracksRowHover() -> some View { modifier(RowHoverTracking()) }
}

private struct RowHoverTracking: ViewModifier {
    @State private var isHovered = false

    func body(content: Content) -> some View {
        content
            .environment(\.isRowHovered, isHovered)
            .onHover { isHovered = $0 }
    }
}
