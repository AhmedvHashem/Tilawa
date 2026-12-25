#!/usr/bin/env python3
"""Run the Android checks Kotlin Toolchain 0.15 does not provide: SDK lint and device tests."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1] / "Tilawa"
CLI = ROOT / ("kotlin.bat" if os.name == "nt" else "kotlin")
APP = ROOT / "androidApp"
PACKAGE = "com.hashem.tilawa"
RUNNER = "androidx.test.runner.AndroidJUnitRunner"
TEST_DEPENDENCIES = ("testing.androidx.junit", "testing.androidx.espresso", "testing.kotlin",
                     "testing.kotlin.coroutines", "asserting.truth", "testing.androidx.compose.junit4",
                     "testing.androidx.compose.manifest")


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise SystemExit(f"Expected exactly one {old!r}. Update dev-android.py for the new app files.")
    return text.replace(old, new)


def android_setting(name):
    # The app module is the single source for SDK levels and versions.
    return re.search(rf'^    {name}: "?([\w.]+)"?$', (APP / "module.yaml").read_text(), re.M)[1]


def run(*args, **options):
    subprocess.run(args, cwd=ROOT, check=True, **options)


def stage_instrumentation(work=APP / "build/instrumentation"):
    # The toolchain has no device tests (KTC-6235). Build a copy of the app that
    # instruments itself. The tests need access to internal Kotlin declarations
    # and must never run against the user's library.
    modules = ("androidApp", "shared", "toolchain/build-config")
    for module in modules:
        shutil.rmtree(work / module, ignore_errors=True)
        shutil.copytree(ROOT / module, work / module, ignore=shutil.ignore_patterns("build", "test", "deviceTest"))
    shutil.copyfile(ROOT / "libs.versions.toml", work / "libs.versions.toml")
    (work / "project.yaml").write_text(
        f"modules: [{', '.join(modules)}]\nplugins: [./toolchain/build-config]\n")
    app = work / "androidApp"
    shutil.copytree(APP / "deviceTest", app / "src", dirs_exist_ok=True)

    module = (app / "module.yaml").read_text()
    module = replace_once(module, "\ndependencies:\n", "\ndependencies:\n" + "".join(
        f"  - $libs.{name}\n" for name in TEST_DEPENDENCIES))
    module = replace_once(module, f"applicationId: {PACKAGE}\n", f"applicationId: {PACKAGE}.test\n")
    (app / "module.yaml").write_text(module)

    path = app / "src/AndroidManifest.xml"
    manifest = path.read_text()
    # Keep the test copy out of the launcher and distinguishable in media controls.
    manifest = replace_once(manifest, '<category android:name="android.intent.category.LAUNCHER" />', "")
    manifest = replace_once(manifest, 'android:label="@string/app_name"', 'android:label="Tilawa Tests"')
    manifest = replace_once(manifest, "</manifest>", f'    <instrumentation android:name="{RUNNER}" '
                            f'android:targetPackage="{PACKAGE}.test" />\n</manifest>')
    path.write_text(manifest)
    return work


def instrumentation():
    work = stage_instrumentation()
    run(CLI, "build", f"--project-dir={work}", "-m", "androidApp",
        env={**os.environ, "SENTRY_DSN_ANDROID": ""})
    apk, = (work / "build/tasks/_androidApp_buildAndroidDebug").glob("*.apk")
    output = APP / "build/androidApp-instrumentation.apk"
    shutil.copyfile(apk, output)
    print(output)


def lint():
    # The toolchain has no Android lint command (KTC-6230). Run the SDK's against its outputs.
    run(CLI, "task", ":androidApp:jarAndroidDebug")
    # Version 0.15 records the AARs, their extracted JARs, the SDK and JARs here.
    state, = (ROOT / "build/incremental.state").glob("_androidApp_compileAndroidDebug-*")
    inputs = [Path(file) for file in json.loads(state.read_text())["inputFiles"]]
    libraries = [str(file) for file in inputs if file.suffix == ".jar"]
    # Load the checks that AndroidX and Compose ship inside their AARs, extracted next to them.
    rules = [str(jar) for aar in inputs if aar.suffix == ".aar" and (jar := aar.with_suffix("") / "lint.jar").is_file()]
    if not rules:
        raise SystemExit("No AAR lint checks found. Check the toolchain's AAR extraction layout.")
    # SDK lint expects a manifest with the package and SDK levels at the project root.
    project = APP / "build/lint"
    project.mkdir(parents=True, exist_ok=True)
    manifest = (APP / "src/AndroidManifest.xml").read_text()
    manifest = replace_once(
        manifest, "<manifest ", f'<manifest package="{PACKAGE}" android:versionName="{android_setting("versionName")}" '
        f'android:versionCode="{android_setting("versionCode")}" ')
    manifest = replace_once(
        manifest, "    <application", f'    <uses-sdk android:minSdkVersion="{android_setting("minSdk")}" '
        f'android:targetSdkVersion="{android_setting("targetSdk")}" />\n    <application')
    (project / "AndroidManifest.xml").write_text(manifest)
    tools = Path(os.environ.get("ANDROID_HOME") or os.environ["ANDROID_SDK_ROOT"]) / "cmdline-tools"
    version = "24.0" if (tools / "24.0").is_dir() else "latest"
    run(tools / version / "bin" / ("lint.bat" if os.name == "nt" else "lint"),
        "--exitcode", "--compile-sdk-version", android_setting("compileSdk"),
        "--sources", APP / "src", "--resources", APP / "res",
        "--classpath", ROOT / "build/tasks/_androidApp_jarAndroidDebug/androidApp-jvm.jar",
        "--libraries", os.pathsep.join(libraries), "--lint-rule-jars", os.pathsep.join(rules), project)


if __name__ == "__main__":
    actions = {"lint": lint, "instrumentation": instrumentation}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("actions", nargs="+", choices=actions)
    for action in parser.parse_args().actions:
        actions[action]()
