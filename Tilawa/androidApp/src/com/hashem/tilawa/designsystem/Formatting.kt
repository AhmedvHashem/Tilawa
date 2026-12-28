package com.hashem.tilawa.designsystem

import android.content.Context
import android.content.res.Configuration
import androidx.compose.runtime.Composable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.ui.platform.LocalConfiguration
import com.hashem.tilawa.R
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.SurahRecording
import java.text.DateFormat
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale

fun isArabicLocale(locale: Locale): Boolean =
    locale.language.equals("ar", ignoreCase = true)

fun Configuration.isArabicConfiguration(): Boolean {
    val locale = locales[0] ?: Locale.getDefault()
    return isArabicLocale(locale)
}

@Composable
@ReadOnlyComposable
fun isArabicUi(): Boolean = LocalConfiguration.current.isArabicConfiguration()

fun String.localizeDigits(isArabic: Boolean): String {
    if (!isArabic) return this
    return buildString(length) {
        for (ch in this@localizeDigits) {
            append(if (ch in '0'..'9') ('\u0660'.code + (ch.code - '0'.code)).toChar() else ch)
        }
    }
}

fun formatNumber(value: Int, isArabic: Boolean): String =
    value.toString().localizeDigits(isArabic)

/** Formats milliseconds as `0:22` or `1:12:04`, or `--:--` when negative/unknown. */
fun formatClockTime(ms: Long, isArabic: Boolean): String {
    if (ms < 0L) return "--:--"
    val totalSeconds = ms / 1000L
    val hours = totalSeconds / 3600L
    val minutes = (totalSeconds % 3600L) / 60L
    val seconds = totalSeconds % 60L
    val raw = if (hours > 0L) {
        String.format(Locale.US, "%d:%02d:%02d", hours, minutes, seconds)
    } else {
        String.format(Locale.US, "%d:%02d", minutes, seconds)
    }
    return raw.localizeDigits(isArabic)
}

/** Formats remaining duration as `−57:47` (using true minus sign U+2212). */
fun formatRemainingTime(positionMs: Long, durationMs: Long, isArabic: Boolean): String {
    if (durationMs <= 0L) return "--:--"
    val remaining = (durationMs - positionMs).coerceAtLeast(0L)
    return "\u2212${formatClockTime(remaining, isArabic)}"
}

// MARK: - Domain model display helpers

fun Reciter.displayName(isArabic: Boolean): String =
    if (isArabic) arabicName.ifBlank { name } else name

fun Chapter.displayName(isArabic: Boolean): String =
    if (isArabic) arabicName else name

fun Chapter.secondaryName(isArabic: Boolean): String? =
    if (isArabic) null else arabicName

fun Chapter.spokenName(isArabic: Boolean): String =
    secondaryName(isArabic)?.let { "${displayName(isArabic)}, $it" } ?: displayName(isArabic)

fun RecitationEdition.displayStyle(isArabic: Boolean): String =
    if (isArabic) arabicStyle else style

fun RecitationEdition.recordingName(isArabic: Boolean): String {
    val detail = if (isArabic) arabicVariant else variant
    val base = displayStyle(isArabic)
    val combined = if (!detail.isNullOrBlank()) "$base · $detail" else base
    return combined.localizeDigits(isArabic)
}

fun RecitationEdition.hasSurah(chapterId: Int): Boolean {
    if (chapterId !in 1..114) return false
    val bit = chapterId - 1
    return if (bit < 64) {
        (availableSurahsLow and (1L shl bit)) != 0L
    } else {
        (availableSurahsHigh and (1L shl (bit - 64))) != 0L
    }
}

val RecitationEdition.availableSurahCount: Int
    get() = java.lang.Long.bitCount(availableSurahsLow) + java.lang.Long.bitCount(availableSurahsHigh)

fun Riwayah.displayName(isArabic: Boolean): String =
    if (isArabic) arabicName else name

fun Riwayah.shortName(isArabic: Boolean): String =
    shortRiwayahName(displayName(isArabic))

fun Riwayah.readerSubtitle(isArabic: Boolean): String {
    val full = displayName(isArabic)
    val short = shortName(isArabic)
    return if (full.length > short.length) full.drop(short.length).trim() else ""
}

fun FavoriteReciter.displayName(isArabic: Boolean): String =
    if (isArabic) arabicName?.takeIf { it.isNotBlank() } ?: name else name

fun SurahRecording.displayReciterName(isArabic: Boolean): String =
    if (isArabic) reciterArabicName?.takeIf { it.isNotBlank() } ?: reciterName else reciterName

fun SurahRecording.displayStyle(isArabic: Boolean): String =
    if (isArabic) arabicStyle?.takeIf { it.isNotBlank() } ?: style else style

fun SurahRecording.riwayahShortName(isArabic: Boolean): String =
    shortRiwayahName(if (isArabic) arabicRiwayah?.takeIf { it.isNotBlank() } ?: riwayah else riwayah)

/** Which recording this is among a reciter's: two riwayat can share a style. */
fun SurahRecording.displayRecording(isArabic: Boolean): String = "${riwayahShortName(isArabic)} · ${displayStyle(isArabic)}"

fun shortRiwayahName(name: String): String {
    var result = name
    for (separator in listOf(" ʿan ", " A'n ", " عن ")) {
        val index = result.indexOf(separator)
        if (index >= 0) {
            result = result.substring(0, index)
        }
    }
    return result.trim()
}

