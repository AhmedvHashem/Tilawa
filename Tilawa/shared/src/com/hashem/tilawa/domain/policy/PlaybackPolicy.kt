package com.hashem.tilawa.domain.policy

import com.hashem.tilawa.domain.model.VerseTiming

/*
 * Transport decisions every player shares, so Previous, the āyah buttons and saved sessions behave
 * the same on each platform. Times are milliseconds of the current surah.
 */

/** Within this much of a surah's start, Previous goes to the previous surah instead of restarting. */
private const val PREVIOUS_SURAH_WINDOW_MS = 3_000L

/** A second or less of listening is not a session. */
private const val MINIMUM_SESSION_MS = 1_000L

/** A playing surah saves its session at most this often. */
private const val SESSION_SAVE_INTERVAL_MS = 10_000L

/** A seek to an āyah's start can report a position just before it. Count that as inside. */
private const val SEEK_MARGIN_MS = 50L

internal fun previousSurahGoesBack(positionMs: Long, index: Int): Boolean =
    index > 0 && positionMs <= PREVIOUS_SURAH_WINDOW_MS

internal fun recordsSession(positionMs: Long, durationMs: Long): Boolean =
    durationMs > 0 && positionMs > MINIMUM_SESSION_MS

internal fun periodicSaveDue(sinceLastSaveMs: Long): Boolean = sinceLastSaveMs > SESSION_SAVE_INTERVAL_MS

/** The last segment to have started by [positionMs], or -1 before the first. */
internal fun segmentIndexAt(positionMs: Long, timing: List<VerseTiming>): Int {
    var low = 0
    var high = timing.size
    while (low < high) {
        val mid = (low + high) ushr 1
        if (timing[mid].startMs <= positionMs + SEEK_MARGIN_MS) low = mid + 1 else high = mid
    }
    return low - 1
}

/** The next āyah's start, or null after the last so playback stays in this surah. */
internal fun nextAyahStartMs(positionMs: Long, timing: List<VerseTiming>): Long? =
    timing.getOrNull(segmentIndexAt(positionMs, timing) + 1)?.startMs

/** The previous āyah's start, or the surah's start from the first āyah or before it. */
internal fun previousAyahStartMs(positionMs: Long, timing: List<VerseTiming>): Long =
    timing.getOrNull(segmentIndexAt(positionMs, timing) - 1)?.startMs ?: 0
