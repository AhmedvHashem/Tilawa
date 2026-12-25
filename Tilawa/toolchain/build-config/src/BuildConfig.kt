import org.jetbrains.amper.plugins.ExecutionAvoidance
import org.jetbrains.amper.plugins.Output
import org.jetbrains.amper.plugins.TaskAction
import java.nio.file.Path
import kotlin.io.path.*

// Always runs because the toolchain does not track the environment.
@TaskAction(ExecutionAvoidance.Disabled)
fun generateBuildConfig(versionName: String, @Output output: Path) {
    val dsn = System.getenv("SENTRY_DSN_ANDROID").orEmpty()
    require(dsn.none { it in "\"\\$\n" }) { "Invalid SENTRY_DSN_ANDROID" }
    val source = """
        package com.hashem.tilawa

        internal object BuildConfig {
            const val VERSION_NAME = "$versionName"
            const val SENTRY_DSN = "$dsn"
        }
    """.trimIndent() + "\n"
    val file = output.createDirectories().resolve("BuildConfig.kt")
    if (!file.exists() || file.readText() != source) file.writeText(source)
}
