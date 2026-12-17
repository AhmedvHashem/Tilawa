import XCTest

final class MobileJourneyUITests: XCTestCase {
    override func setUpWithError() throws {
        continueAfterFailure = false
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
