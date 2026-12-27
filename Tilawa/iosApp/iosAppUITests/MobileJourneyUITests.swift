import XCTest

final class MobileJourneyUITests: XCTestCase {
    override func setUpWithError() throws {
        continueAfterFailure = false
    }

    private func launchRowFixture() -> XCUIApplication {
        let app = XCUIApplication()
        app.launchEnvironment["TILAWA_TEST_ISOLATION_ID"] = UUID().uuidString
        app.launchEnvironment["TILAWA_TEST_LOCAL_FIXTURE"] = "1"
        app.launchEnvironment["TILAWA_TEST_ROW_PREVIEWS"] = "1"
        app.launchArguments = ["-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
        app.launch()
        return app
    }

    func testSwipeRemoval() {
        let app = launchRowFixture()

        func swipe(_ row: XCUIElement, action: String, screen: String) {
            XCTAssertTrue(row.waitForExistence(timeout: 10))
            let start = row.coordinate(withNormalizedOffset: CGVector(dx: 0.8, dy: 0.5))
            start.press(forDuration: 0.05, thenDragTo: start.withOffset(CGVector(dx: -105, dy: 0)))
            let remove = app.buttons[action].firstMatch
            XCTAssertTrue(remove.waitForExistence(timeout: 3))
            let shot = XCTAttachment(screenshot: app.screenshot())
            shot.name = screen
            shot.lifetime = .keepAlways
            add(shot)
            remove.tap()
            if action == "Delete" {
                app.buttons["Delete Collection"].firstMatch.tap()
            }
            XCTAssertTrue(row.waitForNonExistence(timeout: 3))
        }

        app.buttons["History"].firstMatch.tap()
        swipe(app.buttons["surah_row_2"].firstMatch, action: "Remove", screen: "History")
        app.tabBars.buttons["Library"].tap()
        let morning = app.cells.containing(NSPredicate(format: "label BEGINSWITH 'Morning'")).firstMatch
        swipe(morning, action: "Delete", screen: "Library")
        app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Favorites'")).firstMatch.tap()
        swipe(app.buttons["surah_row_2"].firstMatch, action: "Remove", screen: "Favorites")
    }

    func testRowPreviews() {
        let app = launchRowFixture()

        func capture(_ name: String) {
            let shot = XCTAttachment(screenshot: app.screenshot())
            shot.name = name
            shot.lifetime = .keepAlways
            add(shot)
        }

        /// Taps outside the open context menu until `item` is gone. A slow simulator can drop the tap, so the
        /// second try uses another empty spot.
        func dismissMenu(showing item: XCUIElement) {
            for spot in [CGVector(dx: 0.92, dy: 0.85), CGVector(dx: 0.5, dy: 0.08), CGVector(dx: 0.92, dy: 0.85)]
            where item.exists {
                app.coordinate(withNormalizedOffset: spot).tap()
                _ = item.waitForNonExistence(timeout: 3)
            }
        }

        func preview(_ name: String) {
            let row = app.buttons["surah_row_2"].firstMatch
            XCTAssertTrue(row.waitForExistence(timeout: 12))
            row.press(forDuration: 0.9)
            let playNext = app.buttons["Play Next"].firstMatch
            XCTAssertTrue(playNext.waitForExistence(timeout: 3))
            capture(name)
            dismissMenu(showing: playNext)
        }

        preview("Home")
        app.buttons["History"].firstMatch.tap()
        preview("History")
        app.tabBars.buttons["Library"].tap()
        func collection(_ title: String) -> XCUIElement {
            app.cells.containing(NSPredicate(format: "label BEGINSWITH %@", title)).firstMatch
        }
        let morning = collection("Morning")
        let evening = collection("Evening")
        XCTAssertTrue(morning.waitForExistence(timeout: 5))
        XCTAssertTrue(evening.exists)
        let wasFirst = morning.frame.midY < evening.frame.midY
        let upper = wasFirst ? morning : evening
        let lower = wasFirst ? evening : morning
        lower.press(forDuration: 0.9)
        let rename = app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Rename'")).firstMatch
        XCTAssertTrue(rename.waitForExistence(timeout: 3))
        capture("Library")
        dismissMenu(showing: rename)
        app.buttons["Edit"].firstMatch.tap()
        func dragHandle(_ source: XCUIElement, past target: XCUIElement) {
            // Hold until the row's context menu has settled, then cross the target's midpoint: the drag takes over
            // from the menu. A slow simulator loses a move that starts while the menu is still opening.
            let start = source.coordinate(withNormalizedOffset: CGVector(dx: 1, dy: 0.5))
                .withOffset(CGVector(dx: -30, dy: 0))
            let dropY: CGFloat = source.frame.midY < target.frame.midY ? 0.75 : 0.25
            let end = target.coordinate(withNormalizedOffset: CGVector(dx: 1, dy: dropY))
                .withOffset(CGVector(dx: -30, dy: 0))
            start.press(forDuration: 2.5, thenDragTo: end, withVelocity: .slow, thenHoldForDuration: 1)
        }
        dragHandle(lower, past: upper)
        app.buttons["Done"].firstMatch.tap()
        XCTAssertLessThan(lower.frame.midY, upper.frame.midY)
        capture("LibraryReordered")

        app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Favorites'")).firstMatch.tap()
        preview("Favorites")
        app.buttons["Edit"].firstMatch.tap()
        capture("Editing")
        let first = app.buttons["surah_row_2"].firstMatch
        let second = app.buttons["surah_row_1"].firstMatch
        func cell(_ row: XCUIElement) -> XCUIElement {
            app.cells.containing(.button, identifier: row.identifier).firstMatch
        }
        dragHandle(cell(first), past: cell(second))
        XCTAssertGreaterThan(first.frame.midY, second.frame.midY)
        capture("Reordered")
        app.buttons["Done"].firstMatch.tap()
        // Start moving after the row lifts and before a long press opens its context menu. A slow simulator can
        // miss that window, so try again.
        for _ in 0..<3 where first.frame.midY > second.frame.midY {
            first.press(forDuration: 0.5, thenDragTo: second)
        }
        XCTAssertLessThan(first.frame.midY, second.frame.midY)
    }

    func testPrimaryMobileJourneyAndRetryAndRelaunchResume() {
        let isolationID = UUID().uuidString
        let app = XCUIApplication()
        app.launchEnvironment["TILAWA_TEST_ISOLATION_ID"] = isolationID
        app.launchEnvironment["TILAWA_TEST_LOCAL_FIXTURE"] = "1"
        app.launchArguments = ["-AppleLanguages", "(en)", "-AppleLocale", "en_US", "-tilawa-fail-next-stream"]
        app.launch()

        // Navigate to Reciters tab
        let recitersTab = app.tabBars.buttons["Reciters"]
        XCTAssertTrue(recitersTab.waitForExistence(timeout: 15))
        recitersTab.tap()

        // Search for Abdul Basit in the deterministic local catalog
        let searchField = app.searchFields.firstMatch
        if !searchField.waitForExistence(timeout: 3) {
            app.swipeDown()
        }
        XCTAssertTrue(searchField.waitForExistence(timeout: 15))
        searchField.tap()
        searchField.typeText("Basit")

        let basitCard = app.buttons.matching(NSPredicate(format: "identifier BEGINSWITH %@ AND label CONTAINS %@", "reciter_card_", "Abdul Basit")).firstMatch
        XCTAssertTrue(basitCard.waitForExistence(timeout: 15))
        basitCard.tap()

        // Reciter Detail shows Start button & Al-Fatihah row
        let startButton = app.buttons["reciter_detail_start"]
        XCTAssertTrue(startButton.waitForExistence(timeout: 15))

        let fatihahRow = app.buttons["surah_row_1"].firstMatch
        XCTAssertTrue(fatihahRow.waitForExistence(timeout: 10))
        fatihahRow.tap()

        // Injected first stream failure surfaces Retry; tapping Retry reaches observed Playing state
        let playPauseButton = app.buttons["mini_player_play_pause"]
        XCTAssertTrue(playPauseButton.waitForExistence(timeout: 10))
        wait(for: [expectation(for: NSPredicate(format: "label == %@", "Retry"), evaluatedWith: playPauseButton)], timeout: 10)

        playPauseButton.tap()
        wait(for: [expectation(for: NSPredicate(format: "value == %@", "Playing"), evaluatedWith: playPauseButton)], timeout: 15)

        // Navigate to Library while playback continues
        let libraryTab = app.tabBars.buttons["Library"]
        XCTAssertTrue(libraryTab.waitForExistence(timeout: 5))
        libraryTab.tap()
        XCTAssertTrue(app.navigationBars["Library"].waitForExistence(timeout: 5))

        let miniOpen = app.buttons["mini_player_open"]
        XCTAssertTrue(miniOpen.exists)
        XCTAssertTrue(miniOpen.label.contains("Al-Fatihah"))
        XCTAssertEqual(playPauseButton.value as? String, "Playing")

        // Swipe Now Playing up out of the mini player, open the queue in place, then return to the player
        miniOpen.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5))
            .press(forDuration: 0.05, thenDragTo: app.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.25)))
        let queueButton = app.buttons["now_playing_queue_button"]
        XCTAssertTrue(queueButton.waitForExistence(timeout: 10))
        queueButton.tap()
        let queueHeader = app.buttons["now_playing_queue_header"]
        wait(for: [expectation(for: NSPredicate(format: "hittable == true"), evaluatedWith: queueHeader)], timeout: 5)
        queueHeader.tap()
        wait(for: [expectation(for: NSPredicate(format: "hittable == true"), evaluatedWith: queueButton)], timeout: 5)

        // Drag the seekbar forward on the 3-minute fixture WAV and verify playback actually seeks past 0:10
        let scrubber = app.otherElements["now_playing_scrubber"]
        XCTAssertTrue(scrubber.waitForExistence(timeout: 5))
        let dragStart = scrubber.coordinate(withNormalizedOffset: CGVector(dx: 0.15, dy: 0.5))
        let dragEnd = scrubber.coordinate(withNormalizedOffset: CGVector(dx: 0.55, dy: 0.5))
        dragStart.press(forDuration: 0.05, thenDragTo: dragEnd)
        wait(
            for: [expectation(for: NSPredicate(format: "value MATCHES %@", "0:[1-5][0-9]|[12]:[0-5][0-9]"), evaluatedWith: scrubber)],
            timeout: 10
        )

        // Dismiss Now Playing and pause explicitly so the seeked session saves cleanly
        let dismissNowPlaying = app.buttons["Dismiss Now Playing"]
        XCTAssertTrue(dismissNowPlaying.waitForExistence(timeout: 5))
        dismissNowPlaying.tap()

        XCTAssertTrue(playPauseButton.waitForExistence(timeout: 5))
        XCTAssertEqual(playPauseButton.value as? String, "Playing")
        playPauseButton.tap()
        wait(for: [expectation(for: NSPredicate(format: "value == %@", "Paused"), evaluatedWith: playPauseButton)], timeout: 10)

        // Verify elapsed time advanced past 0:00 before termination
        XCTAssertFalse(miniOpen.label.contains("0:00 /"), "Expected non-zero playback position before termination, got: \(miniOpen.label)")

        // Terminate & relaunch against the same isolated test directory (without touching user data)
        app.terminate()
        app.launchArguments = ["-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
        app.launch()

        let restoredMini = app.buttons["mini_player_open"]
        XCTAssertTrue(restoredMini.waitForExistence(timeout: 15))
        wait(for: [expectation(for: NSPredicate(format: "label CONTAINS %@", "Al-Fatihah"), evaluatedWith: restoredMini)], timeout: 15)
        XCTAssertFalse(restoredMini.label.contains("0:00 /"), "Expected restored non-zero position after relaunch, got: \(restoredMini.label)")

        let restoredPlayPause = app.buttons["mini_player_play_pause"]
        XCTAssertTrue(restoredPlayPause.waitForExistence(timeout: 10))
        wait(for: [expectation(for: NSPredicate(format: "value == %@", "Paused"), evaluatedWith: restoredPlayPause)], timeout: 10)

        // The restored mini player swipes Now Playing up on the launch tab, without visiting another tab first
        restoredMini.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5))
            .press(forDuration: 0.05, thenDragTo: app.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.25)))
        XCTAssertTrue(app.buttons["now_playing_queue_button"].waitForExistence(timeout: 5))
    }
}
