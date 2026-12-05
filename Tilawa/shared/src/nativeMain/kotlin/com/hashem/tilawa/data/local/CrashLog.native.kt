@file:OptIn(ExperimentalNativeApi::class, ExperimentalTime::class)

package com.hashem.tilawa.data.local

import kotlin.experimental.ExperimentalNativeApi
import kotlin.native.ReportUnhandledExceptionHook
import kotlin.native.setUnhandledExceptionHook
import kotlin.time.Clock
import kotlin.time.ExperimentalTime

private val crashHook: Unit by lazy {
    var previous: ReportUnhandledExceptionHook? = null
    previous = setUnhandledExceptionHook { error ->
        runCatching { appendCrash(tilawaStateDirectory(), error, Clock.System.now().toString()) }
        // Setting a hook replaces the runtime's own report to stderr.
        error.printStackTrace()
        previous?.invoke(error)
    }
}

internal actual fun recordUncaughtCrashes() = crashHook
