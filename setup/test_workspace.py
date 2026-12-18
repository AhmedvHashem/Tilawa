"""Run with python3 -m unittest discover -s setup."""
from contextlib import redirect_stdout
import io
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch, call

import build_host
import workspace


class Workspaces(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.base = Path(tmp.name).resolve()
        self.root = self.base / "task one"
        self.root.mkdir()
        for mod, attr, value in [(workspace, "ROOT", self.root), (build_host, "BASE", self.base / "builds")]:
            setting = patch.object(mod, attr, value)
            setting.start()
            self.addCleanup(setting.stop)

    def test_default_peers_and_failure_propagation(self):
        for host in workspace.TARGETS:
            with patch.object(workspace, "HOST", host), patch.object(workspace, "cleanup"), \
                    patch.object(workspace, "execute", side_effect=[True, False]) as execute, \
                    patch.object(sys, "argv", ["workspace.py", "build", "--core"]):
                self.assertEqual(workspace.main(), 1)
                execute.assert_has_calls([call(t, "build", ["--core"]) for t in workspace.TARGETS
                                          if t != host], any_order=True)

    def test_flush_errors_prevent_build_and_capture(self):
        session = {"name": "tilawa-test-linux", "identifier": "id", "mode": "one-way-replica",
                   "paused": False, "alpha": {"path": str(self.root), "connected": True},
                   "beta": {"host": "peer", "path": "/mirror", "connected": True,
                            "transitionProblems": [{"error": "access denied"}]},
                   "ignore": {"paths": workspace.IGNORE}, "status": "watching"}
        with patch.object(workspace, "sessions", return_value=[session]), \
                patch.object(workspace, "manage", return_value="/mirror"), \
                patch.object(workspace, "sync") as sync:
            with self.assertRaisesRegex(RuntimeError, "access denied"):
                workspace.prepare("linux", "peer", "test")
            sync.assert_called_once_with("flush", "id")

    def test_prune_only_missing_worktrees_and_retry_offline_peer(self):
        missing = self.base / "task two"
        key = workspace.key_for(missing)
        self.assertNotEqual(workspace.key_for(self.root), key)
        def session(path):
            return {"name": f"tilawa-{workspace.key_for(path)}-linux", "identifier": path.name,
                    "alpha": {"path": str(path)}, "beta": {"host": "peer"}, "paused": False}

        entries = [session(self.root), dict(session(missing), name="other"), session(missing)]
        with patch.object(workspace, "sessions", return_value=entries), \
                patch.object(workspace, "sync") as sync, patch.object(workspace, "manage") as manage, \
                redirect_stdout(io.StringIO()):
            manage.side_effect = subprocess.CalledProcessError(1, "ssh")
            with self.assertRaises(subprocess.CalledProcessError):
                workspace.cleanup(False)
            sync.assert_called_once_with("pause", missing.name)
            entries[-1]["paused"] = True
            manage.side_effect = None
            workspace.cleanup(False)
            self.assertEqual(sync.call_args_list, [call("pause", missing.name), call("terminate", missing.name)])
            manage.assert_called_with("peer", "linux", key, "remove")

    def test_cleanup_guards(self):
        key = workspace.key_for(self.root)
        with self.assertRaises(ValueError):
            build_host.mirror("../anything", "remove")
        with redirect_stdout(io.StringIO()):
            build_host.mirror(key, "prepare")
        folder = build_host.BASE / key
        src = folder / "src"
        src.mkdir()
        (src / ".git").touch()
        with self.assertRaises(ValueError):
            build_host.mirror(key, "remove")
        (src / ".git").unlink()
        marker = folder / ".owner"
        marker.write_text("other")
        with self.assertRaises(ValueError):
            build_host.mirror(key, "remove")
        marker.write_text(key)
        build_host.mirror(key, "remove")
        self.assertFalse(folder.exists())
        self.assertTrue(self.root.exists())

    def test_mac_smoke_does_not_trigger_build_only_branch(self):
        with patch.object(build_host, "HOST", "mac"), patch("os.chdir"), \
                patch.dict("os.environ", NUGET_PACKAGES="/shared"), patch("subprocess.run") as run:
            build_host.run(self.root, "build", ["--smoke"])
            run.assert_called_once_with(["bash", "setup/dev-mac.sh", "--smoke"], check=True)
            self.assertEqual(Path(build_host.os.environ["NUGET_PACKAGES"]), self.root / "Tilawa/build/nuget-packages")

    def test_release_core_forces_one_optimized_rebuild_on_each_host(self):
        for host in workspace.TARGETS:
            with self.subTest(host=host), patch.object(build_host, "HOST", host), \
                    patch("os.chdir"), patch.dict("os.environ", TILAWA_RELEASE="false"), patch("subprocess.run") as run:
                build_host.run(self.root, "build", ["--core", "--release-core", "--smoke"])
                command = run.call_args.args[0]
                self.assertEqual(build_host.os.environ["TILAWA_RELEASE"], "true")
                self.assertEqual(command.count("-Core" if host == "windows" else "--core"), 1)
                self.assertIn("-Smoke" if host == "windows" else "--smoke", command)
                self.assertNotIn("--release-core", command)

    def test_desktop_commands_use_existing_scripts(self):
        checkout = Path(__file__).resolve().parents[1]
        for host in workspace.TARGETS:
            for action, flags in [("build", []), ("screenshots", ["5"])]:
                with self.subTest(host=host, action=action), patch.object(build_host, "HOST", host), \
                        patch("os.chdir"), patch.dict("os.environ"), patch("subprocess.run") as run:
                    build_host.run(self.root, action, flags)
                    command = run.call_args.args[0]
                    script, = [arg for arg in command if str(arg).startswith("setup/")]
                    self.assertTrue((checkout / script).is_file(), script)
                    if action == "screenshots":
                        self.assertIn("5", command)

    @unittest.skipIf(sys.platform == "win32", "Unix target permissions")
    def test_windows_source_restores_nested_script_permissions(self):
        scripts = ["Tilawa/kotlin", "setup/dev-linux.sh", "setup/packaging/package-linux-flatpak.sh",
                   "setup/capture/screenshot-mac.sh", "Tilawa/linuxApp/flatpak/smoke.sh"]
        for script in scripts:
            path = self.root / script
            path.parent.mkdir(parents=True, exist_ok=True)
            path.touch(mode=0o644)
        with patch.object(build_host, "mirror", return_value=self.root), patch.object(build_host, "run"):
            build_host.main(build_host.HOST, "windows-0123456789abcdef", "build")
        for script in scripts:
            self.assertTrue((self.root / script).stat().st_mode & 0o100, script)
