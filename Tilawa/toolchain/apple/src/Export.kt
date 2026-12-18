import java.nio.file.Path
import kotlin.system.exitProcess
import org.jetbrains.kotlin.konan.target.Distribution
import org.jetbrains.kotlin.konan.target.KonanTarget
import org.jetbrains.kotlin.swiftexport.standalone.*
import org.jetbrains.kotlin.swiftexport.standalone.config.*

fun main(args: Array<String>) {
    val (home, target, klib) = args
    val api = InputModule(
        name = "Shared",
        path = Path.of(klib),
        config = SwiftModuleConfig(
            bridgeModuleName = "KotlinBridges",
            rootPackage = args[5],
            exportMode = SwiftModuleExportMode.Full
        )
    )
    val options = SwiftExportConfig(
        outputPath = Path.of("swift").toAbsolutePath(),
        enableCoroutinesSupport = true,
        distribution = Distribution(home),
        konanTarget = when (target) {
            "macos_arm64" -> KonanTarget.MACOS_ARM64
            "ios_arm64" -> KonanTarget.IOS_ARM64
            "ios_simulator_arm64" -> KonanTarget.IOS_SIMULATOR_ARM64
            else -> error("Unknown Apple target $target")
        }
    )
    val serialization = InputModule(
        name = "Serialization",
        path = Path.of(args[3]),
        config = SwiftModuleConfig(exportMode = SwiftModuleExportMode.Excluded)
    )
    val coroutines = InputModule(
        name = "KotlinxCoroutinesCore",
        path = Path.of(args[4]),
        config = SwiftModuleConfig(exportMode = SwiftModuleExportMode.Excluded)
    )
    runCatching { runSwiftExport(setOf(api, serialization, coroutines), options).getOrThrow() }
        .onFailure { it.printStackTrace(); exitProcess(1) }
    // Standalone Analysis API keeps non-daemon threads alive.
    exitProcess(0)
}
