package com.hashem.tilawa.domain.model

internal fun List<VerseTiming>?.validatedTiming(verseCount: Int): List<VerseTiming>? {
    val allSegments = this?.sortedBy { it.startMs } ?: return null
    if (allSegments.any { it.verseNumber !in 0..verseCount || it.startMs < 0 || it.endMs <= it.startMs }) return null
    if (allSegments.zipWithNext().any { (current, next) -> current.endMs > next.startMs }) return null
    val segments = allSegments.filter { it.verseNumber > 0 }
    if (segments.isEmpty()) return null
    if (segments.map { it.verseNumber }.toSet() != (1..verseCount).toSet()) return null
    return segments
}

/** The segment that started last at [positionMs], whether or not it has ended. */
private fun lastStarted(positionMs: Long, timing: List<VerseTiming>): VerseTiming? {
    var low = 0
    var high = timing.size - 1
    var candidate = -1
    while (low <= high) {
        val mid = (low + high) ushr 1
        if (timing[mid].startMs <= positionMs) {
            candidate = mid
            low = mid + 1
        } else {
            high = mid - 1
        }
    }
    return timing.getOrNull(candidate)
}

internal fun verseNumberAt(positionMs: Long, timing: List<VerseTiming>): Int? =
    lastStarted(positionMs, timing)?.takeIf { positionMs < it.endMs }?.verseNumber?.takeIf { it > 0 }

/** The verse whose recitation started last: it lasts through the silence after it. Null before the first. */
internal fun recitedVerseNumberAt(positionMs: Long, timing: List<VerseTiming>): Int? =
    lastStarted(positionMs, timing)?.verseNumber?.takeIf { it > 0 }
