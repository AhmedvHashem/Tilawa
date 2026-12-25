"""Check the staged device-test app and shared Android settings without the SDK."""
from pathlib import Path
import re
import runpy
import tempfile
import unittest
from xml.etree import ElementTree


android = runpy.run_path(str(Path(__file__).with_name("dev-android.py")))
ANDROID = "{http://schemas.android.com/apk/res/android}"


class AndroidBuild(unittest.TestCase):
    def test_instrumentation_is_isolated_from_the_app(self):
        with tempfile.TemporaryDirectory() as tmp:
            app = android["stage_instrumentation"](Path(tmp)) / "androidApp"
            manifest = ElementTree.parse(app / "src/AndroidManifest.xml")
            target = manifest.find("instrumentation").get(ANDROID + "targetPackage")
            self.assertEqual(target, "com.hashem.tilawa.test")
            self.assertIn(f"applicationId: {target}\n", (app / "module.yaml").read_text())
            self.assertTrue(list(app.rglob("MobileJourneyUiTest.kt")))
            self.assertNotIn("category.LAUNCHER", (app / "src/AndroidManifest.xml").read_text())
            self.assertEqual(manifest.find("application").get(ANDROID + "label"), "Tilawa Tests")

    def test_shared_settings_match_the_app_and_catalog(self):
        root = android["ROOT"]
        shared = (root / "shared/module.yaml").read_text()
        for name in ("compileSdk", "minSdk"):
            self.assertIn(f"{name}: {android['android_setting'](name)}\n", shared)
        catalog = re.search(r'kotlinSerialization = "(.+)"', (root / "libs.versions.toml").read_text())[1]
        for module in (shared, (root / "androidApp/module.yaml").read_text()):
            self.assertEqual(re.search(r"serialization:\n\s+enabled: true\n\s+version: (\S+)", module)[1], catalog)
