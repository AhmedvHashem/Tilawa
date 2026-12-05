package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.appendCrash
import kotlinx.io.buffered
import kotlinx.io.files.Path
import kotlinx.io.files.SystemFileSystem
import kotlinx.io.files.SystemTemporaryDirectory
import kotlinx.io.readString
import kotlin.random.Random
import kotlin.test.Test
import kotlin.test.assertTrue

class CrashLogTest {
    @Test
    fun eachCrashIsAppendedWithItsTime() {
        val directory = Path(SystemTemporaryDirectory, "tilawa-crash-${Random.nextLong().toULong()}")
        val file = Path(directory, "crash.log")
        try {
            appendCrash(directory, IllegalStateException("first"), "t1")
            appendCrash(directory, IllegalStateException("second"), "t2")

            val log = SystemFileSystem.source(file).buffered().use { it.readString() }
            val first = log.indexOf("t1 ")
            val second = log.indexOf("t2 ")
            assertTrue(first == 0 && second > first, log)
            assertTrue("IllegalStateException: first" in log.substring(first, second), log)
            assertTrue("IllegalStateException: second" in log.substring(second), log)
        } finally {
            if (SystemFileSystem.exists(file)) SystemFileSystem.delete(file)
            if (SystemFileSystem.exists(directory)) SystemFileSystem.delete(directory)
        }
    }
}
