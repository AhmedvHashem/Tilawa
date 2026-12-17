# Android emulator testing

Use a connected physical device first (see [AGENTS.md](../../AGENTS.md#verification)). When none is connected:

- **Prefer `Pixel_Tablet`.** It has a 10 GB data partition. The `Pixel_Phone` AVD (`~/.android/avd/Pixel_10.avd`) had under 400 MB free on 2026-12-16, and the 62 MB debug APK failed with `INSUFFICIENT_STORAGE`. The space held other projects' app data, so don't clear it without asking. Host disk was also tight, so don't create new AVDs.
- **Boot headless:** `emulator -avd Pixel_Tablet -no-window -no-snapshot-save -no-audio -no-boot-anim -port 5556`.
- **Install and test:** `adb install -r -t` keeps app data. Run tests with `adb shell am instrument -w -e class …`. Avoid Gradle `connected*` tests, because their teardown uninstalls the app.

## Checking Compose animations

Headless `screenrecord` gives only about 3 fps, which can't show animations. Add a temporary test to `MobileJourneyUiTest` instead:

1. Reuse its fixture setup, which forces a 412×850 dp phone size.
2. Set `mainClock.autoAdvance = false`, step with `advanceTimeBy`, and save each frame with `onRoot().captureToImage()` to `cacheDir/frames`.
3. Pull the frames with `adb exec-out run-as com.hashem.tilawa sh -c 'cd cache/frames && tar cf - .'`.

## Compact (landscape) layout

`DeviceConfigurationOverride.ForcedSize` does not change `LocalConfiguration`. To reach the compact layout in a test, also provide a `LocalConfiguration` with a small `screenHeightDp`.
