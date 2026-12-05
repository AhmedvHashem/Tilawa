package com.hashem.tilawa.data.local

import kotlinx.io.buffered
import kotlinx.io.files.Path
import kotlinx.io.files.SystemFileSystem
import kotlinx.io.writeString

/**
 * Keeps an uncaught shared-core exception in `crash.log` beside the library
 * documents. A native crash report shows only the runtime's abort; this keeps
 * the Kotlin stack. Kotlin/Native installs it once per process; on Android
 * the platform's own crash reporting covers the JVM.
 */
internal expect fun recordUncaughtCrashes()

internal fun appendCrash(directory: Path, error: Throwable, at: String) {
    SystemFileSystem.createDirectories(directory)
    SystemFileSystem.sink(Path(directory, "crash.log"), append = true).buffered().use {
        it.writeString("$at ${error.stackTraceToString()}\n")
    }
}
