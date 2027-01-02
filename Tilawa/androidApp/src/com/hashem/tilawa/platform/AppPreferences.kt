package com.hashem.tilawa.platform

import android.content.Context
import android.content.SharedPreferences
import androidx.annotation.StringRes
import androidx.appcompat.app.AppCompatDelegate
import androidx.core.os.LocaleListCompat
import com.hashem.tilawa.R
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

enum class AppearanceChoice(
    val storageKey: String,
    @param:StringRes val titleRes: Int,
) {
    SYSTEM("system", R.string.settings_theme_system),
    LIGHT("light", R.string.settings_theme_light),
    DARK("dark", R.string.settings_theme_dark),
    ;

    companion object {
        fun fromStorage(raw: String?): AppearanceChoice =
            entries.firstOrNull { it.storageKey == raw } ?: SYSTEM
    }
}

enum class AccentChoice(
    val storageKey: String,
    @param:StringRes val titleRes: Int,
) {
    SYSTEM("system", R.string.settings_accent_system),
    GREEN("green", R.string.settings_accent_green),
    GOLD("gold", R.string.settings_accent_gold),
    ;

    companion object {
        fun fromStorage(raw: String?): AccentChoice =
            entries.firstOrNull { it.storageKey == raw } ?: SYSTEM
    }
}

enum class LanguageChoice(
    val tag: String?,
    @param:StringRes val titleRes: Int,
) {
    SYSTEM(null, R.string.settings_language_system),
    ENGLISH("en", R.string.settings_language_english),
    ARABIC("ar", R.string.settings_language_arabic),
    ;

    companion object {
        fun fromLocales(locales: LocaleListCompat): LanguageChoice {
            if (locales.isEmpty) return SYSTEM
            val tag = locales.toLanguageTags()
            return when {
                tag.startsWith("ar", ignoreCase = true) -> ARABIC
                tag.startsWith("en", ignoreCase = true) -> ENGLISH
                else -> SYSTEM
            }
        }
    }
}

/** What Now Playing shows besides the controls, one at a time: over them on a phone, beside them on a tablet. */
enum class NowPlayingPanel { QUEUE, READER }

class AppPreferences(context: Context) {
    private val prefs: SharedPreferences =
        context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    private val _appearance = MutableStateFlow(
        AppearanceChoice.fromStorage(prefs.getString(KEY_APPEARANCE, null))
    )
    val appearance: StateFlow<AppearanceChoice> = _appearance.asStateFlow()

    private val _accent = MutableStateFlow(
        AccentChoice.fromStorage(prefs.getString(KEY_ACCENT, null))
    )
    val accent: StateFlow<AccentChoice> = _accent.asStateFlow()

    private val _shareDiagnostics = MutableStateFlow(
        if (prefs.contains(KEY_SHARE_DIAGNOSTICS)) prefs.getBoolean(KEY_SHARE_DIAGNOSTICS, false) else null
    )
    val shareDiagnostics: StateFlow<Boolean?> = _shareDiagnostics.asStateFlow()

    private val _tabletPanel = MutableStateFlow(
        when (val stored = prefs.getString(KEY_PLAYER_PANEL, NowPlayingPanel.READER.name)) {
            NO_PANEL -> null
            else -> NowPlayingPanel.entries.firstOrNull { it.name == stored } ?: NowPlayingPanel.READER
        }
    )
    /** What a tablet's player shows beside its controls. It stays from one opening to the next. */
    val tabletPanel: StateFlow<NowPlayingPanel?> = _tabletPanel.asStateFlow()

    /** Larger on a tablet, which is read from further away. */
    private val defaultReaderTextSize = if (context.resources.configuration.smallestScreenWidthDp >= 600) 3 else 2
    private val _readerTextSize =
        MutableStateFlow(prefs.getInt(KEY_READER_TEXT_SIZE, defaultReaderTextSize).coerceIn(0, 4))
    /** The reader's text size as a step, 0 (smallest) to 4. */
    val readerTextSize: StateFlow<Int> = _readerTextSize.asStateFlow()

