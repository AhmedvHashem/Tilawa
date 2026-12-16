package com.hashem.tilawa.platform

import android.content.Context
import android.os.SystemClock
import android.util.Log
import com.hashem.tilawa.BuildConfig
import com.hashem.tilawa.domain.model.QuranErrorCode
import io.sentry.ITransaction
import io.sentry.Sentry
import io.sentry.SentryBaseEvent
import io.sentry.SentryEvent
import io.sentry.SentryOptions
import io.sentry.android.core.SentryAndroid
import io.sentry.android.core.SentryAndroidOptions
import io.sentry.protocol.SentryTransaction

/**
 * Privacy-compliant diagnostics and local logging.
 *
 * Local logs always run; Sentry crash reports, release health sessions, and
 * `first-audio` timing transactions initialize strictly after explicit listener
 * consent when a DSN is configured at build time (`sentryDsn` Gradle property or
 * `SENTRY_DSN_ANDROID` environment variable). Never logs or transmits reciter,
 * surah, request URLs, breadcrumbs, locale, time zone, or search queries.
 */
object Diagnostics {
    private const val TAG = "Tilawa"

    @Volatile
    private var appContext: Context? = null

    private val dsn: String
        get() = BuildConfig.SENTRY_DSN.trim()

    val isAvailable: Boolean
        get() = dsn.isNotEmpty()

    fun attach(context: Context) {
        appContext = context.applicationContext
    }

    fun applyConsent(sharing: Boolean) {
        if (!isAvailable) return
        val context = appContext ?: return
        try {
            if (sharing && !Sentry.isEnabled()) {
                SentryAndroid.init(context) { options ->
                    configureOptions(
                        options = options,
                        dsn = dsn,
                        versionName = BuildConfig.VERSION_NAME,
                    )
                }
            } else if (!sharing && Sentry.isEnabled()) {
                Sentry.close()
            }
        } catch (_: Throwable) {
            // Keep app startup and Settings toggle resilient if Sentry init/close fails.
        }
    }

    internal fun configureOptions(
        options: SentryAndroidOptions,
        dsn: String,
        versionName: String,
    ) {
        options.dsn = dsn
        options.release = "tilawa-android@$versionName"
        @Suppress("DEPRECATION")
        options.isSendDefaultPii = false
        options.maxBreadcrumbs = 0
        options.beforeBreadcrumb = SentryOptions.BeforeBreadcrumbCallback { _, _ -> null }
        options.isEnableAutoSessionTracking = true
        options.tracesSampleRate = 1.0
        options.isAttachScreenshot = false
        options.isAttachViewHierarchy = false
        options.isEnableUserInteractionTracing = false
        options.isEnableUserInteractionBreadcrumbs = false
        options.isEnableActivityLifecycleBreadcrumbs = false
        options.isEnableAppComponentBreadcrumbs = false
        options.isEnableAppLifecycleBreadcrumbs = false
        options.isEnableSystemEventBreadcrumbs = false
        options.isEnableNetworkEventBreadcrumbs = false
        options.isEnableAutoActivityLifecycleTracing = false
        options.isEnableFramesTracking = false
        options.isEnableRootCheck = false
        options.beforeSend = SentryOptions.BeforeSendCallback { event: SentryEvent, _ ->
            // Provider errors can embed the full recording URL in their message.
            event.message = null
            event.exceptions?.forEach { it.value = null }
            scrubBaseEvent(event)
            event
        }
        options.beforeSendTransaction = SentryOptions.BeforeSendTransactionCallback { transaction: SentryTransaction, _ ->
            scrubBaseEvent(transaction)
            transaction
        }
    }

    internal fun scrubBaseEvent(event: SentryBaseEvent) {
        event.serverName = null
        event.request = null
        event.breadcrumbs = null
        event.user = null
        event.contexts.device?.let { device ->
            device.name = null
            device.locale = null
            device.timezone = null
        }
    }

    internal fun startFirstAudioTransaction(): ITransaction? = try {
        if (Sentry.isEnabled()) {
            Sentry.startTransaction("first-audio", "playback.start")
        } else {
            null
        }
    } catch (_: Throwable) {
        null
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
    private val transaction: ITransaction? = Diagnostics.startFirstAudioTransaction()
    private var finished = false

    fun end() {
        if (finished) return
        finished = true
        val elapsedMs = (SystemClock.elapsedRealtime() - startedAtMs).coerceAtLeast(0L)
        Diagnostics.logInfo("First audio after $elapsedMs ms")
        try {
            transaction?.finish()
        } catch (_: Throwable) {
        }
    }
}
