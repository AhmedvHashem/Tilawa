package com.hashem.tilawa.playback

import android.media.MediaDataSource
import android.media.MediaMetadataRetriever
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import java.util.concurrent.ConcurrentHashMap

/**
 * Reads surah track durations off the main thread on demand using [MediaMetadataRetriever]
 * with bounded concurrency and session-level caching, since MP3Quran lists no durations.
 */
class SurahLengths(
    /** The bytes of a saved surah, which are read without a connection. Null for a stream. */
    private val savedAudio: (String) -> MediaDataSource? = { null },
    private val probe: suspend (String) -> Long? = { probeDurationMs(it, savedAudio(it)) },
) {
    private class ProbeEntry(val deferred: Deferred<Long?>) {
        var waiters: Int = 0
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val gate = Semaphore(permits = 3)
    private val known = ConcurrentHashMap<String, Long>()
    private val lock = Any()
    private val inFlight = HashMap<String, ProbeEntry>()

    suspend fun durationMs(url: String): Long? {
        known[url]?.let { return it }

        val entry: ProbeEntry
        val shouldStart: Boolean
        synchronized(lock) {
            val existing = inFlight[url]
            if (existing != null && !existing.deferred.isCancelled) {
                entry = existing
                shouldStart = false
            } else {
                var created: ProbeEntry? = null
                val deferred = scope.async(start = CoroutineStart.LAZY) {
                    try {
                        val probed = gate.withPermit {
                            probe(url)
                        }
                        if (probed != null && probed > 0L) {
                            known[url] = probed
                        }
                        probed
                    } finally {
                        synchronized(lock) {
                            if (inFlight[url] === created) {
                                inFlight.remove(url)
                            }
                        }
                    }
                }
                created = ProbeEntry(deferred)
                inFlight[url] = created
                entry = created
                shouldStart = true
            }
            entry.waiters += 1
        }

        if (shouldStart) {
            entry.deferred.start()
        }

        var cancelled: CancellationException? = null
        return try {
            entry.deferred.await()
        } catch (e: CancellationException) {
            cancelled = e
            throw e
        } finally {
            val toCancel = synchronized(lock) {
                entry.waiters -= 1
                if (cancelled != null && entry.waiters <= 0 && inFlight[url] === entry) {
                    inFlight.remove(url)
                    entry.deferred
                } else {
                    null
                }
            }
            toCancel?.cancel(cancelled)
        }
    }

    companion object {
        private fun probeDurationMs(url: String, saved: MediaDataSource?): Long? {
            val retriever = MediaMetadataRetriever()
            return try {
                if (saved != null) retriever.setDataSource(saved) else retriever.setDataSource(url, emptyMap())
                val raw = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)
                raw?.toLongOrNull()?.takeIf { it > 0L }
            } catch (_: Exception) {
                null
            } finally {
                try {
                    retriever.release()
                } catch (_: Exception) {
                }
            }
        }
    }
}