    private val _readerDimsOthers = MutableStateFlow(prefs.getBoolean(KEY_READER_DIMS_OTHERS, true))
    /** Whether the reader fades the āyāt around the recited one. */
    val readerDimsOthers: StateFlow<Boolean> = _readerDimsOthers.asStateFlow()

    private val _downloadLimitBytes = MutableStateFlow(prefs.getLong(KEY_DOWNLOAD_LIMIT, 0L).coerceAtLeast(0L))
    /** How much saved audio Tilawa may keep; 0 for no limit. */
    val downloadLimitBytes: StateFlow<Long> = _downloadLimitBytes.asStateFlow()

    private val _downloadsOnMobileData = MutableStateFlow(prefs.getBoolean(KEY_DOWNLOADS_ON_MOBILE_DATA, false))
    /** Whether surahs transfer on a metered network without being asked each time. */
    val downloadsOnMobileData: StateFlow<Boolean> = _downloadsOnMobileData.asStateFlow()

    fun setDownloadLimitBytes(bytes: Long) {
        val clamped = bytes.coerceAtLeast(0L)
        prefs.edit().putLong(KEY_DOWNLOAD_LIMIT, clamped).apply()
        _downloadLimitBytes.value = clamped
    }

    fun setDownloadsOnMobileData(allowed: Boolean) {
        prefs.edit().putBoolean(KEY_DOWNLOADS_ON_MOBILE_DATA, allowed).apply()
        _downloadsOnMobileData.value = allowed
    }

    fun setAppearance(choice: AppearanceChoice) {
        prefs.edit().putString(KEY_APPEARANCE, choice.storageKey).apply()
        _appearance.value = choice
    }

    fun setAccent(choice: AccentChoice) {
        prefs.edit().putString(KEY_ACCENT, choice.storageKey).apply()
        _accent.value = choice
    }

    fun setShareDiagnostics(sharing: Boolean) {
        prefs.edit().putBoolean(KEY_SHARE_DIAGNOSTICS, sharing).apply()
        _shareDiagnostics.value = sharing
        Diagnostics.applyConsent(sharing)
    }

    fun setTabletPanel(panel: NowPlayingPanel?) {
        prefs.edit().putString(KEY_PLAYER_PANEL, panel?.name ?: NO_PANEL).apply()
        _tabletPanel.value = panel
    }

    fun setReaderTextSize(step: Int) {
        val clamped = step.coerceIn(0, 4)
        prefs.edit().putInt(KEY_READER_TEXT_SIZE, clamped).apply()
        _readerTextSize.value = clamped
    }

    fun setReaderDimsOthers(dims: Boolean) {
        prefs.edit().putBoolean(KEY_READER_DIMS_OTHERS, dims).apply()
        _readerDimsOthers.value = dims
    }

    fun currentLanguage(): LanguageChoice =
        LanguageChoice.fromLocales(AppCompatDelegate.getApplicationLocales())

    fun setLanguage(choice: LanguageChoice) {
        val locales = if (choice.tag == null) {
            LocaleListCompat.getEmptyLocaleList()
        } else {
            LocaleListCompat.forLanguageTags(choice.tag)
        }
        AppCompatDelegate.setApplicationLocales(locales)
    }

    companion object {
        private const val PREFS_NAME = "tilawa_preferences"
        private const val KEY_APPEARANCE = "appearance"
        private const val KEY_ACCENT = "accent"
        private const val KEY_SHARE_DIAGNOSTICS = "shareDiagnostics"
        private const val KEY_PLAYER_PANEL = "player.panel"
        private const val NO_PANEL = "NONE"
        private const val KEY_READER_TEXT_SIZE = "reader.textSize"
        private const val KEY_READER_DIMS_OTHERS = "reader.dimsOthers"
        private const val KEY_DOWNLOAD_LIMIT = "downloads.limitBytes"
        private const val KEY_DOWNLOADS_ON_MOBILE_DATA = "downloads.onMetered"
    }
}
