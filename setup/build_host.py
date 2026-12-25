"""Runs locally or on the target via SSH stdin, including before the first sync."""
import os
import re
import shutil
import subprocess
import sys
import time
from contextlib import contextmanager
from pathlib import Path

HOST = {"darwin": "mac", "win32": "windows", "linux": "linux"}[sys.platform]
BASE = Path.home() / ".tilawa-build"


@contextmanager
def lock(name):
    """OS releases the lock even if the process is interrupted."""
    BASE.mkdir(exist_ok=True)
    with (BASE / (name + ".lock")).open("a+b") as handle:
        if os.name == "nt":
            import msvcrt
            handle.seek(0)
            while True:
                try:
                    msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except PermissionError:
                    time.sleep(0.5)
        else:
            import fcntl
            fcntl.flock(handle, fcntl.LOCK_EX)
        yield


def mirror(key, action):
    if not re.fullmatch(r"(mac|linux|windows)-[0-9a-f]{16}", key):
        raise ValueError("Invalid workspace key")
    folder = BASE / key
    marker = folder / ".owner"
    source = folder / "src"
    if folder.resolve() != BASE.resolve() / key or source.resolve() != BASE.resolve() / key / "src":
        raise ValueError("Refusing redirected build path")
    if not folder.exists():
        if action == "remove":
            return
        if action != "prepare":
            raise ValueError("Missing build directory")
        folder.mkdir(parents=True)
        marker.write_text(key)
    if marker.read_text() != key or (source / ".git").exists() or (folder / ".git").exists():
        raise ValueError("Refusing unmanaged build directory")
    if action == "remove":
        # Leave the ownership marker in place if a running app locks a file.
        if source.exists():
            shutil.rmtree(source)
        marker.unlink()
        folder.rmdir()
    elif action == "prepare":
        print(source.as_posix())
    else:
        return source


def run(root, action, flags):
    os.chdir(root)
    # A machine-wide override would evict another worktree's fixed-version package.
    os.environ["NUGET_PACKAGES"] = str(root / "Tilawa/build/nuget-packages")
    ps = ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File"]
    if action == "screenshots":
        out = root / "build/screenshots"
        seconds, = flags
        commands = {
            "windows": ps + ["setup/capture/screenshot-windows.ps1", "-Wait", seconds],
            "linux": ["/usr/bin/python3", "setup/capture/screenshot-linux.py", out, seconds],
            "mac": ["bash", "setup/capture/screenshot-mac.sh", out, seconds],
        }
        with lock("desktop"):
            subprocess.run(commands[HOST], check=True)
        return

    if "--release-core" in flags:
        os.environ["TILAWA_RELEASE"] = "true"
        flags = ["--core", *(f for f in flags if f not in ("--release-core", "--core"))]
    if HOST == "windows":
        options = {"--core": "-Core", "--smoke": "-Smoke", "--no-test": "-NoTest"}
        command = ps + ["setup/dev-win.ps1", "-BuildOnly", *(options[f] for f in flags)]
    else:
        command = ["bash", f"setup/dev-{HOST}.sh", *flags]
        # dev-mac.sh gives --build-only precedence over --smoke.
        if "--smoke" not in flags or HOST == "linux":
            command.append("--build-only")
    if "--flatpak" in flags or "--flatpak-smoke" in flags:
        # Both install the same user-wide Flatpak ID.
        with lock("desktop"):
            subprocess.run(command, check=True)
    else:
        subprocess.run(command, check=True)


def main(target, key, action, *flags):
    if target != HOST:
        raise ValueError(f"Expected {target}, connected to {HOST}")
    with lock(key):
        root = mirror(key, action)
        if root is None:
            return
        # NTFS sources do not carry POSIX executable bits.
        if HOST != "windows" and key.startswith("windows-"):
            for path in [root / "Tilawa/kotlin", *root.glob("setup/**/*.sh"),
                         *root.glob("Tilawa/linuxApp/flatpak/*.sh")]:
                path.chmod(path.stat().st_mode | 0o100)
        run(root, action, flags)


if __name__ == "__main__":
    if sys.argv[1] == "local":
        run(Path(__file__).resolve().parents[1], sys.argv[2], sys.argv[3:])
    else:
        main(*sys.argv[1:])
