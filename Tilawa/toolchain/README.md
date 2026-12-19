# Kotlin Toolchain builds

The two local [Kotlin Toolchain](https://kotlin-toolchain.org/latest/) plugins build the shared core for desktop and Apple targets. The [setup runners](../../setup/SETUP.md#2-daily-iteration-workflow) run shared tests when rebuilding the core, refresh the consuming app's dependencies and build the app. For plugin development, run these commands from `Tilawa/` on the appropriate host.

| Host | Command | Output |
| --- | --- | --- |
| Apple Silicon Mac | `./kotlin do exportSwiftPackage` | SwiftPM package with a macOS arm64 XCFramework in `shared/build/SwiftPackage/Release` |
| iOS Xcode build phase on Mac | `./kotlin do embedSwiftExportForXcode` | Swift modules, headers and `libShared.a` in Xcode's build products for arm64 devices or simulators |
| Windows x64 | `.\kotlin.bat do packNuget` | `shared/build/nuget/Tilawa.Core.0.2.0.nupkg` with the Windows DLL |
| Linux x64 | `./kotlin do packNuget` | Same package ID and version with the Linux shared object |

Use `./kotlin show commands` to check plugin registration. Set `TILAWA_RUN_TESTS=true` to run the target's Kotlin tests before a direct desktop command. Xcode supplies the SDK, platform and output directory to the iOS command. Its [build phase](../iosApp/build-shared.sh) checks the inputs before reusing an existing export.

## How the plugins work

- [project.yaml](../project.yaml) registers both plugins. The [Apple](apple/module.yaml) and [.NET](dotnet/module.yaml) modules configure the package names and supply separate JVM classpaths. The Swift exporter and KSP run in separate processes to keep their compiler classes isolated.
- [Core.kt](native/src/Core.kt) stages the existing KMP source sets, [module definition](core.yaml) and [version catalog](../libs.versions.toml) under `shared/build/toolchain/<target>`. Edit the original sources. Each run replaces the staged sources, including any that were deleted. Every `<set>Main` and `<set>Test` directory is staged, and an unknown name fails the build. Runs for one target take a lock, so Debug and Release Xcode builds wait for each other. Each output records its link mode in `.link-mode`, which the packaging scripts check. The Android runner uses the same sources, core module definition and catalog.
- Kotlin Toolchain 0.15.0 exposes JVM classpaths to plugins. For native dependencies the plugins use Kotlin/Native's `-Xwrite-dependencies-of-produced-klib-to` option and the release KLIB from the compile task. They link against the same native distribution and libraries used for compilation.
- [swift-export](swift-export/src/Tasks.kt) invokes the [standalone Swift exporter](apple/src/Export.kt) with coroutine support, links the generated Kotlin bridges and assembles the Swift modules. The macOS [package manifest](apple/Package.swift.template) exposes `SharedLibrary` to SwiftPM.
- [native-nuget](native-nuget/src/Tasks.kt) runs the kotlin-native-nuget KSP processor for the selected packages, links the generated bridge and uses the .NET 10 SDK to pack C# sources and one native runtime asset. Each host consumes its own local package. The command never publishes it.

## Compatibility and verification

The plugins assume Tilawa's source layout, the `Shared` Swift module and .NET 10. Update `core.yaml` when changing shared dependencies. When upgrading the wrappers or Kotlin 2.5.0, check the native task output path, KSP language version, generated Swift module names and that a `Xxfast.Kotlin.Native.Interop` release exists for the processor version. The NuGet package pins that version. These depend on compiler and processor implementation details.

From the repository root, run `python3 setup/workspace.py build all --core` and `python3 setup/workspace.py build all --smoke`. Run the iOS scheme's unit and UI tests in Xcode. Use `--release-core` to force optimized links. Xcode Release enables both Kotlin/Native and Swift optimizations. The macOS package path stays the same in both modes.

## Android

[dev-android.py](../../setup/dev-android.py) stages the [Android module template](android.yaml), sources, resources and generated build constants in `androidApp/build/toolchain/<variant>`. Use the [setup guide](../../setup/SETUP.md#android-build-and-tests) for commands, signing and outputs. The wrapper manages [Android bytecode processing](https://kotlin-toolchain.org/latest/user-guide/advanced/jdk-provisioning/) internally, including its Gradle installation.

The test application includes the instrumentation runner and its own copy of the app. For local JVM tests, [android-test-support](android-test-support/src/Main.kt) generates default-value platform stubs. The runner adds those and the generated R classes to test resources. SDK lint uses the Android compiler's resolved libraries and the lint checks inside their AARs. The runner reads the SDK levels from the module template. When upgrading the toolchain, verify the task names, compile input metadata, R JAR and mapping locations against a fresh build. The release runner signs with the SDK and JDK tools using environment variables, without writing signing passwords into the staged project.
