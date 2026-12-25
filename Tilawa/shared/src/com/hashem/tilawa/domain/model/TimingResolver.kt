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

internal fun verseNumberAt(positionMs: Long, timing: List<VerseTiming>): Int? {
    if (timing.isEmpty()) return null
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
    if (candidate >= 0) {
        val segment = timing[candidate]
        if (positionMs >= segment.startMs && positionMs < segment.endMs) {
            return segment.verseNumber.takeIf { it > 0 }
        }
    }
    return null
}
