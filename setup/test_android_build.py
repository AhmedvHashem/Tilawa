"""Check the generated Android variants without downloading the SDK."""
import os
from pathlib import Path
import re
import runpy
import tempfile
import unittest
from unittest.mock import patch
from xml.etree import ElementTree


android = runpy.run_path(str(Path(__file__).with_name("dev-android.py")))


class AndroidBuild(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.work = Path(tmp.name)
        env = patch.dict(os.environ, TILAWA_VERSION_CODE="12", TILAWA_VERSION_NAME="0.2.1",
                         SENTRY_DSN_ANDROID="test$dsn")
        env.start()
        self.addCleanup(env.stop)

    def stage(self, variant):
        return android["stage"](variant, self.work) / "androidApp"

    def test_release_keeps_version_and_excludes_test_code(self):
        app = self.stage("release")
        module = (app / "module.yaml").read_text()
        self.assertIn('versionName: "0.2.1"', module)
        self.assertIn("versionCode: 12", module)
        self.assertIn("applicationId: com.hashem.tilawa\n", module)
        self.assertIn(r'test\$dsn', (app / "src/BuildConfig.kt").read_text())
        self.assertIsNone(ElementTree.parse(app / "src/AndroidManifest.xml").find("instrumentation"))
        self.assertFalse((app / "test").exists())
        self.assertFalse(list(app.rglob("MobileJourneyUiTest.kt")))
        self.assertNotIn("testing.androidx.compose.manifest", module)

    def test_instrumentation_is_isolated_and_has_no_dsn(self):
        app = self.stage("instrumentation")
        manifest = ElementTree.parse(app / "src/AndroidManifest.xml")
        target = manifest.find("instrumentation").get("{http://schemas.android.com/apk/res/android}targetPackage")
        self.assertEqual(target, "com.hashem.tilawa.test")
        self.assertIn(f"applicationId: {target}\n", (app / "module.yaml").read_text())
        self.assertIn('SENTRY_DSN = ""', (app / "src/BuildConfig.kt").read_text())
        self.assertTrue(list(app.rglob("MobileJourneyUiTest.kt")))
        self.assertNotIn("category.LAUNCHER", (app / "src/AndroidManifest.xml").read_text())
        self.assertEqual(manifest.find("application").get("{http://schemas.android.com/apk/res/android}label"),
                         "Tilawa Tests")

    def test_shared_settings_match_the_app_and_catalog(self):
        root = Path(android["ROOT"])
        core = (root / "toolchain/core.yaml").read_text()
        for name in ("compileSdk", "minSdk"):
            self.assertIn(f"{name}: {android['sdk_level'](name)}\n", core)
        catalog = re.search(r'kotlinSerialization = "(.+)"', (root / "libs.versions.toml").read_text())[1]
        for module in (core, (root / "toolchain/android.yaml").read_text()):
            self.assertEqual(re.search(r"serialization:\n\s+enabled: true\n\s+version: (\S+)", module)[1], catalog)

    def test_incomplete_signing_environment_fails_before_build(self):
        with patch.dict(os.environ, RELEASE_STORE_FILE="upload.jks", RELEASE_STORE_PASSWORD=""):
            with self.assertRaisesRegex(SystemExit, "RELEASE_STORE_PASSWORD"):
                android["release"](self.work)
