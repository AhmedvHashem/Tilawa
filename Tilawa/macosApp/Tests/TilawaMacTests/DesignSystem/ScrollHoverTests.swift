import SwiftUI
@testable import TilawaMac
import XCTest

@MainActor
final class ScrollHoverTests: XCTestCase {
    func testMotionClearsHoverAndRestoresOnlyTheLastTarget() async {
        let scope = ScrollHover()
        let first = UUID(), last = UUID()
        var a = false, b = false
        let restored = expectation(description: "Restored the control under the pointer")
        let firstHover = Binding(get: { a }, set: { a = $0 })
        let lastHover = Binding(get: { b }, set: {
            b = $0
            if b { restored.fulfill() }
        })

        scope.track(first, inside: true, hover: firstHover)
        XCTAssertTrue(a)
        scope.moved()
        XCTAssertFalse(a)
        scope.track(first, inside: false, hover: firstHover)
        scope.track(last, inside: true, hover: lastHover)
        scope.moved()
        XCTAssertFalse(b)

        await fulfillment(of: [restored], timeout: 2)
        XCTAssertFalse(a)
        XCTAssertTrue(b)
        scope.track(last, inside: false, hover: lastHover)
        XCTAssertFalse(b)
    }

    func testMotionInQueueLeavesPageHoverAlone() {
        let page = ScrollHover(), queue = ScrollHover()
        var isHovered = false
        page.track(UUID(), inside: true, hover: Binding(get: { isHovered }, set: { isHovered = $0 }))
        queue.moved()
        XCTAssertTrue(isHovered)
    }
}
