package bridges

import org.jetbrains.amper.plugins.Classpath
import org.jetbrains.amper.plugins.Configurable
import org.jetbrains.amper.plugins.Input
import org.jetbrains.amper.plugins.TaskAction
import java.nio.file.Path
import kotlin.io.path.*

@Configurable
interface SwiftSettings {
    val rootPackage: String
}

@TaskAction
fun exportSwiftPackage(settings: SwiftSettings, @Input sources: Path, @Input tools: Classpath) {
    Core(sources, Target.MAC).locked {
        export(tools, settings.rootPackage)
        packageMac()
    }
}

@TaskAction
fun embedSwiftExportForXcode(settings: SwiftSettings, @Input sources: Path, @Input tools: Classpath) {
    val target = when (System.getenv("PLATFORM_NAME")) {
        "iphoneos" -> Target.IOS
        "iphonesimulator" -> Target.SIM
        else -> error("Invoke embedSwiftExportForXcode from an iOS Xcode build phase")
    }
    Core(sources, target).locked {
        export(tools, settings.rootPackage)
        embed()
    }
}

private fun Core.export(tools: Classpath, rootPackage: String) {
    compile()
    val generated = work.resolve("generated")
    check(generated.toFile().deleteRecursively())
    generated.createDirectories()
    generated.runJava(tools.resolvedFiles.toList(), "ExportKt", home.toString(), target.konan, klib.toString(),
        libraries.single { it.name.startsWith("kotlinx-serialization-core-") }.toString(),
        libraries.single { it.name.startsWith("kotlinx-coroutines-core-") }.toString(), rootPackage)
    val kotlin = generated.toFile().walk().filter { it.extension == "kt" }.map { it.toPath() }.toList()
    link("static", "KotlinBridges_Shared", listOf(
        "-Xbinary=swiftExport=true", "-Xbinary=cInterfaceMode=none",
        "-opt-in=kotlin.native.internal.InternalForKotlinNative",
        "-opt-in=kotlinx.cinterop.ExperimentalForeignApi", "-opt-in=kotlin.experimental.ExperimentalNativeApi"
    ), kotlin)
}

private val swiftModules = listOf("ExportedKotlinPackages", "KotlinRuntimeSupport",
    "KotlinCoroutineSupport", "Serialization", "Shared")

private fun Core.stageSources(): Path {
    val generated = work.resolve("generated")
    val sources = work.resolve("Sources")
    check(sources.toFile().deleteRecursively())
    val files = generated.toFile().walk().filter { it.isFile }.toList()
    for (name in swiftModules) {
        val source = files.single { it.name == "$name.swift" }
        source.toPath().copyTo(sources.resolve(name).createDirectories().resolve(source.name))
    }
    val headers = mapOf(
        "KotlinRuntime" to home.resolve("konan/swift_export/kotlin_runtime/KotlinBase.h"),
        "KotlinRuntimeSupportBridge" to files.single { it.name == "KotlinRuntimeSupport.h" }.toPath(),
        "KotlinCoroutineSupportBridge" to files.single { it.name == "KotlinCoroutineSupport.h" }.toPath(),
        "KotlinBridges_Shared" to files.single { it.name == "Shared.h" }.toPath()
    )
    for ((name, header) in headers) {
        val dir = sources.resolve(name)
        val include = dir.resolve("include").createDirectories()
        dir.resolve("bridge.c").writeText("// Header-only SwiftPM target\n")
        header.copyTo(include.resolve(header.name))
        include.resolve("module.modulemap").writeText("module $name { header \"${header.name}\" export * }\n")
    }
    return sources
}

private fun Core.packageMac() {
    val src = stageSources()
    val packageDir = work.resolve("package")
    check(packageDir.toFile().deleteRecursively())
    packageDir.createDirectories()
    val binary = "KotlinBridges_Shared"
    work.runTool("xcodebuild", "-create-xcframework", "-library", "$work/lib$binary.a",
        "-headers", "$src/$binary/include", "-output", "$packageDir/$binary.xcframework")
    check(src.resolve(binary).toFile().deleteRecursively())
    src.moveTo(packageDir.resolve("Sources"))
    root.resolve("toolchain/apple/Package.swift.template").copyTo(packageDir.resolve("Package.swift"))
    recordLinkMode(packageDir)
    val output = shared.resolve("build/SwiftPackage/Release")
    output.parent.createDirectories()
    check(output.toFile().deleteRecursively())
    packageDir.moveTo(output)
}

// Xcode adds BUILT_PRODUCTS_DIR to Swift's module and library search paths.
// Link the merged archive automatically when a consumer imports Shared.
private fun Core.embed() {
    val products = Path.of(checkNotNull(System.getenv("BUILT_PRODUCTS_DIR"))).createDirectories()
    val sdk = checkNotNull(System.getenv("SDKROOT"))
    val suffix = if (target == Target.SIM) "-simulator" else ""
    val triple = "arm64-apple-ios${checkNotNull(System.getenv("IPHONEOS_DEPLOYMENT_TARGET"))}$suffix"
    val src = stageSources()
    val flags = mutableListOf("-sdk", sdk, "-target", triple, "-package-name", "SharedPackage",
        "-parse-as-library", "-I", products.toString())
    flags += if (release) "-O" else "-g"
    for (dir in src.listDirectoryEntries()) {
        val include = dir.resolve("include")
        if (!include.exists()) continue
        val dest = products.resolve(dir.name)
        include.toFile().copyRecursively(dest.toFile(), overwrite = true)
        flags += listOf("-I", dest.toString())
    }
    val objects = mutableListOf<String>()
    for (name in swiftModules) {
        val output = products.resolve("$name.swiftmodule").createDirectories()
        val obj = "$name.o"
        work.runTool("xcrun", "swiftc", *flags.toTypedArray(), "-module-name", name,
            "-module-link-name", "Shared", "-emit-module", "-emit-module-path",
            "$output/arm64-apple-ios$suffix.swiftmodule", "-emit-object", "-o", obj, "$src/$name/$name.swift")
        objects += obj
    }
    work.runTool("xcrun", "libtool", "-static", "-o", "$products/libShared.a",
        "libKotlinBridges_Shared.a", *objects.toTypedArray())
}
