import AppKit
import SwiftUI

/// Floats the player bar in its own AppKit view, added to the window above the
/// content view. The split view's columns are AppKit views stacked over anything
/// SwiftUI draws on top of them, so a bar floated by SwiftUI let clicks through
/// to the rows beneath and was covered by pushed pages. As a later sibling of
/// the content view, this one is on top for drawing and for clicks alike.
struct FloatingPlayerBar<Content: View>: NSViewRepresentable {
    let height: CGFloat
    let makeContent: () -> Content

    final class Coordinator {
        var bar: NSHostingView<Content>?
        var heightConstraint: NSLayoutConstraint?
        var height: CGFloat
        let makeContent: () -> Content

        init(height: CGFloat, makeContent: @escaping () -> Content) {
            self.height = height
            self.makeContent = makeContent
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(height: height, makeContent: makeContent) }

    func makeNSView(context: Context) -> NSView {
        let anchor = WindowAnchor()
        anchor.onWindow = { [coordinator = context.coordinator] window in
            guard coordinator.bar == nil,
                  let page = window.contentView,
                  let frame = page.superview else { return }
            let bar = NSHostingView(rootView: coordinator.makeContent())
            // The constraints below fix the bar's size. Without this the bar
            // also publishes its SwiftUI min, ideal and max sizes as constraints
            // and re-dirties the window's constraints on every content change,
            // five times a second while the clock ticks.
            bar.sizingOptions = []
            bar.translatesAutoresizingMaskIntoConstraints = false
            frame.addSubview(bar, positioned: .above, relativeTo: page)
            let height = bar.heightAnchor.constraint(equalToConstant: coordinator.height)
            NSLayoutConstraint.activate([
                bar.leadingAnchor.constraint(equalTo: page.leadingAnchor),
                bar.trailingAnchor.constraint(equalTo: page.trailingAnchor),
                bar.bottomAnchor.constraint(equalTo: page.bottomAnchor),
                height,
            ])
            coordinator.bar = bar
            coordinator.heightConstraint = height
        }
        return anchor
    }

    func updateNSView(_ view: NSView, context: Context) {
        context.coordinator.height = height
        if context.coordinator.heightConstraint?.constant != height {
            context.coordinator.heightConstraint?.constant = height
        }
    }

    static func dismantleNSView(_ view: NSView, coordinator: Coordinator) {
        coordinator.bar?.removeFromSuperview()
    }
}

/// Reports the window it lands in.
private final class WindowAnchor: NSView {
    var onWindow: ((NSWindow) -> Void)?

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        if let window { onWindow?(window) }
    }
}
