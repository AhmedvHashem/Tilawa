package bridges

import java.io.File
import java.nio.file.Path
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

    // A separate project keeps the existing KMP source layout intact. Stage a
    // fresh snapshot to propagate deleted files as well as edits.
    fun compile() {
        check(module.toFile().deleteRecursively())
        module.createDirectories()
        work.resolve("project.yaml").writeText("modules: [shared]\n")
        root.resolve("libs.versions.toml").copyTo(work.resolve("libs.versions.toml"), overwrite = true)
        for (set in listOf("common", "native", "apple", "mingwX64", "linuxX64", "android")) {
            val dir = if (set == "common") "src" else "src@$set"
            sources.resolve("${set}Main/kotlin").toFile().copyRecursively(module.resolve(dir).toFile())
        }
        sources.resolve("commonMain/resources").toFile().copyRecursively(module.resolve("resources").toFile())
        sources.resolve("commonTest/kotlin").toFile().copyRecursively(module.resolve("test").toFile())
        val yaml = root.resolve("toolchain/core.yaml").readText()
        val descriptor = module.resolve("module.yaml")
        descriptor.writeText(yaml)
        val cli = root.resolve(if (windows) "kotlin.bat" else "kotlin").toString()
        if (System.getenv("TILAWA_RUN_TESTS").toBoolean()) {
            root.runTool(cli, "test", "--project-dir=$work", "-p", target.platform)
        }
        // KTC 0.15 exposes JVM classpaths to plugins but no native equivalent.
        // Ask konanc for its actual KLIB paths, including the platform and stdlib.
        val manifestPath = manifest.invariantSeparatorsPathString.replace("'", "''")
        descriptor.appendText("""

            settings@${target.platform}:
              kotlin:
                freeCompilerArgs: ['-Xwrite-dependencies-of-produced-klib-to=$manifestPath']
        """.trimIndent() + "\n")
        root.runTool(cli, "task", "--project-dir=$work", ":shared:$task")
        check(manifest.exists() && klib.exists())
    }

    fun link(kind: String, output: String, options: List<String>, files: List<Path>) {
        val args = listOf("-target", target.konan, "-produce", kind, "-o", output, "-library", klib.toString()) +
            libraries.filter { !it.startsWith(home) }.flatMap { listOf("-library", it.toString()) } +
            (if (release) listOf("-opt") else emptyList()) + options + files.map { it.toString() }
        val argFile = work.resolve("link.args")
        argFile.writeText(args.joinToString("\n") { "\"" + it.replace('\\', '/') + "\"" })
        work.runTool(home.resolve(if (windows) "bin/konanc.bat" else "bin/konanc").toString(), "@$argFile")
    }
}
