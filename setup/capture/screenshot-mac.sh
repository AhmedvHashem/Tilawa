#!/usr/bin/env bash
# Builds, opens and captures the macOS app on the current desktop: the display it is on
# (mac-full.png) and the Tilawa window alone (mac-app.png). The workspace runner calls this script.
#
#   ./setup/capture/screenshot-mac.sh [OUT_DIR] [WAIT_SECONDS]
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_dir="$(cd "$script_dir/../.." && pwd)"
out_dir="${1:-$repo_dir/build/screenshots}"
wait="${2:-10}"
app="$repo_dir/Tilawa/macosApp/.build/Tilawa.app"
exe="$app/Contents/MacOS/TilawaMac"

# Check Screen Recording permission up front so screencapture does not prompt or
# silently return a bare desktop without application windows.
has_permission="$(swift -e 'import CoreGraphics; print(CGPreflightScreenCaptureAccess() ? "yes" : "no")')"
if [[ "$has_permission" != "yes" ]]; then
    echo "Grant Screen Recording permission to your terminal/T3 Code in System Settings -> Privacy & Security -> Screen & System Audio Recording." >&2
    exit 1
fi

mkdir -p "$out_dir"
rm -f "$out_dir"/mac-*.png

# Quit any running TilawaMac so only this build's window is open.
pkill -x TilawaMac 2>/dev/null || true
sleep 1

"$repo_dir/setup/dev-mac.sh"

# Let the catalog load, then bring Tilawa to the foreground and let any Space switch settle.
sleep "$wait"
open "$app"
sleep 1.2

# Find Tilawa's main window ID and the bounds of the display it sits on.
win_info="$(swift - "$exe" <<'SWIFT'
import AppKit
import CoreGraphics
import Foundation

guard CommandLine.arguments.count >= 2 else {
    fputs("Missing executable path\n", stderr)
    exit(2)
}
let exePath = URL(fileURLWithPath: CommandLine.arguments[1]).standardizedFileURL.path

func findApp() -> NSRunningApplication? {
    NSWorkspace.shared.runningApplications.first {
        $0.executableURL?.standardizedFileURL.path == exePath
    }
}

var runningApp: NSRunningApplication?
for _ in 0..<20 {
    if let app = findApp() {
        runningApp = app
        break
    }
    Thread.sleep(forTimeInterval: 0.25)
}

guard let app = runningApp else {
    fputs("TilawaMac is not running from \(exePath).\n", stderr)
    exit(1)
}

app.unhide()
app.activate(options: [.activateAllWindows])
Thread.sleep(forTimeInterval: 0.3)

let pid = app.processIdentifier

func findMainWindow(pid: Int32) -> (id: Int, rect: CGRect)? {
    let opts: CGWindowListOption = [.optionOnScreenOnly, .excludeDesktopElements]
    guard let list = CGWindowListCopyWindowInfo(opts, kCGNullWindowID) as? [[String: Any]] else {
        return nil
    }
    var best: (id: Int, rect: CGRect, area: CGFloat)?
    for w in list {
        guard let ownerPid = w[kCGWindowOwnerPID as String] as? Int32, ownerPid == pid,
              let layer = w[kCGWindowLayer as String] as? Int, layer == 0,
              let id = w[kCGWindowNumber as String] as? Int,
              let boundsDict = w[kCGWindowBounds as String] as? NSDictionary,
              let rect = CGRect(dictionaryRepresentation: boundsDict),
              rect.width >= 200, rect.height >= 200 else {
            continue
        }
        let area = rect.width * rect.height
        if best == nil || area > best!.area {
            best = (id, rect, area)
        }
    }
    return best.map { ($0.id, $0.rect) }
}

var found: (id: Int, rect: CGRect)?
for _ in 0..<20 {
    if let win = findMainWindow(pid: pid) {
        found = win
        break
    }
    Thread.sleep(forTimeInterval: 0.25)
}

guard let win = found else {
    fputs("TilawaMac has no visible window on this desktop.\n", stderr)
    exit(1)
}

var count: UInt32 = 0
CGGetActiveDisplayList(0, nil, &count)
var displays = [CGDirectDisplayID](repeating: 0, count: Int(count))
CGGetActiveDisplayList(count, &displays, &count)

var displayBounds = CGDisplayBounds(CGMainDisplayID())
var bestOverlap: CGFloat = -1
for d in displays {
    let bounds = CGDisplayBounds(d)
    let inter = bounds.intersection(win.rect)
    let area = inter.isNull ? 0 : inter.width * inter.height
    if area > bestOverlap {
        bestOverlap = area
        displayBounds = bounds
    }
}

let rectStr = "\(Int(displayBounds.origin.x)),\(Int(displayBounds.origin.y)),\(Int(displayBounds.size.width)),\(Int(displayBounds.size.height))"
print("\(win.id) \(rectStr)")
SWIFT
)"

read -r window_id display_rect <<< "$win_info"

# Retry briefly in case macOS WindowServer is still finishing a Space transition.
captured=false
for _ in 1 2 3; do
    rm -f "$out_dir/mac-full.png" "$out_dir/mac-app.png"
    if screencapture -x -R"$display_rect" "$out_dir/mac-full.png" &&
       screencapture -x -o -l "$window_id" "$out_dir/mac-app.png" &&
       [[ -s "$out_dir/mac-full.png" && -s "$out_dir/mac-app.png" ]]; then
        captured=true
        break
    fi
    sleep 0.6
done

if [[ "$captured" != true ]]; then
    echo "macOS screenshot capture failed after 3 attempts." >&2
    exit 1
fi

echo "Wrote $out_dir/mac-full.png and $out_dir/mac-app.png"
