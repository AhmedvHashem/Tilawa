import AppKit
import Shared
import SwiftUI

/// Library destinations and collections, with live counts.
struct Sidebar: View {
    @EnvironmentObject private var router: AppRouter
    @EnvironmentObject private var userLibrary: UserLibrary
    @EnvironmentObject private var downloads: Downloads
    @EnvironmentObject private var imports: Imports
    @Environment(\.tilawaAccent) private var accent
    @State private var deleting: RecitationCollection?
    @StateObject private var reclickMonitor = SidebarReclickMonitor()

    var body: some View {
        let favorites = AppRouter.Destination.collection(userLibrary.favorites.id)
        List(selection: $router.destination) {
            Section {
                row(String(localized: "Home"), "house", .home)
                row(String(localized: "Reciters"), "person", .reciters)
                row(String(localized: "History"), "clock", .history)
            }

            Section {
                row(userLibrary.favorites.title, "star.fill", favorites,

                    count: userLibrary.favorites.items.count + userLibrary.favorites.reciters.count)
                row(String(localized: "Downloads"), "arrow.down.circle", .downloads, count: downloads.savedCount)
                row(String(localized: "Imports"), "square.and.arrow.down", .imports, count: imports.recordings.count)

                // Favorites is pinned above the collections you order yourself.
                // The divider has no tag, so it can't be selected.
                if !userLibrary.userCollections.isEmpty {
                    Divider()
                }

                ForEach(userLibrary.userCollections, id: \.id) { collection in
                    row(collection.name, "rectangle.stack", .collection(collection.id), count: collection.items.count) {
                        Button("Rename…") { router.rename(collection) }
                        Button("Delete…", role: .destructive) { deleting = collection }
                    }
                }
                .onMove { source, destination in
                    guard let from = source.first else { return }
                    let id = userLibrary.userCollections[userLibrary.userCollections.startIndex + from].id
                    userLibrary.move(id, toIndex: destination > from ? destination - 1 : destination)
                }
            } header: {
                HStack {
                    Text("Library")
                    Spacer()
                    Button { router.newCollection() } label: {
                        Image(systemName: "plus").font(.system(size: 11, weight: .medium))
                            .frame(width: 22, height: 22).contentShape(Circle())
                    }
                    .buttonStyle(PressFeedback(.icon))
                    // Lines the + up with the count column below it.
                    .padding(.trailing, 10)
                    .help("New collection")
                    .accessibilityLabel("New collection")
                }
                .padding(.bottom, 4)
            }
        }
        .listStyle(.sidebar)
        .confirmationDialog(
            "Delete “\(deleting?.name ?? "")”?",
            isPresented: Binding(get: { deleting != nil }, set: { if !$0 { deleting = nil } }),
            presenting: deleting
        ) { collection in
            Button("Delete Collection", role: .destructive) {
                if router.destination == .collection(collection.id) { router.destination = .home }
                userLibrary.delete(collection.id)
                router.clearPath(for: .collection(collection.id))
            }
        } message: { _ in
            Text("The collection is removed. The recitations in it stay in the catalog.")
        }
    }

    /// The tag must be the row's last modifier: a menu applied after it hides
    /// the tag from the list's selection, and the row stops opening.
    private func row(
        _ title: String,
        _ symbol: String,
        _ destination: AppRouter.Destination,
        count: Int? = nil,
        @ViewBuilder menu: () -> some View = { EmptyView() }
    ) -> some View {
        let isSelected = router.destination == destination
        return SidebarLabel(
            title: title,
            symbol: symbol,
            isSelected: isSelected,
            count: count,
            onOutlineView: { reclickMonitor.attach(outlineView: $0, router: router) }
        )
            .contextMenu { menu() }
            .listRowBackground(SidebarSelection(isSelected: isSelected))
            .tag(destination)
    }
}

/// The selected row's fill in the chosen accent. macOS draws its own row
/// selection only in the system accent, so that drawing is switched off
/// (`RowHighlightOff`) and this takes its place: accent while the window is
/// active, a quiet gray when it is not, like the system's own.
private struct SidebarSelection: View {
    let isSelected: Bool

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.controlActiveState) private var activeState

    var body: some View {
        if isSelected {
            RoundedRectangle(cornerRadius: 8)
                .fill(activeState == .inactive ? Theme.segment : accent)
                .padding(.horizontal, 10)
        }
    }
}

/// A sidebar row whose icon takes the chosen accent, and whose text and icon
/// turn white on the accent fill of a selected row in the active window. The
/// count is drawn here rather than as a list badge, which can't tell the row
/// sits on the app's own accent fill and would stay gray on it.
private struct SidebarLabel: View {
    let title: String
    let symbol: String
    let isSelected: Bool
    var count: Int?
    let onOutlineView: (NSOutlineView) -> Void