fun QuranFailure.localizedMessage(context: Context): String = when (code) {
    QuranErrorCode.NETWORK -> context.getString(R.string.error_network)
    QuranErrorCode.EDITION_NOT_FOUND -> context.getString(R.string.error_edition_not_found)
    QuranErrorCode.SURAH_UNAVAILABLE -> context.getString(R.string.error_surah_unavailable)
}

object RelativeTimeFormatter {
    fun dayGroupTitle(context: Context, timestampMs: Long, nowMs: Long = System.currentTimeMillis()): String {
        val locale = context.resources.configuration.locales[0] ?: Locale.getDefault()
        val cal = Calendar.getInstance()
        val nowCal = Calendar.getInstance().apply { timeInMillis = nowMs }
        cal.timeInMillis = timestampMs

        if (isSameDay(cal, nowCal)) {
            return context.getString(R.string.history_today)
        }
        val yesterdayCal = (nowCal.clone() as Calendar).apply { add(Calendar.DAY_OF_YEAR, -1) }
        if (isSameDay(cal, yesterdayCal)) {
            return context.getString(R.string.history_yesterday)
        }
        val diffDays = daysBetween(cal, nowCal)
        if (diffDays in 0..6) {
            return context.getString(R.string.history_earlier_this_week)
        }
        return SimpleDateFormat("MMMM yyyy", locale).format(Date(timestampMs)).localizeDigits(isArabicLocale(locale))
    }

    fun historyTimestamp(context: Context, timestampMs: Long, nowMs: Long = System.currentTimeMillis()): String {
        val locale = context.resources.configuration.locales[0] ?: Locale.getDefault()
        val isArabic = isArabicLocale(locale)
        val deltaMs = (nowMs - timestampMs).coerceAtLeast(0L)
        if (deltaMs < 60_000L) {
            return context.getString(R.string.history_just_now)
        }
        if (deltaMs < 3_600_000L) {
            val mins = (deltaMs / 60_000L).toInt().coerceAtLeast(1)
            return context.getString(R.string.history_min_ago, formatNumber(mins, isArabic))
        }
        val cal = Calendar.getInstance().apply { timeInMillis = timestampMs }
        val nowCal = Calendar.getInstance().apply { timeInMillis = nowMs }
        val yesterdayCal = (nowCal.clone() as Calendar).apply { add(Calendar.DAY_OF_YEAR, -1) }
        if (isSameDay(cal, nowCal) || isSameDay(cal, yesterdayCal)) {
            return DateFormat.getTimeInstance(DateFormat.SHORT, locale)
                .format(Date(timestampMs))
                .localizeDigits(isArabic)
        }
        val diffDays = daysBetween(cal, nowCal)
        if (diffDays in 0..6) {
            return SimpleDateFormat("EEE", locale).format(Date(timestampMs))
        }
        return SimpleDateFormat("MMM d", locale).format(Date(timestampMs)).localizeDigits(isArabic)
    }

    fun collectionUpdatedLabel(context: Context, timestampMs: Long, nowMs: Long = System.currentTimeMillis()): String {
        val locale = context.resources.configuration.locales[0] ?: Locale.getDefault()
        val isArabic = isArabicLocale(locale)
        val deltaMs = (nowMs - timestampMs).coerceAtLeast(0L)
        if (deltaMs < 60_000L) {
            return context.getString(R.string.history_updated_just_now)
        }
        val cal = Calendar.getInstance().apply { timeInMillis = timestampMs }
        val nowCal = Calendar.getInstance().apply { timeInMillis = nowMs }
        val yesterdayCal = (nowCal.clone() as Calendar).apply { add(Calendar.DAY_OF_YEAR, -1) }
        if (isSameDay(cal, yesterdayCal)) {
            return context.getString(R.string.history_updated_yesterday)
        }
        val relative = when {
            deltaMs < 3_600_000L -> {
                val mins = (deltaMs / 60_000L).toInt().coerceAtLeast(1)
                context.getString(R.string.history_min_ago, formatNumber(mins, isArabic))
            }
            isSameDay(cal, nowCal) -> {
                DateFormat.getTimeInstance(DateFormat.SHORT, locale)
                    .format(Date(timestampMs))
                    .localizeDigits(isArabic)
            }
            else -> {
                val days = daysBetween(cal, nowCal).coerceAtLeast(1)
                if (days < 7) {
                    context.resources.getQuantityString(R.plurals.days_ago, days, formatNumber(days, isArabic))
                } else {
                    SimpleDateFormat("MMM d", locale).format(Date(timestampMs)).localizeDigits(isArabic)
                }
            }
        }
        return context.getString(R.string.history_updated_ago, relative)
    }

    private fun isSameDay(a: Calendar, b: Calendar): Boolean =
        a.get(Calendar.ERA) == b.get(Calendar.ERA) &&
            a.get(Calendar.YEAR) == b.get(Calendar.YEAR) &&
            a.get(Calendar.DAY_OF_YEAR) == b.get(Calendar.DAY_OF_YEAR)

    private fun daysBetween(past: Calendar, now: Calendar): Int {
        val p = (past.clone() as Calendar).apply {
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }
        val n = (now.clone() as Calendar).apply {
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }
        return ((n.timeInMillis - p.timeInMillis) / 86_400_000L).toInt()
    }
}
