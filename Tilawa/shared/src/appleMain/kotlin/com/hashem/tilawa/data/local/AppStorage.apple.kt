@file:OptIn(kotlinx.cinterop.ExperimentalForeignApi::class)

package com.hashem.tilawa.data.local

import kotlinx.cinterop.toKString
import kotlinx.io.files.Path
import platform.Foundation.NSApplicationSupportDirectory
import platform.Foundation.NSHomeDirectory
import platform.Foundation.NSSearchPathForDirectoriesInDomains
import platform.Foundation.NSUserDomainMask
import platform.posix.getenv

internal actual fun tilawaStateDirectory(): Path {
    val override = getenv("TILAWA_STATE_DIR")?.toKString()
    if (!override.isNullOrBlank()) return Path(override)
    val base = NSSearchPathForDirectoriesInDomains(
        directory = NSApplicationSupportDirectory,
        domainMask = NSUserDomainMask,
        expandTilde = true,
    ).firstOrNull() as? String ?: NSHomeDirectory()
    return Path(base, "Tilawa")
}
