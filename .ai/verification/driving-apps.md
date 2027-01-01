# Driving the desktop apps for live checks

How to drive Tilawa on macOS, Windows and Linux from macOS to check live behavior such as the queue and playback. The core saves the play queue in `queue.json` beside `sessions.json`, and launch restores the newest unfinished session. A relaunch check can seed both files in an isolated profile instead of building a queue through the UI.

## Safety rules

- **Match controls by exact name.** Star buttons carry the reciter's name ("Remove from Favorites · Abdul Basit Abdul Samad" on Linux, "Remove X from Favorites" on Windows), so a substring match on a reciter name can press the star and change the user's library. Use `name == "Abdul Basit Abdul Samad"`. On Windows go to Reciters first, because Home lists no reciter cards above the fold.
- **Bind the harness to the PID it launched** and abort if any other `TilawaWindows` is running. Another agent running `python3 setup/workspace.py screenshots` can quit the QA instance and open the real-profile build mid-run, which once made scripted steps remove a real History entry.
- **Back up and restore real-profile files** that an isolated run still touches (see Windows below).
- **Restore macOS preferences after UI automation.** `defaults import com.hashem.Tilawa <plist>` exits 0 but changes nothing, and the sandboxed Bash tool cannot write prefs through `cfprefsd`. Write `AppleLanguages` (as an array), `accent` and `appearance` back with `defaults write` outside the sandbox, then `defaults read` them to confirm. Benches that switch to Arabic and cycle accents otherwise leave the user's real app changed.

## macOS

- `osascript` System Events works on process `TilawaMac`. Menu items: Playback › Show Queue, Next Surah, Previous Surah.
- AXPress on cards does nothing. Click by coordinates with a small CGEvent Swift helper, and use `screencapture -R` to find the targets.
- `CFFIXED_USER_HOME` moves the core's documents but not UserDefaults: `LanguageChoice.applyAtLaunch` still rewrites `AppleTextDirection` and `AppleLocale` in the real domain (harmless, recomputed every launch). Pass the language as `--args -AppleLanguages '(ar)'`, which is not persisted.
- With a locked screen, `ImageRenderer` of the real component in a forced `layoutDirection` proves RTL rendering, where `cacheDisplay` drops glass areas like the player bar.

## Windows (`hashem-windows`)

SSH runs in Session 0, so UI Automation (PowerShell `UIAutomationClient`) must run as an Interactive scheduled task, the same way `setup/capture/screenshot-windows.ps1` does. Pass the steps in a file, not inline, because quoting drops commas. Capture with `screenshot-windows.ps1 -Capture -OutDir … -CaptureExe …`.

