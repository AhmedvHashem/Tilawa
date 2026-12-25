#!/usr/bin/env python3
"""Build this checkout on any desktop. See setup/SETUP.md."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import time

import build_host as worker

ROOT = Path(__file__).resolve().parents[1]
HOST = worker.HOST
TARGETS = ("mac", "windows", "linux")
CONFIG = Path.home() / ".config/tilawa/hosts.json"
LABEL = "tilawa=worktree"
MUTAGEN = shutil.which("mutagen") or str(Path.home() / ".local/bin" /
                                        ("mutagen.exe" if HOST == "windows" else "mutagen"))
# Windows OpenSSH can hang before connecting when run with redirected pipes.
# Use Git for Windows' client for both Mutagen and direct SSH when available.
SSH, SCP = "ssh", "scp"
if HOST == "windows":
    git_bin = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/usr/bin"
    if (git_bin / "ssh.exe").exists():
        SSH, SCP = str(git_bin / "ssh.exe"), str(git_bin / "scp.exe")
        os.environ.setdefault("MUTAGEN_SSH_PATH", str(git_bin))

# Only the three build input trees. Include .git files from linked worktrees in
# the exclusions too, since --ignore-vcs alone only handles directories.
IGNORE = [
    "/*", "!/Tilawa/", "!/design/", "!/setup/", ".git", ".gitignore", "local.properties", "keystore.properties",
    ".env*", "*.pfx", "*.p12", "*.pem", "*.keystore", "*.jks", "*.key", "*.mobileprovision",
    ".gradle/", ".kotlin/", ".build/", ".swiftpm/", "build/", "bin/", "obj/", ".cxx/",
    ".idea/", ".vs/", ".vscode/", ".claude/", ".codex/", "xcuserdata/", "__pycache__/",
    ".DS_Store", "*.app/", "*.dc.html", "_runtime/", "/design/explorations/",
]


def key_for(root):
    identity = socket.gethostname() + "\0" + os.path.normcase(str(root))
    return HOST + "-" + hashlib.sha256(identity.encode()).hexdigest()[:16]


def alias(target):
    config = json.loads(CONFIG.read_text(encoding="utf-8-sig")) if CONFIG.exists() else {}
    host = config.get(target, "tilawa-" + target)
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*", host):
        raise ValueError(f"Expected SSH alias for {target} in {CONFIG}")
    return host


def sync(*args):
    return subprocess.check_output([MUTAGEN, "sync", *args], timeout=180, encoding="utf-8")


def sessions():
    return json.loads(sync("list", "--label-selector", LABEL, "--template", "{{ json . }}")) or []


def remote(host, target, key, action, *flags):
    # No checkout paths or user-provided shell fragments in the SSH command.
    python = "python" if target == "windows" else "python3"
    return [SSH, "-oBatchMode=yes", "-oConnectTimeout=10", host,
            python, "-", target, key, action, *flags]


def manage(host, target, key, action):
    return subprocess.check_output(remote(host, target, key, action),
                                   input=Path(worker.__file__).read_bytes(), timeout=90).decode().strip()


def check_sync(session):
    for endpoint in (session, session["alpha"], session["beta"]):
        for field in ("lastError", "conflicts", "scanProblems", "transitionProblems"):
            if endpoint.get(field):
                raise RuntimeError(f"Sync {field}: {endpoint[field]}")
    if session["paused"] or not connected(session):
        raise RuntimeError("Sync is paused or disconnected")


def connected(session):
    return all(session[p]["connected"] for p in ("alpha", "beta"))


def prepare(target, host, key):
    name = f"tilawa-{key}-{target}"
    path = manage(host, target, key, "prepare")
    found = [s for s in sessions() if s["name"] == name]
    if not found:
        sync("create", "--no-global-configuration", "--name", name, "--label", LABEL,
             "--mode", "one-way-replica", "--ignore-vcs", *["--ignore=" + p for p in IGNORE],
             str(ROOT), host + ":" + path)
        found = [s for s in sessions() if s["name"] == name]
    session, = found
    if (Path(session["alpha"]["path"]) != ROOT or session["beta"]["host"] != host
            or session["beta"]["path"] != path or session["mode"] != "one-way-replica"
            or session["ignore"]["paths"] != IGNORE):
        raise ValueError(f"Configuration changed for {name}. Run workspace.py clean first.")
    ident = session["identifier"]
    # A freshly started daemon reconnects existing sessions asynchronously.
    deadline = time.monotonic() + 30
    while True:
        if session["paused"]:
            raise RuntimeError(f"{name} is paused. Resume it or run workspace.py clean.")
        if connected(session):
            sync("flush", ident)
            session = next(s for s in sessions() if s["identifier"] == ident)
            check_sync(session)
            break
        if time.monotonic() >= deadline:
            raise RuntimeError(f"Could not connect {name}: {session.get('lastError', session['status'])}")
        time.sleep(0.5)
        session = next(s for s in sessions() if s["identifier"] == ident)
    print(f"[{target}] {host}:{path}", flush=True)
    return path


def cleanup(current):
    # Sessions are the registry. Never infer a deletion path from a remote URL.
    for session in sessions():
        root = Path(session["alpha"]["path"])
        key = key_for(root)
        target = session["name"].split("-")[-1]
        if target not in TARGETS or session["name"] != f"tilawa-{key}-{target}":
            continue
        if current:
            if root != ROOT:
                continue
        elif root.exists() or not root.anchor or not Path(root.anchor).exists():
            continue
        with worker.lock("source-" + key):
            if not current and root.exists():
                continue
            host = session["beta"]["host"]
            if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*", host):
                raise ValueError("Invalid SSH alias")
            ident = session["identifier"]
            if not session["paused"]:
                sync("pause", ident)
            manage(host, target, key, "remove")
            sync("terminate", ident)
            print("Removed", session["name"])


def execute(target, action, flags):
    key = key_for(ROOT)
    log = ROOT / "build/logs" / (target + ".log")
    try:
        if target == HOST:
            command = [sys.executable, worker.__file__, "local", action, *flags]
            payload = None
        else:
            host = alias(target)
            path = prepare(target, host, key)
            command = remote(host, target, key, action, *flags)
            payload = Path(worker.__file__).read_bytes()
        if action == "sync":
            return True
        log.parent.mkdir(parents=True, exist_ok=True)
        with log.open("w", encoding="utf-8") as output:
            with subprocess.Popen(command, cwd=ROOT / "setup", stdin=subprocess.PIPE,
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT) as process:
                if payload:
                    process.stdin.write(payload)
                process.stdin.close()
                for raw in process.stdout:
                    line = raw.decode("utf-8", errors="replace").rstrip("\r\n") + "\n"
                    output.write(line)
                    print(f"[{target}] {line}", end="", flush=True)
                if process.wait():
                    raise RuntimeError(f"Failed, see {log}")
            if action == "screenshots" and target != HOST:
                out = ROOT / "build/screenshots"
                out.mkdir(parents=True, exist_ok=True)
                for kind in ("app", "full"):
                    file = f"{target}-{kind}.png"
                    subprocess.run([SCP, "-q", "-B", f"{host}:{path}/build/screenshots/{file}",
                                    file], cwd=out, check=True)
        print(f"[{target}] passed")
        return True
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
        print(f"[{target}] {exc}", file=sys.stderr)
        return False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("build", "screenshots", "sync", "clean", "prune"))
    parser.add_argument("targets", nargs="*", help="mac windows linux or all")
    parser.add_argument("--wait", type=int)
    parser.add_argument("--build-only", action="store_true", help="already implied by build")
    packaging = ["--flatpak", "--flatpak-smoke", "--deb", "--rpm"]
    options = ["--core", "--release-core", "--no-test", "--smoke", *packaging]
    for option in options:
        parser.add_argument(option, dest="flags", action="append_const", const=option)
    args = parser.parse_intermixed_args()
    targets = list(dict.fromkeys("linux" if t == "ubuntu" else t for t in args.targets))
    if targets == ["all"] or (not targets and args.action == "screenshots"):
        targets = list(TARGETS)
    if set(targets) - set(TARGETS):
        parser.error("expected mac, windows, linux or all")
    flags = args.flags or []
    if args.action != "build" and (flags or args.build_only):
        parser.error("build options require build")
    if args.wait is not None and (args.action != "screenshots" or args.wait < 0):
        parser.error("--wait requires screenshots and non-negative seconds")
    if args.action in ("clean", "prune"):
        if targets:
            parser.error("clean and prune operate on all remote targets")
        cleanup(args.action == "clean")
        return 0
    if not targets:
        targets = [t for t in TARGETS if t != HOST]
    if args.action == "sync" and HOST in targets:
        targets.remove(HOST)
        if not targets:
            parser.error("sync requires a remote target")
    if targets != ["linux"] and set(flags).intersection(packaging):
        parser.error("Linux packaging flags require the linux target alone")
    if args.action == "screenshots":
        flags = [str(args.wait if args.wait is not None else 10)]
    if any(t != HOST for t in targets):
        try:
            cleanup(False)
        except (OSError, ValueError, subprocess.SubprocessError) as exc:
            print(f"Prune failed, will retry next time: {exc}", file=sys.stderr)
    with worker.lock("source-" + key_for(ROOT)), ThreadPoolExecutor(len(targets)) as pool:
        results = list(pool.map(lambda t: execute(t, args.action, flags), targets))
    return 0 if all(results) else 1


if __name__ == "__main__":
    # Windows pipes default to the system code page. Logs include Arabic and Swift progress glyphs.
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    sys.exit(main())
