import SwiftUI

/// The grip that says a row can be dragged to reorder it.
struct DragHandle: View {
    var body: some View {
        Image(systemName: "line.3.horizontal")
            .font(.system(size: 10))
            .foregroundStyle(Theme.labelTertiary)
            .frame(width: 14)
            .accessibilityHidden(true)
    }
}

/// Drag-to-reorder drawn in the window. A system drag shows the row as a
/// translucent image, so the row is lifted here instead: it follows the pointer
/// opaque, its slot shows where it will land, and rows make way as it passes.
/// The order is saved as it changes.
@MainActor
final class RowLift: ObservableObject {
    nonisolated static let space = "reorderable rows"

    /// The lifted row's top edge in the list. Only the lifted copy watches it.
    @Published fileprivate(set) var top: CGFloat = 0
    /// The lifted row's slot when the drag began; nil when no row is lifted.
    @Published fileprivate(set) var frame: CGRect?
    fileprivate var grab: CGFloat = 0
    fileprivate var origin: CGFloat = 0
}

extension View {
    /// A row that can be lifted and dragged to a new place in `order`. The
    /// gesture keeps the closures it started with, so `order` and `move` must
    /// read the current order, not a copy taken when the list was drawn.
    func reorderable<ID: Hashable>(
        _ id: ID,
        order: @escaping () -> [ID],
        spacing: CGFloat = 0,
        isEnabled: Bool = true,
        dragging: Binding<ID?>,
        lift: RowLift,
        move: @escaping (_ id: ID, _ to: ID) -> Void
    ) -> some View {
        modifier(Reorderable(id: id, order: order, spacing: spacing, isEnabled: isEnabled,
                             dragging: dragging, lift: lift, move: move))
    }

    /// The list that holds reorderable rows, with the lifted row drawn over it.
    func liftedRow<Row: View>(_ lift: RowLift, @ViewBuilder row: @escaping () -> Row) -> some View {
        coordinateSpace(name: RowLift.space)
            .overlay(alignment: .topLeading) {
                Watching(lift) { lift in
                    if let frame = lift.frame {
                        // The row is selected while lifted: its own accent fill, over an opaque base.
                        row()
                            .frame(width: frame.width, height: frame.height)
                            .clipShape(RoundedRectangle(cornerRadius: 9))
                            .background(Theme.card, in: RoundedRectangle(cornerRadius: 9))
                            .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(Theme.hairline, lineWidth: 0.5))
                            .shadow(color: .black.opacity(0.2), radius: 12, y: 5)
                            .offset(x: frame.minX, y: lift.top)
                            .allowsHitTesting(false)
                    }
                }
            }
    }
}

private struct Reorderable<ID: Hashable>: ViewModifier {
    let id: ID
    let order: () -> [ID]
    let spacing: CGFloat
    let isEnabled: Bool
    @Binding var dragging: ID?
    let lift: RowLift
    let move: (ID, ID) -> Void

    @Environment(\.tilawaAccent) private var accent
    @State private var slot: CGRect = .zero
    /// Resets when the drag ends or is cancelled; `onEnded` misses a cancel.
    @GestureState private var isDragging = false

    func body(content: Content) -> some View {
        let isLifted = dragging == id
        content
            .opacity(isLifted ? 0 : 1)
            .background {
                if isLifted {
                    RoundedRectangle(cornerRadius: 9)
                        .fill(accent.opacity(0.10))
                        .overlay(RoundedRectangle(cornerRadius: 9)
                            .strokeBorder(accent.opacity(0.7), style: StrokeStyle(lineWidth: 1.5, dash: [5, 3])))
                        .padding(2)
                }
            }
            .reorderSlotTracking(enabled: isEnabled) { slot = $0 }
            .zIndex(isLifted ? 1 : 0)
            .simultaneousGesture(
                DragGesture(minimumDistance: 4, coordinateSpace: .named(RowLift.space))
                    .updating($isDragging) { _, state, _ in state = true }
                    .onChanged(drag),
                including: isEnabled ? .all : .subviews
            )
            .onChange(of: isDragging) { if !$0 { drop() } }
    }

    private func drag(_ value: DragGesture.Value) {
        let order = order()
        guard let index = order.firstIndex(of: id) else { return }
        // ponytail: one row height for the whole list; measure each row if rows start to differ.
        if dragging != id {
            lift.frame = slot
            lift.grab = value.startLocation.y - slot.minY
            lift.origin = slot.minY - CGFloat(index) * (slot.height + spacing)
            dragging = id
        }
        lift.top = value.location.y - lift.grab
        let pitch = slot.height + spacing
        let target = min(max(Int(((lift.top - lift.origin) / pitch).rounded()), 0), order.count - 1)
        if target != index {
            withAnimation(.snappy(duration: 0.25)) { move(id, order[target]) }
        }
    }

    /// The lifted row settles into its slot, then takes its place.
    private func drop() {
        guard dragging == id else { return }
        withAnimation(.snappy(duration: 0.2)) { lift.top = slot.minY }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) {
            guard dragging == id else { return }
            dragging = nil
            lift.frame = nil
        }
    }
}

private extension View {
    @ViewBuilder
    func reorderSlotTracking(enabled: Bool, update: @escaping (CGRect) -> Void) -> some View {
        if !enabled {
            self
        } else if #available(macOS 15, *) {
            onGeometryChange(for: CGRect.self) { proxy in
                proxy.frame(in: .named(RowLift.space))
            } action: { newValue in
                update(newValue)
            }
        } else {
            background(GeometryReader { proxy in
                let frame = proxy.frame(in: .named(RowLift.space))
                Color.clear
                    .onAppear { update(frame) }
                    .onChange(of: frame) { update($0) }
            })
        }
    }
}
