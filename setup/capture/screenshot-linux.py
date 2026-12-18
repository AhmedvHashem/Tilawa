#!/usr/bin/env python3
"""Opens the Linux build on the Ubuntu desktop and captures it, for review over SSH.

An SSH session has no display, so this joins the signed-in GNOME session: it takes the session's
environment from the systemd user manager, then builds and launches through dev-linux.sh. It writes
linux-full.png, through the screenshot portal, and linux-app.png, from Mutter's screencast of the
focused window, which is Tilawa just after launch. The workspace runner calls this script.

    screenshot-linux.py OUT_DIR [WAIT_SECONDS]
"""
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from urllib.parse import unquote, urlparse

import gi

gi.require_version("Gio", "2.0")
gi.require_version("GdkPixbuf", "2.0")
from gi.repository import GdkPixbuf, Gio, GLib

out = Path(sys.argv[1])
wait = float(sys.argv[2]) if len(sys.argv) > 2 else 10
repo = Path(__file__).resolve().parents[2]

# The desktop session's display and bus, as a launcher inside that session has them.
environment = subprocess.run(["systemctl", "--user", "show-environment"],
                             capture_output=True, text=True, check=True).stdout
for line in environment.splitlines():
    key, _, value = line.partition("=")
    if key in ("WAYLAND_DISPLAY", "DISPLAY", "DBUS_SESSION_BUS_ADDRESS", "XDG_CURRENT_DESKTOP"):
        os.environ[key] = value

bus = Gio.bus_get_sync(Gio.BusType.SESSION)


def call(name, path, interface, method, args=None, timeout=10000):
    return bus.call_sync(name, path, interface, method, args, None, Gio.DBusCallFlags.NONE,
                         timeout, None).unpack()


def wait_for_signal(name, interface, signal, path, start):
    """Subscribes to one signal, runs start(), and returns the signal's arguments, or None."""
    loop = GLib.MainLoop()
    received = []

    def handler(*args):
        received.append(args[5].unpack())
        loop.quit()

    subscription = bus.signal_subscribe(name, interface, signal, path, None,
                                        Gio.DBusSignalFlags.NONE, handler)
    start()
    GLib.timeout_add_seconds(20, loop.quit)
    loop.run()
    bus.signal_unsubscribe(subscription)
    return received[0] if received else None


def screen_permission_granted():
    # Without the grant the portal asks on the remote screen and this script would hang.
    try:
        permissions, _ = call("org.freedesktop.impl.portal.PermissionStore",
                              "/org/freedesktop/impl/portal/PermissionStore",
                              "org.freedesktop.impl.portal.PermissionStore", "Lookup",
                              GLib.Variant("(ss)", ("screenshot", "screenshot")))
    except GLib.Error:
        return False
    return permissions.get("") == ["yes"]


def capture_screen(path):
    token = f"tilawa{os.getpid()}"
    sender = bus.get_unique_name()[1:].replace(".", "_")
    request = f"/org/freedesktop/portal/desktop/request/{sender}/{token}"
    options = {"handle_token": GLib.Variant("s", token), "interactive": GLib.Variant("b", False)}
    response = wait_for_signal(
        "org.freedesktop.portal.Desktop", "org.freedesktop.portal.Request", "Response", request,
        lambda: call("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop",
                     "org.freedesktop.portal.Screenshot", "Screenshot",
                     GLib.Variant("(sa{sv})", ("", options))))
    if not response or response[0] != 0:
        sys.exit(f"The screenshot portal returned {response}.")
    shutil.move(unquote(urlparse(response[1]["uri"]).path), path)


def capture_focused_window(path):
    screencast = "org.gnome.Mutter.ScreenCast"
    (session,) = call(screencast, "/org/gnome/Mutter/ScreenCast", screencast, "CreateSession",
                      GLib.Variant("(a{sv})", ({},)))
    # Without a window-id, Mutter records the focused window.
    (stream,) = call(screencast, session, f"{screencast}.Session", "RecordWindow",
                     GLib.Variant("(a{sv})", ({"cursor-mode": GLib.Variant("u", 0)},)))
    try:
        node = wait_for_signal(screencast, f"{screencast}.Stream", "PipeWireStreamAdded", stream,
                               lambda: call(screencast, session, f"{screencast}.Session", "Start"))
        if not node:
            sys.exit("Mutter did not start the window stream.")
        with tempfile.TemporaryDirectory() as frames:
            frame = Path(frames, "frame.png")
            subprocess.run(["gst-launch-1.0", "-q", "pipewiresrc", f"path={node[0]}", "num-buffers=1",
                            "!", "videoconvert", "!", "pngenc", "!", "filesink", f"location={frame}"],
                           check=True, timeout=30)
            crop_to_window(frame, path)
    finally:
        call(screencast, session, f"{screencast}.Session", "Stop")


def crop_to_window(frame, path):
    """Mutter sends the window, inside its shadow, in a screen-sized transparent frame."""
    image = GdkPixbuf.Pixbuf.new_from_file(str(frame))
    width, stride, pixels = image.get_width(), image.get_rowstride(), image.get_pixels()
    rows, left, right = [], width, -1
    for y in range(image.get_height()):
        # The window body is opaque; its shadow and the rest of the frame are not.
        alpha = pixels[y * stride + 3:y * stride + width * 4:4]
        first = alpha.find(255)
        if first >= 0:
            rows.append(y)
            left, right = min(left, first), max(right, alpha.rfind(255))
    if not rows:
        sys.exit("The window frame was empty.")
    image.new_subpixbuf(left, rows[0], right - left + 1, rows[-1] - rows[0] + 1).savev(str(path), "png", [], [])


if not screen_permission_granted():
    sys.exit("Grant the screenshot portal to unsandboxed callers once, as setup/SETUP.md describes.")
out.mkdir(parents=True, exist_ok=True)
for old in out.glob("linux-*.png"):
    old.unlink()
# One instance: a running build would only present its own window.
subprocess.run(["pkill", "-x", "TilawaLinux"])
time.sleep(1)
subprocess.run([repo / "setup" / "dev-linux.sh"], check=True)
time.sleep(wait)
capture_screen(out / "linux-full.png")
capture_focused_window(out / "linux-app.png")
print(f"Wrote {out}/linux-full.png and {out}/linux-app.png")
