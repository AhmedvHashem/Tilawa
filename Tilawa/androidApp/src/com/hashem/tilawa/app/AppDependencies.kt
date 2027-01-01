package com.hashem.tilawa.app

import android.content.Context
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.Downloads
import com.hashem.tilawa.library.LibraryWriteExecutor
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.SingleThreadLibraryWriteExecutor
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.library.downloadKey
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.Diagnostics
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.PlaybackController
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

/**
 * Application-scoped composition root owning the single [QuranLibrary] instance
 * and long-lived services. Features and components receive only what they need.
 */
class AppDependencies(context: Context) {
    private val appContext = context.applicationContext

    val applicationScope: CoroutineScope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    val writeExecutor: LibraryWriteExecutor = SingleThreadLibraryWriteExecutor()
    val library: QuranLibrary = QuranLibrary()

    val preferences: AppPreferences = AppPreferences(appContext)
    val catalog: Catalog = Catalog(library, appScope = applicationScope)
    val history: ListeningHistory = ListeningHistory(library, writeExecutor)
    val userLibrary: UserLibrary = UserLibrary(library, writeExecutor, appScope = applicationScope)
    val downloads: Downloads = Downloads(appContext, library, writeExecutor, preferences, applicationScope)
    val surahLengths: SurahLengths = SurahLengths(downloads::savedAudio)
    val playbackController: PlaybackController = PlaybackController(appContext, applicationScope)
    val nowPlaying: NowPlaying = NowPlaying.create(
        context = appContext,
        library = library,
        engine = playbackController,
        history = history,
        writeExecutor = writeExecutor,
        preferences = preferences,
        scope = applicationScope,
    )

    init {
        Diagnostics.attach(appContext)
        Diagnostics.applyConsent(preferences.shareDiagnostics.value == true)
        catalog.ensureLoading()
        applicationScope.launch {
            nowPlaying.state.map { it.current?.recording?.downloadKey }.distinctUntilChanged().collect { downloads.playing = it }
        }
    }
}
