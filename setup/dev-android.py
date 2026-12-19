#!/usr/bin/env python3
"""Build Tilawa's Android app, tests and Play artifacts with Kotlin Toolchain."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from xml.sax.saxutils import quoteattr
import zipfile

ROOT = Path(__file__).resolve().parents[1] / "Tilawa"
CLI = ROOT / ("kotlin.bat" if os.name == "nt" else "kotlin")
APP = ROOT / "androidApp"
OUTPUT = APP / "build/outputs"
PACKAGE = "com.hashem.tilawa"
RUNNER = "androidx.test.runner.AndroidJUnitRunner"
TEMPLATE = ROOT / "toolchain/android.yaml"


def sdk_level(name):
    # The module template is the single source for the Android SDK levels.
    return int(re.search(rf"^\s*{name}: (\d+)$", TEMPLATE.read_text(), re.M)[1])


def stage_shared(shared):
    # Copy every main source set so a new one cannot be dropped silently. The
    # shared tests run in the desktop core builds.
    for source_set in sorted(p for p in (ROOT / "shared/src").iterdir() if not p.name.startswith(".")):
        match = re.fullmatch(r"(.+)(Main|Test)", source_set.name)
        if not match:
            raise SystemExit(f"Unknown shared source set {source_set.name}")
        if match[2] == "Test":
            continue
        suffix = "" if match[1] == "common" else "@" + match[1]
        for directory in (p for p in source_set.iterdir() if not p.name.startswith(".")):
            layout = {"kotlin": "src", "resources": "resources"}.get(directory.name)
            if not layout:
                raise SystemExit(f"Unknown shared source directory {directory}")
            shutil.copytree(directory, shared / (layout + suffix))


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def stage(variant, work_root=APP / "build/toolchain"):
    # The toolchain uses one source layout per application. Each variant owns
    # its snapshot so test-only classes and dependencies cannot ship in release.
    work = work_root / variant
    app = work / "androidApp"
    shared = work / "shared"
    for directory in (app, shared):
        if directory.exists():
            shutil.rmtree(directory)
        directory.mkdir(parents=True)
    (work / "project.yaml").write_text("modules: [androidApp, shared]\n")
    shutil.copyfile(ROOT / "libs.versions.toml", work / "libs.versions.toml")
    shutil.copyfile(ROOT / "toolchain/core.yaml", shared / "module.yaml")
    stage_shared(shared)
    main = APP / "src/main"
    shutil.copytree(main / "java", app / "src")
    for name in ("assets", "res"):
        shutil.copytree(main / name, app / name)
    shutil.copyfile(APP / "proguard-rules.pro", app / "proguard-rules.pro")
    manifest = (main / "AndroidManifest.xml").read_text()
    app_id = PACKAGE
    deps = []
    if variant == "debug":
        shutil.copytree(APP / "src/test/java", app / "test")
        deps = ["androidx.ui.tooling", "testing.androidx.compose.manifest"]
    if variant == "instrumentation":
        # Self-instrument an isolated app. The tests need access to internal
        # Kotlin declarations and must never run against the user's library.
        app_id += ".test"
        shutil.copytree(APP / "src/androidTest/java", app / "src", dirs_exist_ok=True)
        deps = ["testing.androidx.junit", "testing.androidx.espresso", "testing.kotlin",
                "testing.kotlin.coroutines", "asserting.truth", "testing.androidx.compose.junit4",
                "testing.androidx.compose.manifest"]
        manifest = manifest.replace("</manifest>", f'    <instrumentation android:name="{RUNNER}" '
                                    f'android:targetPackage="{app_id}" />\n</manifest>')
        # Keep the test copy out of the launcher and distinguishable in media controls.
        manifest, launchers = re.subn(r'\s*<category android:name="android\.intent\.category\.LAUNCHER" />', "", manifest)
        label = 'android:label="@string/app_name"'
        if launchers != 1 or manifest.count(label) != 1:
            raise SystemExit("Update the instrumentation manifest changes for the new app manifest")
        manifest = manifest.replace(label, 'android:label="Tilawa Tests"')
    (app / "src/AndroidManifest.xml").write_text(manifest)
    version = os.getenv("TILAWA_VERSION_NAME", "0.2.0")
    code = int(os.getenv("TILAWA_VERSION_CODE", "1"))
    if not 1 <= code <= 2_100_000_000:
        raise ValueError("Invalid TILAWA_VERSION_CODE")
    yaml = TEMPLATE.read_text()
    yaml = yaml.replace("  # variant dependencies", "\n".join(f"  - $libs.{d}" for d in deps))
    yaml = yaml.replace("@applicationId@", app_id).replace("@versionCode@", str(code))
    (app / "module.yaml").write_text(yaml.replace("@versionName@", json.dumps(version)))
    dsn = "" if variant == "instrumentation" else os.getenv("SENTRY_DSN_ANDROID", "")

    def literal(value):
        return json.dumps(value).replace("$", "\\$")

    (app / "src/BuildConfig.kt").write_text(
        f"package {PACKAGE}\ninternal object BuildConfig {{\n"
        f"    const val VERSION_NAME = {literal(version)}\n"
        f"    const val SENTRY_DSN = {literal(dsn)}\n}}\n")
    return work


def task(work, name):
    run(CLI, "task", f"--project-dir={work}", f":androidApp:{name}")
    return work / "build/tasks" / f"_androidApp_{name}"


def copy_artifact(directory, suffix, relative):
    artifact, = directory.glob("*." + suffix)
    path = OUTPUT / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(artifact, path)
    print(path, flush=True)
    return path


def sdk_tool(name):
    sdk = Path(os.environ.get("ANDROID_HOME") or os.environ["ANDROID_SDK_ROOT"])
    folder = f"build-tools/{sdk_level('compileSdk')}.0.0"
    if name == "lint":
        version = "24.0" if (sdk / "cmdline-tools/24.0").is_dir() else "latest"
        folder = f"cmdline-tools/{version}/bin"
    return sdk / folder / (name + (".bat" if os.name == "nt" else ""))


def compile_inputs(work, suffix=".jar"):
    # Kotlin Toolchain 0.15 records the AARs, their extracted JARs, the SDK and JARs here.
    state, = (work / "build/incremental.state").glob("_androidApp_compileAndroidDebug-*")
    return [Path(f) for f in json.loads(state.read_text())["inputFiles"] if f.endswith(suffix)]


def unit_tests(work):
    # Toolchain 0.15 omits the app's R classes at test runtime and uses
    # throwing Android stubs. Put the generated resources and default-value
    # stubs first on the test classpath, without modifying the shipped APK.
    platform, = (jar for jar in compile_inputs(work) if jar.name == "android.jar")
    stubs = work / "defaults.jar"
    stubs.unlink(missing_ok=True)
    run(CLI, "run", "-m", "android-test-support", "--", platform, stubs)
    for file in (stubs, work / "build/tasks/_androidApp_prepareAndroidDebug/R.jar"):
        with zipfile.ZipFile(file) as jar:
            classes = [name for name in jar.namelist() if name.endswith(".class")]
            jar.extractall(work / "androidApp/testResources", members=classes)
    task(work, "testAndroidDebug")


def lint(work):
    # SDK lint expects an app manifest at the root of the source tree.
    app = work / "androidApp"
    version = quoteattr(os.getenv("TILAWA_VERSION_NAME", "0.2.0"))
    code = int(os.getenv("TILAWA_VERSION_CODE", "1"))
    header = f'<manifest package="{PACKAGE}" android:versionName={version} android:versionCode="{code}" '
    uses_sdk = (f'    <uses-sdk android:minSdkVersion="{sdk_level("minSdk")}" '
                f'android:targetSdkVersion="{sdk_level("targetSdk")}" />\n    <application')
    manifest = (app / "src/AndroidManifest.xml").read_text().replace("<manifest ", header, 1).replace(
        "    <application", uses_sdk, 1)
    (app / "AndroidManifest.xml").write_text(manifest)
    tasks = work / "build/tasks"
    libraries = [str(jar) for jar in compile_inputs(work)]
    # AGP lint loaded the checks that AndroidX and Compose ship inside their AARs.
    # The toolchain extracts each AAR next to it.
    rules = [str(jar) for aar in compile_inputs(work, ".aar") if (jar := aar.with_suffix("") / "lint.jar").is_file()]
    if not rules:
        raise SystemExit("No AAR lint checks found. Check the toolchain's AAR extraction layout.")
    run(sdk_tool("lint"), "--exitcode", "--compile-sdk-version", str(sdk_level("compileSdk")),
        "--sources", app / "src", "--resources", app / "res",
        "--classpath", tasks / "_androidApp_jarAndroidDebug/androidApp-jvm.jar",
        "--libraries", os.pathsep.join(libraries), "--lint-rule-jars", os.pathsep.join(rules), app)


def release(work):
    store = os.environ.get("RELEASE_STORE_FILE")
    if store:
        for key in ("RELEASE_STORE_PASSWORD", "RELEASE_KEY_ALIAS", "RELEASE_KEY_PASSWORD"):
            if not os.environ.get(key):
                raise SystemExit(f"{key} is required when RELEASE_STORE_FILE is set")
        if not Path(store).is_absolute() or not Path(store).is_file():
            raise SystemExit("RELEASE_STORE_FILE must point to an existing absolute path")
    # Each R8 invocation produces its own mapping. Keep each with its artifact.
    apk_dir = task(work, "buildAndroidRelease")
    bundle_dir = task(work, "bundleAndroid")
    apk = copy_artifact(apk_dir, "apk", "apk/release/androidApp-release-unsigned.apk")
    bundle = copy_artifact(bundle_dir, "aab", "bundle/release/androidApp-release.aab")
    mappings = OUTPUT / "mapping/release"
    mappings.mkdir(parents=True, exist_ok=True)
    for directory, name in ((apk_dir, "mapping.txt"), (bundle_dir, "bundle-mapping.txt")):
        mapping, = directory.rglob("outputs/mapping/release/mapping.txt")
        shutil.copyfile(mapping, mappings / name)
    signed = apk.with_name("androidApp-release.apk")
    signed.unlink(missing_ok=True)
    signed.with_suffix(".apk.idsig").unlink(missing_ok=True)
    if store:
        # Passwords go directly from the environment to the signing tools.
        alias = os.environ["RELEASE_KEY_ALIAS"]
        run(sdk_tool("apksigner"), "sign", "--ks", store, "--ks-key-alias", alias,
            "--ks-pass", "env:RELEASE_STORE_PASSWORD", "--key-pass", "env:RELEASE_KEY_PASSWORD",
            "--out", signed, apk)
        run(sdk_tool("apksigner"), "verify", signed)
        run("jarsigner", "-keystore", store, "-storepass:env", "RELEASE_STORE_PASSWORD",
            "-keypass:env", "RELEASE_KEY_PASSWORD", bundle, alias)
        run("jarsigner", "-verify", bundle)
        print(signed)
    else:
        print("Unsigned release. Set RELEASE_STORE_FILE and signing credentials for distribution.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("actions", nargs="+", choices=("debug", "test", "lint", "instrumentation", "release"))
    actions = parser.parse_args().actions
    if any(a in actions for a in ("debug", "test", "lint")):
        work = stage("debug")
        if "debug" in actions or "lint" in actions:
            result = task(work, "buildAndroidDebug")
            copy_artifact(result, "apk", "apk/debug/androidApp-debug.apk")
        else:
            task(work, "compileAndroidDebug")
        if "test" in actions:
            unit_tests(work)
        if "lint" in actions:
            lint(work)
    if "instrumentation" in actions:
        result = task(stage("instrumentation"), "buildAndroidDebug")
        copy_artifact(result, "apk", "apk/androidTest/debug/androidApp-debug-androidTest.apk")
    if "release" in actions:
        release(stage("release"))


if __name__ == "__main__":
    main()
