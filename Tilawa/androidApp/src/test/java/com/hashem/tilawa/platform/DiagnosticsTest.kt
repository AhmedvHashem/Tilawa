package com.hashem.tilawa.platform

import com.google.common.truth.Truth.assertThat
import io.sentry.Breadcrumb
import io.sentry.Hint
import io.sentry.Sentry
import io.sentry.SentryEvent
import io.sentry.android.core.SentryAndroidOptions
import io.sentry.protocol.Device
import io.sentry.protocol.Request
import io.sentry.protocol.SentryException
import io.sentry.protocol.User
import org.junit.Test
import java.util.TimeZone

class DiagnosticsTest {

    @Test
    fun diagnosticsRemainsUnavailableWithoutConfiguredDsn() {
        assertThat(Diagnostics.isAvailable).isFalse()
        assertThat(Sentry.isEnabled()).isFalse()
    }

    @Test
    fun configureOptionsEnforcesPrivacyConstraints() {
        val options = SentryAndroidOptions()
        Diagnostics.configureOptions(
            options = options,
            dsn = "https://public@example.ingest.sentry.io/1",
            versionName = "0.2.0",
        )

        assertThat(options.dsn).isEqualTo("https://public@example.ingest.sentry.io/1")
        assertThat(options.release).isEqualTo("tilawa-android@0.2.0")
        @Suppress("DEPRECATION")
        assertThat(options.isSendDefaultPii).isFalse()
        assertThat(options.maxBreadcrumbs).isEqualTo(0)
        assertThat(options.beforeBreadcrumb!!.execute(Breadcrumb("test"), Hint())).isNull()
        assertThat(options.isEnableAutoSessionTracking).isTrue()
        assertThat(options.tracesSampleRate).isEqualTo(1.0)
        assertThat(options.isAttachScreenshot).isFalse()
        assertThat(options.isAttachViewHierarchy).isFalse()
        assertThat(options.isEnableUserInteractionTracing).isFalse()
        assertThat(options.isEnableUserInteractionBreadcrumbs).isFalse()
        assertThat(options.isEnableActivityLifecycleBreadcrumbs).isFalse()
        assertThat(options.isEnableAppComponentBreadcrumbs).isFalse()
        assertThat(options.isEnableAppLifecycleBreadcrumbs).isFalse()
        assertThat(options.isEnableSystemEventBreadcrumbs).isFalse()
        assertThat(options.isEnableNetworkEventBreadcrumbs).isFalse()
        assertThat(options.isEnableAutoActivityLifecycleTracing).isFalse()
        assertThat(options.isEnableFramesTracking).isFalse()
        assertThat(options.isEnableRootCheck).isFalse()
        assertThat(options.beforeSend).isNotNull()
        assertThat(options.beforeSendTransaction).isNotNull()
    }

    @Test
    fun beforeSendScrubsLocaleTimezoneDeviceNameHostRequestBreadcrumbsAndUser() {
        val options = SentryAndroidOptions()
        Diagnostics.configureOptions(
            options = options,
            dsn = "https://public@example.ingest.sentry.io/1",
            versionName = "0.2.0",
        )

        val event = SentryEvent().apply {
            exceptions = listOf(SentryException().apply { value = "Failed to play /001.mp3" })
            serverName = "pixel-host"
            request = Request().apply { url = "https://mp3quran.net/surah/001.mp3" }
            addBreadcrumb(Breadcrumb("Opened Al-Fatihah"))
            user = User().apply { ipAddress = "1.2.3.4" }
            contexts.setDevice(
                Device().apply {
                    name = "Hashem's Pixel 6"
                    locale = "ar_EG"
                    timezone = TimeZone.getTimeZone("Africa/Cairo")
                    model = "Pixel 6"
                }
            )
        }

        val scrubbed = options.beforeSend!!.execute(event, Hint())!!
        assertThat(scrubbed.exceptions!!.single().value).isNull()
        assertThat(scrubbed.serverName).isNull()
        assertThat(scrubbed.request).isNull()
        assertThat(scrubbed.breadcrumbs).isNull()
        assertThat(scrubbed.user).isNull()
        assertThat(scrubbed.contexts.device?.name).isNull()
        assertThat(scrubbed.contexts.device?.locale).isNull()
        assertThat(scrubbed.contexts.device?.timezone).isNull()
        assertThat(scrubbed.contexts.device?.model).isEqualTo("Pixel 6")
    }
}
