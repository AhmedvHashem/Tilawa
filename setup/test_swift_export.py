"""Check Xcode build phase selection and reuse without an Apple SDK."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


@unittest.skipUnless(shutil.which("shasum") and os.name == "posix", "requires Bash and shasum")
class SwiftExport(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name) / "project space"
        self.app = root / "iosApp"
        self.products = root / "Build Products"
        self.source = root / "shared/src/Example.kt"
        for directory in (self.app, self.products, self.source.parent, root / "toolchain", root / "gradle"):
            directory.mkdir(parents=True)
        shutil.copy(Path(__file__).resolve().parents[1] / "Tilawa/iosApp/build-shared.sh", self.app)
        for path in (self.source, root / "project.yaml", root / "gradle/libs.versions.toml"):
            path.touch()
        for wrapper in ("gradlew", "kotlin"):
            path = root / wrapper
            path.write_text('#!/bin/bash\necho "$*"\n')
            path.chmod(0o755)
        (self.products / "Shared.swiftmodule").mkdir()
        (self.products / "libShared.a").touch()

    def build(self, configuration="Debug", override="", sdk="1"):
        env = dict(os.environ, SRCROOT=str(self.app), BUILT_PRODUCTS_DIR=str(self.products),
                   CONFIGURATION=configuration, TILAWA_TOOLCHAIN=override, SDKROOT="/sdk",
                   SDK_PRODUCT_BUILD_VERSION=sdk, TOOLCHAINS="default", XCODE_VERSION_ACTUAL="2700",
                   OVERRIDE_KOTLIN_BUILD_IDE_SUPPORTED="NO")
        return subprocess.check_output(["bash", self.app / "build-shared.sh"], env=env, text=True).strip()

    def test_only_reuse_matching_apple_builds(self):
        command = "do embedSwiftExportForXcode"
        self.assertEqual(self.build(), command)
        self.assertEqual(self.build(), "Swift Export is up to date")
        self.source.unlink()
        self.assertEqual(self.build(), command)
        self.assertEqual(self.build(sdk="2"), command)
        (self.products / "libShared.a").unlink()
        self.assertEqual(self.build(sdk="2"), command)

    def test_release_and_explicit_overrides(self):
        self.assertEqual(self.build("Release"), ":shared:embedSwiftExportForXcode")
        self.assertEqual(self.build("Release", "YES"), "do embedSwiftExportForXcode")
        self.assertEqual(self.build(override="NO"), ":shared:embedSwiftExportForXcode")
        self.assertEqual(self.build(), "do embedSwiftExportForXcode")