    @Environment(\.tilawaAccent) private var accent
    @Environment(\.controlActiveState) private var activeState

    var body: some View {
        let onFill = isSelected && activeState != .inactive
        HStack(spacing: 4) {
            Label {
                Text(title).foregroundStyle(onFill ? Color.white : .primary)
            } icon: {
                Image(systemName: symbol).foregroundStyle(onFill ? .white : isSelected ? .primary : accent)
            }
            Spacer(minLength: 0)
            if let count, count > 0 {
                Text(count, format: .number)

                    .font(.system(size: 11).monospacedDigit())
                    .foregroundStyle(onFill ? Color.white.opacity(0.85) : .secondary)
            }
        }
        .background(RowHighlightOff(onOutlineView: onOutlineView))
    }
}

/// Switches off the row's own selection drawing, which macOS paints in the
/// system accent whatever the app chooses; `SidebarSelection` draws it instead.
///
/// It writes only when the style is not already off. A write re-propagates the
/// row's background style to its hosting cell, which can ask for another
/// constraints pass; writing on every SwiftUI update of the row risks a loop of
/// window constraints passes, which AppKit ends by throwing
/// (`_postWindowNeedsUpdateConstraints`).
private struct RowHighlightOff: NSViewRepresentable {
    let onOutlineView: (NSOutlineView) -> Void

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.onOutlineView = onOutlineView
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.onOutlineView = onOutlineView
        probe.apply()
    }

    final class Probe: NSView {
        var onOutlineView: ((NSOutlineView) -> Void)?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            apply()
        }

        func apply() {
            var view = superview
            while let current = view, !(current is NSTableRowView) { view = current.superview }
            guard let row = view as? NSTableRowView else { return }
            if row.selectionHighlightStyle != .none {
                row.selectionHighlightStyle = .none
            }
            if let outline = row.superview as? NSOutlineView {
                onOutlineView?(outline)
            }
        }
    }
}

/// Detects left-clicks on an already-selected sidebar row so re-clicking the
/// active destination returns it to its root page, matching Windows and Linux.
/// Distinguishes re-clicks from selection switches (by checking `isRowSelected`
/// before `NSOutlineView` handles `leftMouseDown`) and from drag-reordering.
@MainActor
private final class SidebarReclickMonitor: ObservableObject {
    private weak var outlineView: NSOutlineView?
    private weak var router: AppRouter?
    private var monitor: Any?
    private var pendingRow: Int?
    private var pendingDownLocation: NSPoint = .zero
    private var pendingDestination: AppRouter.Destination?

    func attach(outlineView: NSOutlineView, router: AppRouter) {
        self.router = router
        if self.outlineView !== outlineView {
            self.outlineView = outlineView
        }
        guard monitor == nil else { return }
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .leftMouseUp]) { [weak self] event in
            MainActor.assumeIsolated {
                self?.handle(event)
            }
            return event
        }
    }

    private func handle(_ event: NSEvent) {
        guard let outlineView, let router,
              let window = outlineView.window,
              event.window === window,
              window.attachedSheet == nil else {
            pendingRow = nil
            return
        }

        switch event.type {
        case .leftMouseDown:
            pendingRow = nil
            let modifiers = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
            guard modifiers.isEmpty else { return }
            guard let hit = window.contentView?.hitTest(event.locationInWindow),
                  hit.isDescendant(of: outlineView) else { return }
            let point = outlineView.convert(event.locationInWindow, from: nil)
            guard outlineView.visibleRect.contains(point) else { return }
            let row = outlineView.row(at: point)
            guard row >= 0, outlineView.isRowSelected(row) else { return }
            pendingRow = row
            pendingDownLocation = event.locationInWindow
            pendingDestination = router.current

        case .leftMouseUp:
            guard let row = pendingRow, let destination = pendingDestination else { return }
            pendingRow = nil
            pendingDestination = nil
            let dx = event.locationInWindow.x - pendingDownLocation.x
            let dy = event.locationInWindow.y - pendingDownLocation.y
            guard hypot(dx, dy) < 6 else { return }
            guard let hit = window.contentView?.hitTest(event.locationInWindow),
                  hit.isDescendant(of: outlineView) else { return }
            let point = outlineView.convert(event.locationInWindow, from: nil)
            guard outlineView.visibleRect.contains(point),
                  outlineView.row(at: point) == row,
                  outlineView.isRowSelected(row),
                  router.current == destination else { return }
            router.popToRoot()

        default:
            break
        }
    }

    deinit {
        if let monitor { NSEvent.removeMonitor(monitor) }
    }
}
