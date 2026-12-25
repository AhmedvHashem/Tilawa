package com.hashem.tilawa.library

import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.SurahRecording
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.util.concurrent.CopyOnWriteArrayList

sealed interface HistoryMutation {
    data class Removed(val recording: SurahRecording) : HistoryMutation
    data object Cleared : HistoryMutation
}

interface HistoryStore {
    fun sessions(): List<ListeningSession>
    fun recordSession(recording: SurahRecording, positionMs: Long, durationMs: Long, ayah: Int?, playedAtMs: Long)
    fun removeSession(recording: SurahRecording)
    fun clearHistory()
}

class QuranLibraryHistoryStore(private val library: QuranLibrary) : HistoryStore {
    override fun sessions(): List<ListeningSession> = library.sessions()
    override fun recordSession(
        recording: SurahRecording,
        positionMs: Long,
        durationMs: Long,
        ayah: Int?,
        playedAtMs: Long,
    ) = library.recordSession(recording, positionMs, durationMs, ayah, playedAtMs)

    override fun removeSession(recording: SurahRecording) = library.removeSession(recording)
    override fun clearHistory() = library.clearHistory()
}

/**
 * Listening history. The shared core owns the document and its rules; this
 * updates in-memory state immediately and serializes writes via [LibraryWriteExecutor].
 */
class ListeningHistory(
    private val store: HistoryStore,
    private val writeExecutor: LibraryWriteExecutor,
    private val clockMs: () -> Long = System::currentTimeMillis,
) {
    constructor(library: QuranLibrary, writeExecutor: LibraryWriteExecutor) :
        this(QuranLibraryHistoryStore(library), writeExecutor)

    private val lock = Any()
    private val listeners = CopyOnWriteArrayList<(HistoryMutation) -> Unit>()
    private val _sessions = MutableStateFlow(writeExecutor.runSync { store.sessions() })
    val sessions: StateFlow<List<ListeningSession>> = _sessions.asStateFlow()

    fun addMutationListener(listener: (HistoryMutation) -> Unit) {
        listeners.add(listener)
    }

    fun record(recording: SurahRecording, positionMs: Long, durationMs: Long, ayah: Int?) {
        val playedAtMs = clockMs()
        if (durationMs > 0L) {
            synchronized(lock) {
                val current = _sessions.value
                val position = positionMs.coerceIn(0L, durationMs)
                val previous = current.firstOrNull { it.recording.sameTrack(recording) }
                val sameRevision = previous != null && (
                    previous.recording.revision.isNullOrBlank() ||
                        recording.revision.isNullOrBlank() ||
                        previous.recording.revision == recording.revision
                    )
                val previousHeard = if (sameRevision) previous.heardFraction else 0.0
                val heard = maxOf(previousHeard, position.toDouble() / durationMs).coerceIn(0.0, 1.0)
                val mergedRecording = if (recording.revision == null && previous?.recording?.revision != null) {
                    recording.copy(revision = previous.recording.revision)
                } else {
                    recording
                }
                val session = ListeningSession(
                    recording = mergedRecording,
                    positionMs = position,
                    durationMs = durationMs,
                    ayah = ayah,
                    heardFraction = heard,
                    lastPlayedAtMs = playedAtMs,
                )
                val remaining = current.filterNot { it.recording.sameTrack(recording) }
                _sessions.value = if (remaining.isEmpty() || playedAtMs >= remaining.first().lastPlayedAtMs) {
                    listOf(session) + remaining
                } else {
                    (remaining + session).sortedByDescending { it.lastPlayedAtMs }
                }
            }
        }
        writeExecutor.enqueue {
            store.recordSession(recording, positionMs, durationMs, ayah, playedAtMs)
        }
    }

    fun remove(session: ListeningSession) {
        synchronized(lock) {
            val current = _sessions.value
            val next = current.filterNot { it.recording.sameTrack(session.recording) }
            if (next.size == current.size) return
            _sessions.value = next
        }
        val recording = session.recording
        for (listener in listeners) {
            listener(HistoryMutation.Removed(recording))
        }
        writeExecutor.enqueue {
            store.removeSession(recording)
        }
    }

    fun clearHistory() {
        synchronized(lock) {
            _sessions.value = emptyList()
        }
        for (listener in listeners) {
            listener(HistoryMutation.Cleared)
        }
        writeExecutor.enqueue {
            store.clearHistory()
        }
    }

    fun flush() {
        writeExecutor.flush()
    }
}

internal fun List<ListeningSession>.newestUnfinished(catalog: Catalog): ListeningSession? =
    firstOrNull { session ->
        val item = catalog.item(session.recording) ?: return@firstOrNull false
        session.resumePositionMs(item.edition.revision) > 0L
    }
