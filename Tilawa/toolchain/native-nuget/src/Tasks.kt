package bridges

import org.jetbrains.amper.plugins.Classpath
import org.jetbrains.amper.plugins.Configurable
import org.jetbrains.amper.plugins.Input
import org.jetbrains.amper.plugins.TaskAction
import java.io.File
import java.nio.file.Path
import kotlin.io.path.*

@Configurable
interface NugetSettings {
    val rootPackage: String
    val packageId: String
    val version: String
    val includePackages: List<String>
}

@TaskAction
fun packNuget(settings: NugetSettings, @Input sources: Path, @Input tools: Classpath) {
    val target = when {
        windows -> Target.WINDOWS
        System.getProperty("os.name") == "Linux" -> Target.LINUX
        else -> error("Run packNuget on Windows x64 or Linux x64")
    }
    require(settings.packageId.matches(Regex("[A-Za-z_][A-Za-z0-9_]*(\\.[A-Za-z_][A-Za-z0-9_]*)+")))
    require(settings.version.matches(Regex("[0-9]+\\.[0-9]+\\.[0-9]+")))
    val library = "kn_" + settings.packageId.lowercase().replace('.', '_')
    val jars = tools.resolvedFiles.toList()
    Core(sources, target).locked {
        compile()
        generateBindings(jars, settings, library)
        pack(jars, settings, library)
    }
}

private fun Core.generateBindings(tools: List<Path>, settings: NugetSettings, library: String) {
    val out = work.resolve("bindings")
    check(out.toFile().deleteRecursively())
    for (dir in listOf("classes", "kotlin", "resources", "cache")) out.resolve(dir).createDirectories()
    val roots = listOf("src", "src@native", "src@${target.platform}").map { module.resolve(it) }
    val options = listOf(
        "nuget.libraryName=$library",
        "nuget.namespace=${settings.packageId}",
        "nuget.className=${settings.packageId}Native",
        "nuget.rootPackage=${settings.rootPackage}",
        "nuget.includePackages=${settings.includePackages.joinToString(",")}"
    )
    work.runJava(tools, "com.google.devtools.ksp.cmdline.KSPNativeMain",
        "-target", target.konan, "-module-name", "shared",
        "-source-roots", roots.joinToString(File.pathSeparator),
        "-libraries", libraries.joinToString(File.pathSeparator),
        "-project-base-dir", module.toString(), "-output-base-dir", out.toString(),
        "-caches-dir", "$out/cache", "-class-output-dir", "$out/classes",
        "-kotlin-output-dir", "$out/kotlin", "-resource-output-dir", "$out/resources",
        "-language-version", "2.5", "-api-version", "2.5",
        "-processor-options", options.joinToString(File.pathSeparator),
        processor(tools).toString())
    check(out.resolve("resources/Interop.cs").isRegularFile()) { "Missing C# bindings" }
}

private fun processor(tools: List<Path>) = tools.single { it.name.startsWith("nuget-processor-") }

private fun Core.pack(tools: List<Path>, settings: NugetSettings, library: String) {
    val id = settings.packageId
    // The C# interop must match the processor that generated the bindings.
    val interop = processor(tools).nameWithoutExtension.removePrefix("nuget-processor-")
    val runtime = libraries.single { it.name.startsWith("nuget-runtime-") }
    val flags = if (windows) listOf("-lmsvcrt", "-static-libgcc", "-static-libstdc++", "-lole32")
                else listOf("--as-needed", "--exclude-libs=ALL")
    val bridges = work.resolve("bindings/kotlin").toFile().walk().filter { it.extension == "kt" }.map { it.toPath() }.toList()
    check(bridges.isNotEmpty()) { "Missing Kotlin/Native bridge" }
    link("dynamic", library,
        listOf("-Xexport-library=$runtime") + flags.flatMap { listOf("-linker-option", it) }, bridges)

    val rid = if (windows) "win-x64" else "linux-x64"
    val binary = if (windows) "$library.dll" else "lib$library.so"
    work.resolve("_._").writeText("")
    work.resolve("$id.targets").writeText(
        "<Project><PropertyGroup><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>")
    val spec = work.resolve("$id.nuspec")
    spec.writeText("""
        <package>
          <metadata>
            <id>$id</id>
            <version>${settings.version}</version>
            <authors>${id.substringBeforeLast('.')}</authors>
            <description>Kotlin/Native bindings for $id</description>
            <dependencies>
              <group targetFramework="net10.0">
                <dependency id="Xxfast.Kotlin.Native.Interop" version="[$interop]" />
              </group>
            </dependencies>
            <contentFiles><files include="cs/net10.0/**/*.cs" buildAction="Compile" /></contentFiles>
          </metadata>
          <files>
            <file src="bindings/resources/Interop.cs" target="contentFiles/cs/net10.0" />
            <file src="$id.targets" target="build" />
            <file src="_._" target="lib/net10.0" />
            <file src="$binary" target="runtimes/$rid/native" />
          </files>
        </package>
    """.trimIndent())
    val output = shared.resolve("build/nuget")
    work.runTool("dotnet", "pack", spec.toString(), "--output", output.toString())
    recordLinkMode(output)
}
