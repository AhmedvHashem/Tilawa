package com.hashem.tilawa.platform

import android.os.SystemClock
import android.util.Log
import com.hashem.tilawa.BuildConfig
import com.hashem.tilawa.domain.model.QuranErrorCode

/**
 * Privacy-compliant diagnostics and local logging.
 *
 * Logs only coarse error codes and first-audio latency — never reciter,
 * surah, request URLs, or search queries.
 */
object Diagnostics {
    private const val TAG = "Tilawa"

    // Flip to true only once a real Sentry Android SDK is integrated and wired in applyConsent.
    private fun hasSdk(): Boolean = false

    private val hasDsn: Boolean
        get() = BuildConfig.SENTRY_DSN.isNotBlank()

    val isAvailable: Boolean
        get() = hasSdk() && hasDsn

    fun applyConsent(sharing: Boolean) {
        if (!isAvailable) return
        logInfo(if (sharing) "Diagnostics consent granted" else "Diagnostics consent declined")
    }

    fun logInfo(message: String) {
        try {
            Log.i(TAG, message)
        } catch (_: Throwable) {
        }
    }

    fun logQuranFailure(context: String, code: QuranErrorCode?) {
        try {
            Log.e(TAG, "$context failed: code=${code?.name ?: "UNKNOWN"}")
        } catch (_: Throwable) {
        }
    }

    fun logPlaybackFailure(errorCodeName: String?) {
        try {
            Log.e(TAG, "Playback failed: code=${errorCodeName ?: "UNKNOWN"}")
        } catch (_: Throwable) {
        }
    }

    fun logError(context: String, code: String) {
        try {
            Log.e(TAG, "$context failed: $code")
        } catch (_: Throwable) {
        }
    }
}

/** Measures elapsed milliseconds from playback start request to first audible playback. */
class FirstAudioTimer {
    private val startedAtMs = SystemClock.elapsedRealtime()
    private var finished = false

    fun end() {
        if (finished) return
        finished = true
        val elapsedMs = (SystemClock.elapsedRealtime() - startedAtMs).coerceAtLeast(0L)
        Diagnostics.logInfo("First audio after $elapsedMs ms")
    }
}
