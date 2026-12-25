package bridges

import java.io.File
import java.nio.channels.FileChannel
import java.nio.file.Path
import java.nio.file.StandardOpenOption.CREATE
import java.nio.file.StandardOpenOption.WRITE
import kotlin.io.path.*

val windows = System.getProperty("os.name").startsWith("Windows")

fun Path.runTool(vararg command: String) {
    val process = ProcessBuilder(*command).directory(toFile()).inheritIO().start()
    check(process.waitFor() == 0) { "${command.first()} failed in $this" }
}

// Keep processor and compiler classes out of the plugin classloader. A Java
// argument file also avoids Windows' command-line length limit.
fun Path.runJava(classpath: List<Path>, main: String, vararg args: String) {
    val file = resolve("java.args")
    val arguments = listOf("-cp", classpath.joinToString(File.pathSeparator), main) + args
    file.writeText(arguments.joinToString("\n") { "\"" + it.replace("\\", "\\\\").replace("\"", "\\\"") + "\"" })
    runTool(Path.of(System.getProperty("java.home"), "bin", "java").toString(), "@$file")
}

enum class Target(val platform: String, val konan: String) {
    MAC("macosArm64", "macos_arm64"),
    IOS("iosArm64", "ios_arm64"),
    SIM("iosSimulatorArm64", "ios_simulator_arm64"),
    LINUX("linuxX64", "linux_x64"),
    WINDOWS("mingwX64", "mingw_x64")
}

class Core(val sources: Path, val target: Target) {
    val release = System.getenv("TILAWA_RELEASE").toBoolean()
    val shared = sources.parent
    val root = shared.parent
    val work = shared.resolve("build/toolchain/${target.platform}")
    val module = work.resolve("shared")
    private val manifest = work.resolve("dependencies.txt")
    val libraries by lazy { manifest.readLines().filter(String::isNotBlank).map { Path.of(it) } }
    val home by lazy { libraries.single { it.name == "stdlib" }.parent.parent.parent }
    private val task = "compile${target.platform.replaceFirstChar { it.uppercase() }}Release"
    val klib = work.resolve("build/tasks/_shared_$task/shared.klib")

    // Debug and Release Xcode builds of one target share the staging directory.
    // Serialize whole runs, as Gradle's project lock did.
    fun <T> locked(block: Core.() -> T): T {
        work.createDirectories()
        FileChannel.open(work.resolveSibling("${target.platform}.lock"), CREATE, WRITE).use { channel ->
            channel.lock()
            return block()
        }
    }

    // Packaging scripts refuse a bridge that was not linked for release.
    fun recordLinkMode(dir: Path) = dir.resolve(".link-mode").writeText(if (release) "release" else "development")

    // KTC 0.15 exposes JVM classpaths to plugins but no native equivalent, so ask
    // konanc for its actual KLIB paths, including the platform and stdlib. That flag
    // needs an absolute path, which module.yaml cannot express, so build a fresh copy.
    fun compile() {
        check(module.toFile().deleteRecursively())
        module.createDirectories()
        work.resolve("project.yaml").writeText("modules: [shared]\n")
        root.resolve("libs.versions.toml").copyTo(work.resolve("libs.versions.toml"), overwrite = true)
        for (entry in shared.listDirectoryEntries().filter { it.name != "build" }) {
            entry.toFile().copyRecursively(module.resolve(entry.name).toFile())
        }
        val manifestPath = manifest.invariantSeparatorsPathString.replace("'", "''")
        module.resolve("module.yaml").appendText("""

            settings@${target.platform}:
              kotlin:
                freeCompilerArgs: ['-Xwrite-dependencies-of-produced-klib-to=$manifestPath']
        """.trimIndent() + "\n")
        val cli = root.resolve(if (windows) "kotlin.bat" else "kotlin").toString()
        root.runTool(cli, "task", "--project-dir=$work", ":shared:$task")
        check(manifest.exists() && klib.exists())
    }

    fun link(kind: String, output: String, options: List<String>, files: List<Path>) {
        val args = listOf("-target", target.konan, "-produce", kind, "-o", output, "-library", klib.toString()) +
            libraries.filter { !it.startsWith(home) }.flatMap { listOf("-library", it.toString()) } +
            (if (release) "-opt" else "-g") + options + files.map { it.toString() }
        val argFile = work.resolve("link.args")
        argFile.writeText(args.joinToString("\n") { "\"" + it.replace('\\', '/') + "\"" })
        work.runTool(home.resolve(if (windows) "bin/konanc.bat" else "bin/konanc").toString(), "@$argFile")
    }
}
