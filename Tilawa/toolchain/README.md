# Kotlin Toolchain builds

[shared](../shared/module.yaml) and [androidApp](../androidApp/module.yaml) are standard [Kotlin Toolchain](https://kotlin-toolchain.org/latest/) modules. Two local plugins turn the shared core into the Swift and NuGet packages the toolchain cannot produce yet. The [setup runners](../../setup/SETUP.md#2-daily-iteration-workflow) run shared tests when rebuilding the core, refresh the consuming app's dependencies and build the app. For plugin development, run these commands from `Tilawa/` on the appropriate host.

| Host | Command | Output |
| --- | --- | --- |
| Apple Silicon Mac | `./kotlin do exportSwiftPackage` | SwiftPM package with a macOS arm64 XCFramework in `shared/build/SwiftPackage/Release` |
| iOS Xcode build phase on Mac | `./kotlin do embedSwiftExportForXcode` | Swift modules, headers and `libShared.a` in Xcode's build products for arm64 devices or simulators |
| Windows x64 | `.\kotlin.bat do packNuget` | `shared/build/nuget/Tilawa.Core.0.2.0.nupkg` with the Windows DLL |
| Linux x64 | `./kotlin do packNuget` | Same package ID and version with the Linux shared object |

Use `./kotlin show commands` to check plugin registration. Run the shared tests with `./kotlin test -m shared -p <platform>`, for example `macosArm64`. Xcode supplies the SDK, platform and output directory to the iOS command. Its [build phase](../iosApp/build-shared.sh) checks the inputs before reusing an existing export.

## How the plugins work

- [project.yaml](../project.yaml) registers the plugins. The [Apple](apple/module.yaml) and [.NET](dotnet/module.yaml) modules configure the package names and supply separate JVM classpaths. The Swift exporter and KSP run in separate processes to keep their compiler classes isolated.
- Kotlin Toolchain 0.15.0 exposes JVM classpaths to plugins but no native equivalent. [Core.kt](native/src/Core.kt) copies the shared module to `shared/build/toolchain/<target>` and compiles it there with Kotlin/Native's `-Xwrite-dependencies-of-produced-klib-to` option, which needs an absolute path that `module.yaml` cannot express. The plugins then link the KLIB against the same native distribution and libraries. Edit the original sources. Each run replaces the copy.
- Runs for one target take a lock, so Debug and Release Xcode builds wait for each other. Each output records its link mode in `.link-mode`, which the packaging scripts check.
- [swift-export](swift-export/src/Tasks.kt) invokes the [standalone Swift exporter](apple/src/Export.kt) with coroutine support, links the generated Kotlin bridges and assembles the Swift modules. The macOS [package manifest](apple/Package.swift.template) exposes `SharedLibrary` to SwiftPM.
- [native-nuget](native-nuget/src/Tasks.kt) runs the kotlin-native-nuget KSP processor for the selected packages, links the generated bridge and uses the .NET 10 SDK to pack C# sources and one native runtime asset. Each host consumes its own local package. The command never publishes it.

## Compatibility and verification

The plugins assume Tilawa's source layout, the `Shared` Swift module and .NET 10. When upgrading the wrappers or Kotlin 2.5.0, check the native task output path, KSP language version, generated Swift module names and that a `Xxfast.Kotlin.Native.Interop` release exists for the processor version. The NuGet package pins that version. These depend on compiler and processor implementation details.

From the repository root, run `python3 setup/workspace.py build all --core` and `python3 setup/workspace.py build all --smoke`. Run the iOS scheme's unit and UI tests in Xcode. Use `--release-core` to force optimized links. Xcode Release enables both Kotlin/Native and Swift optimizations. The macOS package path stays the same in both modes.

## Android

The toolchain builds, tests, signs and packages the app. See the [setup guide](../../setup/SETUP.md#android-build-and-tests) for commands and outputs. Two pieces fill gaps in 0.15.0.

- [build-config](build-config/src/BuildConfig.kt) generates `BuildConfig` with the version name from `module.yaml` and the DSN from `SENTRY_DSN_ANDROID`.
- [dev-android.py](../../setup/dev-android.py) runs SDK lint ([KTC-6230](https://youtrack.jetbrains.com/issue/KTC-6230)) and builds the device tests in `androidApp/deviceTest` as a self-instrumenting copy of the app ([KTC-6235](https://youtrack.jetbrains.com/issue/KTC-6235)). Lint reads the toolchain's recorded compile inputs, so check that path when upgrading.

Unit tests run without the app's `R` class ([KTC-6216](https://youtrack.jetbrains.com/issue/KTC-6216)) and with platform stubs that throw ([KTC-5966](https://youtrack.jetbrains.com/issue/KTC-5966)). Keep `R` out of the logic they cover and mock the platform classes they reach.