- Useful names: `test, 4` (collection ListItem), `Play All`, `Play <Surah>`, `Next Surah (Ctrl+Right)`, `Pause (Space)`, `Clear Upcoming Queue`, `Queue actions for <Surah>` then `Remove from Queue`, and the queue toggle (AutomationId `Toggle`).
- With the queue open, `Play <Surah>` finds the queue's row first. Use `Play All` to start a queue from the page. A fresh launch opens Home, so press `test, 4` before `Play All`.
- Row `More actions` flyouts open on a real click, not UIA Invoke. Retry the click, because the first one sometimes only activates the window. Add a type filter (`Name@Button`), since tooltips and the queue's Listening Now card reuse the same names. Rows under the player bar are reported as on screen but can't be clicked.
- The tray's Win32 menu (`#32768`) exposes no items to UIA. Post the callback message (0x8001, lParam 0x7B) to open it, then send `{DOWN}{ENTER}` for Open Tilawa or `{UP}{ENTER}` for Quit Tilawa.
- PowerShell's UIA client sometimes crashes while a flyout closes. Treat a log with no final line as a crash and resume after the last logged step.
- A copy of the build in another folder once drew an all-black window. Run the Debug executable from the build output directory for the current worktree.
- Another task's screenshot run closes every open Tilawa. Hold its lock for the length of a run: the first byte of `%USERPROFILE%\.tilawa-build\desktop.lock` (`FileStream.Lock(0, 1)`).
- **Isolated runs:** setting `LOCALAPPDATA`/`APPDATA` before launch moves only the Kotlin core's data (sessions, collections). .NET `GetFolderPath` ignores the variables, so `windows-preferences.json`, `windows.log` and the artwork cache still land in the real `%LOCALAPPDATA%\Tilawa`. Back those up and restore them. For an Arabic run, write `"Language":"ar"` just before launch and restore right after, because the app reads it only at startup.
- The host keeps daily Volume Shadow Copies (`Get-CimInstance Win32_ShadowCopy`; SSH is elevated). Mount one with `mklink /d <dir> \\?\GLOBALROOT\Device\HarddiskVolumeShadowCopyN\` to restore a real file byte for byte, then `rmdir` the link.

## Linux (`hashem-ubuntu`)

- Use Python AT-SPI with the session environment from `systemctl --user show-environment`.
- Playback goes through MPRIS `org.mpris.MediaPlayer2.com.hashem.Tilawa` (Next, Pause).
- **The installed Flatpak ignores `--env=XDG_*_HOME` overrides** and always uses `~/.var/app/com.hashem.Tilawa`. A run meant to be isolated once replaced the real `queue.json` there. Back that folder up before any Flatpak run that plays audio.
- A native build takes private `XDG_*_HOME` dirs on the signed-in desktop. Check `flatpak ps` first: `pkill -x TilawaLinux` also ends the installed Flatpak, and a second instance only activates the first.
- AT-SPI actions skip focus, so they hide focus bugs. For a real click, read the position from a window capture and click through Mutter RemoteDesktop: `WINDOW` extents drift a few pixels per nesting level (33 px inside a reciter page's list).
- **Isolated runs** (Xvfb in `dbus-run-session`, private HOME/XDG dirs):
  - AT-SPI's synthesized keyboard and mouse never reach that Xvfb. Drive input with XTest through ctypes (`libXtst.so.6`); there is no xdotool or python-xlib.
  - GTK 4 reports `SCREEN` extents as 0,0. Use `WINDOW` coordinates, which match screen coordinates only for the main window. Popover items are relative to the popover, so pick them with arrow keys.
  - A `GtkMenuButton` is a `[button]` with no action, wrapping a `[toggle button]` that has one.
  - Rows below the fold aren't SHOWING, so scroll the page's scrollbar first.
  - In Arabic (RTL) without a window manager, GTK puts the window at x = -1199, which captures as all black. Move it with `XMoveWindow`.
  - gdbus prints a title that contains `'` in double quotes.

## Accessibility actions skip focus

AT-SPI `do_action` presses a button without focusing it, and GTK 4 refuses AT-SPI `grab_focus`. UIA `Invoke` does focus a WinUI button (seen 2026-12-28), so it moves the focus a check set beforehand. Bugs that follow a real click, such as GTK re-anchoring a list on the clicked row, need real input:

- **Linux:** Mutter RemoteDesktop pointer clicks, with the window origin from `capture_window_and_origin(find_origin=True)` added to AT-SPI window coordinates.
- **Windows:** call `SetProcessDPIAware`, then `SetCursorPos`, a few relative `mouse_event` moves (without them the click is lost), and then down and up.

## When captures lie

- On Windows, the screenshot runner once returned a stale early frame (no Home sections, empty player) and later only all-black frames while the app ran fine. Confirm what is on screen with a UIA dump (`AutomationElement.FindAll` on the main window, run as an Interactive task) before calling a UI bug.
- On macOS 26 and later, `cacheDisplay` leaves the sidebar and the inspector blank, because both are glass. From the same temporary hook, call `CGWindowListCreateImage(.null, 8, windowNumber, 1)` through `dlsym` instead: an app may always picture its own window, glass included, without Screen Recording permission. `open` the app once; a second `open` creates a second window, and each window's root view runs the hook.
- On a locked Mac, `screencapture` fails ("could not create image from rect"). A temporary hook that renders the window with `cacheDisplay` to a PNG path from an env var works: `open -n --env VAR=path app`, then `open app` again, because the reopen event creates the window. Delete the hook afterwards.

## One-frame jumps

- **Linux:** record the window with Mutter `RecordWindow` and `gst-launch-1.0 -e pipewiresrc ! videoconvert ! x264enc quantizer=0 pass=quant ! matroskamux`. Mutter sends a frame only when the window redraws, so each extracted frame is one that was drawn. Start gst with its stdio detached, or ssh waits on it. In that video the window sits at (25, 25), wherever it is on screen. A GTK tick-callback log missed a jump this video caught.
- **macOS:** a `screencapture -v` video (about 34 fps) misses them. Log an AppKit view's window position on every display tick (`NSView.displayLink`, a temporary debug hook) and launch with `open -n … --stderr <file>`. SwiftUI's `onGeometryChange` values arrive after the frame, so they are not proof of what was drawn.
