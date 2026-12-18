import SwiftUI

/// Only controls under the pointer need an update when their viewport moves.
/// Keep this local to one scroll view so the queue and the page are independent.
@MainActor
final class ScrollHover {
    private var targets: [UUID: Binding<Bool>] = [:]
    private var settling: Task<Void, Never>?

    func track(_ id: UUID, inside: Bool, hover: Binding<Bool>) {
        targets[id] = inside ? hover : nil
        let show = inside && settling == nil
        if hover.wrappedValue != show { hover.wrappedValue = show }
    }

    func moved() {
        if settling == nil {
            for hover in targets.values { hover.wrappedValue = false }
        }
        settling?.cancel()
        settling = Task { [weak self] in
            // Also catches scrollbar drags, momentum and resizes between columns.
            try? await Task.sleep(for: .milliseconds(120))
            guard !Task.isCancelled, let self else { return }
            self.settling = nil
            for hover in self.targets.values { hover.wrappedValue = true }
        }
    }
}

private extension EnvironmentValues {
    @Entry var scrollHover: ScrollHover?
}

extension View {
    func pauseHoverDuringMotion() -> some View {
        modifier(ScrollHoverScope())
    }

    func trackHover(_ hover: Binding<Bool>) -> some View {
        modifier(TrackedHover(hover: hover))
    }
}

private struct ScrollHoverScope: ViewModifier {
    @State private var hover = ScrollHover()

    func body(content: Content) -> some View {
        content
            .environment(\.scrollHover, hover)
            .onScrollGeometryChange(for: CGRect.self) {
                CGRect(origin: $0.contentOffset, size: $0.containerSize)
            } action: { _, _ in
                hover.moved()
            }
    }
}

private struct TrackedHover: ViewModifier {
    @Environment(\.scrollHover) private var scope
    @State private var id = UUID()
    @Binding var hover: Bool

    func body(content: Content) -> some View {
        content
            .onHover { inside in
                if let scope {
                    scope.track(id, inside: inside, hover: $hover)
                } else {
                    hover = inside
                }
            }
            .onDisappear { scope?.track(id, inside: false, hover: $hover) }
    }
}
