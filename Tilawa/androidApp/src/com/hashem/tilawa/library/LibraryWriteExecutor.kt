package com.hashem.tilawa.library

import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.asCoroutineDispatcher
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

/**
 * Serializes all durable document mutations onto one background thread so
 * concurrent updates never interleave writes and can be flushed deterministically.
 */
interface LibraryWriteExecutor {
    val dispatcher: CoroutineDispatcher
    fun enqueue(block: () -> Unit)
    fun <T> runSync(block: () -> T): T
    fun flush()
}

class SingleThreadLibraryWriteExecutor : LibraryWriteExecutor {
    private val executor: ExecutorService = Executors.newSingleThreadExecutor { runnable ->
        Thread(runnable, "TilawaLibraryWriter").apply { isDaemon = true }
    }

    override val dispatcher: CoroutineDispatcher = executor.asCoroutineDispatcher()

    override fun enqueue(block: () -> Unit) {
        executor.execute(block)
    }

    override fun <T> runSync(block: () -> T): T {
        return executor.submit<T>(block).get()
    }

    override fun flush() {
        executor.submit {}.get()
    }
}
