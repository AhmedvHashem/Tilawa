package com.hashem.tilawa.playback

import android.content.Context
import android.os.SystemClock
import androidx.appcompat.app.AppCompatDelegate
import com.hashem.tilawa.R
import com.hashem.tilawa.api.ListeningRules
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.designsystem.SurahCalligraphy
import com.hashem.tilawa.designsystem.artworkAccentArgb
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.isArabicLocale
import com.hashem.tilawa.designsystem.localizedMessage
import com.hashem.tilawa.designsystem.recordingName
import java.util.Locale
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.domain.model.SurahResult
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.DownloadPaths
import com.hashem.tilawa.library.HistoryMutation
import com.hashem.tilawa.library.LibraryWriteExecutor
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.Diagnostics
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

typealias StreamSource = suspend (chapterId: Int, editionId: Int) -> SurahResult
typealias TimingSource = suspend (chapterId: Int, editionId: Int) -> List<VerseTiming>
typealias AyahAtLookup = (editionId: Int, chapterId: Int, positionMs: Long) -> Int?
typealias AyahStepLookup = (editionId: Int, chapterId: Int, positionMs: Long) -> Long?
typealias ArtworkRenderer = suspend (chapterId: Int) -> ByteArray?
typealias ReaderSource = (track: PlaybackTrack) -> ReaderText?

interface QueueStore {
    fun saveQueue(recordings: List<SurahRecording>, index: Int)
    fun restoredQueue(recording: SurahRecording): SavedQueue?
}

class QuranLibraryQueueStore(private val library: QuranLibrary) : QueueStore {
    override fun saveQueue(recordings: List<SurahRecording>, index: Int) =
        library.saveQueue(recordings, index)

    override fun restoredQueue(recording: SurahRecording): SavedQueue? =
        library.restoredQueue(recording)
}

data class NowPlayingState(
    val queue: List<QueueEntry> = emptyList(),
    val index: Int? = null,
    val spans: List<AyahSpan> = emptyList(),
    val showsLens: Boolean = false,
    /**
     * The current surah's text for the reader. Null while it loads and for a recording the core has no
     * verified text for, which keeps the reader's button disabled.
     */
    val reader: ReaderText? = null,
    /** Whether the recording's details arrived, so a missing [reader] means it has no text. */
    val isTrackLoaded: Boolean = false,
    val isLoading: Boolean = false,
    val pendingAutoplay: Boolean = false,
    val hideFromContinue: Boolean = false,
    val errorMessage: String? = null,
    /** Whether [errorMessage] came from the network, which a saved surah would not have needed. */
    val errorIsNetwork: Boolean = false,
    /** The name the queue was started under, such as a collection's title. */
    val queueTitle: String? = null,
) {
    val currentEntry: QueueEntry?
        get() = index?.let { queue.getOrNull(it) }

    val current: QueueItem?
        get() = currentEntry?.item

    val currentId: String?
        get() = currentEntry?.id

    val played: List<QueueEntry>
        get() = index?.takeIf { it > 0 }?.let { queue.subList(0, minOf(it, queue.size)) } ?: emptyList()

    val upcoming: List<QueueEntry>
        get() {
            val start = (index ?: -1) + 1
            return if (start in 0 until queue.size) queue.subList(start, queue.size) else emptyList()
        }

    val previousItem: QueueItem?
        get() = index?.takeIf { it > 0 }?.let { queue[it - 1].item }

    val nextItem: QueueItem?
        get() = upcoming.firstOrNull()?.item

    val hasNextSurah: Boolean
        get() = upcoming.isNotEmpty()

    val canPlay: Boolean
        get() = queue.isNotEmpty()

    val hasTiming: Boolean
        get() = spans.isNotEmpty()
}

/**
 * Application-owned queue and active session coordinator.
 * Playback survives screen navigation and activity recreation.
 */
class NowPlaying(
    val engine: PlaybackEngine,
    private val history: ListeningHistory,
    private val writeExecutor: LibraryWriteExecutor,
    private val queueStore: QueueStore,
    private val streamSource: StreamSource,
    private val timingSource: TimingSource,
    private val ayahAtLookup: AyahAtLookup,
    private val recitedAyahAtLookup: AyahAtLookup,
    private val nextAyahStartLookup: AyahStepLookup,
    private val previousAyahStartLookup: AyahStepLookup,
    private val artworkRenderer: ArtworkRenderer,
    private val metadataFormatter: (QueueItem) -> PlaybackMetadata,
    private val failureFormatter: (QuranFailure?) -> String,
    private val scope: CoroutineScope,
    private val rules: ListeningRules = ListeningRules(),
    private val elapsedRealtimeMs: () -> Long = SystemClock::elapsedRealtime,
    private val workDispatcher: CoroutineDispatcher = Dispatchers.Default,
    private val readerSource: ReaderSource = { null },
    private val savedSource: suspend (chapterId: Int, editionId: Int) -> PlaybackTrack? = { _, _ -> null },
) {
    companion object {
        fun create(
            context: Context,
            library: QuranLibrary,
            engine: PlaybackEngine,
            history: ListeningHistory,
            writeExecutor: LibraryWriteExecutor,
            preferences: AppPreferences,
            scope: CoroutineScope,
        ): NowPlaying {
            val appContext = context.applicationContext
            return NowPlaying(
                engine = engine,
                history = history,
                writeExecutor = writeExecutor,
                queueStore = QuranLibraryQueueStore(library),
                streamSource = { chapterId, editionId -> library.surahStream(chapterId, editionId) },
                timingSource = { chapterId, editionId -> library.surahTiming(chapterId, editionId) },
                ayahAtLookup = { editionId, chapterId, posMs -> library.ayahAt(editionId, chapterId, posMs) },
                recitedAyahAtLookup = { editionId, chapterId, posMs -> library.recitedAyahAt(editionId, chapterId, posMs) },
                nextAyahStartLookup = { editionId, chapterId, posMs -> library.nextAyahStartMs(editionId, chapterId, posMs) },
                previousAyahStartLookup = { editionId, chapterId, posMs -> library.previousAyahStartMs(editionId, chapterId, posMs) },
                artworkRenderer = { chapterId ->
                    SurahCalligraphy.renderArtworkPng(
                        context = appContext,
                        chapterId = chapterId,
                        accentArgb = artworkAccentArgb(appContext, preferences.accent.value),
                    )
                },
                metadataFormatter = { item ->
                    val isArabic = isArabicAppLocale(appContext)
                    PlaybackMetadata(
                        chapterId = item.chapter.id,
                        title = item.chapter.displayName(isArabic),
                        artist = item.reciter.displayName(isArabic),
                        album = "${item.edition.riwayah.displayName(isArabic)} · ${item.edition.recordingName(isArabic)}",
                    )
                },
                failureFormatter = { failure ->
                    failure?.localizedMessage(appContext)
                        ?: appContext.getString(R.string.error_playback_start)
                },
                scope = scope,
                readerSource = library::readerText,
                savedSource = { chapterId, editionId -> library.savedSurah(chapterId, editionId) },
            )
        }
        private fun isArabicAppLocale(appContext: Context): Boolean {
            val appLocales = AppCompatDelegate.getApplicationLocales()
            val locale = if (!appLocales.isEmpty) {
                appLocales[0]
            } else {
                appContext.resources.configuration.locales[0]
            } ?: Locale.getDefault()
            return isArabicLocale(locale)
        }
    }

    private val _state = MutableStateFlow(NowPlayingState())
    val state: StateFlow<NowPlayingState> = _state.asStateFlow()

    private val _repeatsSurah = MutableStateFlow(false)
    /** Plays the surah again when it ends instead of moving on. Next, Previous and the queue still move freely. Off at each launch. */
    val repeatsSurah: StateFlow<Boolean> = _repeatsSurah.asStateFlow()

    val playbackState: StateFlow<PlaybackState> get() = engine.state

    private val _playbackClock = MutableStateFlow(PlaybackClockState())
    val playbackClock: StateFlow<PlaybackClockState> = _playbackClock.asStateFlow()

    private var loadGeneration = 0L
    private var activeLoadJob: Job? = null
    private var activeArtworkJob: Job? = null
    private var restoredPaused = false
    private var engineLoadedForCurrentTrack = false
    private var historySuppressedForCurrent = false
    private var lastSavedRealtimeMs = -60_000L
    private var pendingPositionMs = 0L
    private var lastKnownPositionMs = 0L

    init {
        engine.onFinish = {
            // Save before Play rewinds, since the Ended collector may run after the seek.
            if (_repeatsSurah.value) {
                saveSession()
                engine.play()
            } else {
                advance()
            }
        }
        history.addMutationListener { mutation ->
            val current = _state.value.current?.recording
            val affected = when (mutation) {
                is HistoryMutation.Cleared -> current != null
                is HistoryMutation.Removed -> current != null && current.sameTrack(mutation.recording)
            }
            if (affected) {
                historySuppressedForCurrent = true
                if (!_state.value.hideFromContinue) {
                    _state.value = _state.value.copy(hideFromContinue = true)
                }
            }
        }

        scope.launch {
            engine.state.collect { playerState ->
                when (playerState) {
                    is PlaybackState.Playing -> {
                        if (engineLoadedForCurrentTrack) {
                            restoredPaused = false
                            historySuppressedForCurrent = false
                            if (_state.value.errorMessage != null || _state.value.hideFromContinue) {
                                _state.value = _state.value.copy(
                                    errorMessage = null,
                                    hideFromContinue = false,
                                )
                            }
                        }
                    }
                    is PlaybackState.Buffering -> {
                        if (engineLoadedForCurrentTrack && _state.value.errorMessage != null) {
                            _state.value = _state.value.copy(errorMessage = null)
                        }
                    }
                    is PlaybackState.Paused,
                    is PlaybackState.Ended,
                    -> {
                        if (engineLoadedForCurrentTrack) {
                            saveSession()
                        }
                    }
                    is PlaybackState.Failed -> {
                        if (engineLoadedForCurrentTrack) {
                            _state.value = _state.value.copy(
                                isLoading = false,
                                pendingAutoplay = false,
                                errorMessage = playerState.message,
                                errorIsNetwork = playerState.errorCode?.startsWith("ERROR_CODE_IO_") == true,
                            )
                        }
                    }
                    else -> Unit
                }
            }
        }

        scope.launch {
            engine.clock.collect { clock ->
                if (!engineLoadedForCurrentTrack) return@collect
                val currentState = _state.value
                val item = currentState.current
                if (clock.elapsedMs > 0L) {
                    lastKnownPositionMs = clock.elapsedMs
                }
                val timed = item.takeIf { currentState.hasTiming }
                val ayah = timed?.let { ayahAtLookup(it.edition.id, it.chapter.id, clock.elapsedMs) }
                val recited = timed?.let { recitedAyahAtLookup(it.edition.id, it.chapter.id, clock.elapsedMs) }
                engine.updateAyah(ayah)
                _playbackClock.value = clock.copy(ayah = ayah, recited = recited)
                if (engine.state.value.isPlaying &&
                    rules.periodicSaveDue(elapsedRealtimeMs() - lastSavedRealtimeMs)
                ) {
                    saveSession()
                }
            }
        }
    }

    fun isCurrent(recording: SurahRecording): Boolean =
        _state.value.current?.recording?.sameTrack(recording) == true

    /**
     * Restores the last session's surah and queue into UI state only, without
     * opening a network stream or publishing a media notification until Play.
     */
    fun restore(session: ListeningSession, catalog: Catalog) {
        if (_state.value.queue.isNotEmpty()) return
        val item = catalog.item(session.recording) ?: return
        val saved = writeExecutor.runSync { queueStore.restoredQueue(session.recording) }
        val items: List<QueueItem>
        val startIndex: Int
        if (saved != null) {
            val at = saved.index.coerceIn(0, saved.recordings.lastIndex.coerceAtLeast(0))
            val before = saved.recordings.take(at).mapNotNull { catalog.item(it) }
            val after = saved.recordings.drop(at + 1).mapNotNull { catalog.item(it) }
            items = before + item + after
            startIndex = before.size
        } else {
            items = catalog.queue(item.edition)
            val idx = items.indexOfFirst { it.chapter.id == item.chapter.id }
            if (idx < 0) return
            startIndex = idx
        }
        val resumeAt = session.resumePositionMs(item.edition.revision).coerceAtLeast(0L)
        activeLoadJob?.cancel()
        activeArtworkJob?.cancel()
        loadGeneration += 1
        restoredPaused = true
        engineLoadedForCurrentTrack = false
        historySuppressedForCurrent = false
        pendingPositionMs = resumeAt
        lastKnownPositionMs = resumeAt
        _playbackClock.value = PlaybackClockState(
            elapsedMs = resumeAt,
            durationMs = session.durationMs.coerceAtLeast(0L),
            ayah = session.ayah,
            recited = session.ayah,
        )
        _state.value = NowPlayingState(
            queue = items.map { QueueEntry(item = it) },
            index = startIndex,
            spans = emptyList(),
            showsLens = item.edition.hasTiming,
            isLoading = false,
            pendingAutoplay = false,
            hideFromContinue = false,
            errorMessage = null,
        )
    }

    fun play(items: List<QueueItem>, startingAt: Int = 0, positionMs: Long = 0L, title: String? = null) {
        if (items.isEmpty() || startingAt !in items.indices) return
        open(
            newIndex = startingAt,
            items = items.map { QueueEntry(item = it) },
            positionMs = positionMs,
            autoplay = true,
            title = title,
        )
    }

    fun resume(session: ListeningSession, catalog: Catalog) {
        if (isCurrent(session.recording)) {
            play()
            return
        }
        val item = catalog.item(session.recording) ?: return
        val editionQueue = catalog.queue(item.edition)
        val start = editionQueue.indexOfFirst { it.chapter.id == item.chapter.id }.coerceAtLeast(0)
        play(
            items = editionQueue,
            startingAt = start,
            positionMs = session.resumePositionMs(item.edition.revision),
        )
    }

    fun retry() {
        val index = _state.value.index ?: return
        val resumeAt = lastKnownPositionMs.takeIf { it > 0L } ?: pendingPositionMs
        open(newIndex = index, items = null, positionMs = resumeAt, autoplay = true)
    }

    /** Carries on with the surahs of this queue that are saved, from the first one after the current. */
    fun playSaved(isSaved: (SurahRecording) -> Boolean) {
        val current = _state.value
        val index = current.index ?: return
        val kept = current.queue.withIndex().filter { isSaved(it.value.item.recording) }
        if (kept.isEmpty()) return
        play(
            items = kept.map { it.value.item },
            startingAt = kept.indexOfFirst { it.index > index }.coerceAtLeast(0),
            title = current.queueTitle,
        )
    }

    fun enqueue(item: QueueItem, next: Boolean = false) {
        val currentState = _state.value
        val updated = currentState.queue.toMutableList()
        val insertion = if (next) {
            ((currentState.index ?: -1) + 1).coerceIn(0, updated.size)
        } else {
            updated.size
        }
        updated.add(insertion, QueueEntry(item = item))
        updateQueueOnly(updated, currentState.index)
    }

    fun playPlayed(entryId: String) {
        val currentState = _state.value
        val limit = currentState.index ?: return
        val pos = currentState.queue.take(limit).indexOfFirst { it.id == entryId }
        if (pos >= 0) open(newIndex = pos)
    }

    fun playQueued(entryId: String) {
        val currentState = _state.value
        val start = (currentState.index ?: -1) + 1
        if (start !in currentState.queue.indices) return
        val rel = currentState.queue.subList(start, currentState.queue.size).indexOfFirst { it.id == entryId }
        if (rel >= 0) open(newIndex = start + rel)
    }

    fun moveQueued(entryId: String, toEntryId: String) {
        if (entryId == toEntryId) return
        val currentState = _state.value
        val start = (currentState.index ?: -1) + 1
        if (start !in currentState.queue.indices) return
        val updated = currentState.queue.toMutableList()
        val source = (start until updated.size).firstOrNull { updated[it].id == entryId } ?: return
        val destination = (start until updated.size).firstOrNull { updated[it].id == toEntryId } ?: return
        val moved = updated.removeAt(source)
        updated.add(destination, moved)
        updateQueueOnly(updated, currentState.index)
    }

    fun moveQueuedByDelta(entryId: String, delta: Int) {
        val currentState = _state.value
        val start = (currentState.index ?: -1) + 1
        if (start !in currentState.queue.indices) return
        val updated = currentState.queue.toMutableList()
        val source = (start until updated.size).firstOrNull { updated[it].id == entryId } ?: return
        val destination = (source + delta).coerceIn(start, updated.lastIndex)
        if (source == destination) return
        val moved = updated.removeAt(source)
        updated.add(destination, moved)
        updateQueueOnly(updated, currentState.index)
    }

    fun removeQueued(entryId: String) {
        val currentState = _state.value
        val start = (currentState.index ?: -1) + 1
        if (start !in currentState.queue.indices) return
        val pos = (start until currentState.queue.size).firstOrNull { currentState.queue[it].id == entryId } ?: return
        val updated = currentState.queue.toMutableList().apply { removeAt(pos) }
        updateQueueOnly(updated, currentState.index)
    }

    fun clearUpcoming() {
        val currentState = _state.value
        val start = (currentState.index ?: -1) + 1
        if (start >= currentState.queue.size) return
        updateQueueOnly(currentState.queue.subList(0, start).toList(), currentState.index)
    }

    fun toggleRepeatSurah() {
        _repeatsSurah.value = !_repeatsSurah.value
    }

    fun togglePlay() {
        val currentState = _state.value
        when {
            currentState.errorMessage != null -> retry()
            currentState.current == null -> advance()
            currentState.isLoading -> setPendingAutoplay(!currentState.pendingAutoplay)
            !engineLoadedForCurrentTrack -> {
                val index = currentState.index ?: return
                val resumeAt = lastKnownPositionMs.takeIf { it > 0L } ?: pendingPositionMs
                open(newIndex = index, items = null, positionMs = resumeAt, autoplay = true)
            }
            else -> engine.toggle()
        }
    }

    fun play() {
        val currentState = _state.value
        when {
            currentState.errorMessage != null -> retry()
            currentState.isLoading -> setPendingAutoplay(true)
            !engineLoadedForCurrentTrack -> {
                val index = currentState.index ?: return
                val resumeAt = lastKnownPositionMs.takeIf { it > 0L } ?: pendingPositionMs
                open(newIndex = index, items = null, positionMs = resumeAt, autoplay = true)
            }
            else -> engine.play()
        }
    }

    fun pause() {
        if (_state.value.isLoading) {
            setPendingAutoplay(false)
        } else if (engineLoadedForCurrentTrack || engine.state.value.isActive) {
            engine.pause()
        }
    }

    // The retained Media3 item is already paused by open(). Only change the next load.
    internal fun setPendingAutoplay(autoplay: Boolean) {
        val current = _state.value
        if (!current.isLoading || current.pendingAutoplay == autoplay) return
        restoredPaused = !autoplay
        _state.value = current.copy(pendingAutoplay = autoplay)
        engine.notifyQueueCommandsChanged()
    }

    fun nextSurah() = advance()

    fun previousSurah() {
        val idx = _state.value.index ?: return
        val elapsedMs = _playbackClock.value.elapsedMs
        if (rules.previousSurahGoesBack(elapsedMs, idx)) {
            open(newIndex = idx - 1)
        } else {
            pendingPositionMs = 0L
            lastKnownPositionMs = 0L
            _playbackClock.value = _playbackClock.value.copy(elapsedMs = 0L)
            if (engineLoadedForCurrentTrack) engine.restart()
        }
    }

    fun nextAyah() {
        val item = _state.value.current ?: return
        if (!engineLoadedForCurrentTrack) return
        val targetMs = nextAyahStartLookup(item.edition.id, item.chapter.id, _playbackClock.value.elapsedMs)
        if (targetMs != null) engine.seekTo(targetMs)
    }

    fun previousAyah() {
        val item = _state.value.current ?: return
        if (!engineLoadedForCurrentTrack) return
        val targetMs = previousAyahStartLookup(item.edition.id, item.chapter.id, _playbackClock.value.elapsedMs)
        if (targetMs != null) engine.seekTo(targetMs)
    }

    fun seekTo(positionMs: Long) {
        val dur = _playbackClock.value.durationMs
        if (dur <= 0L) return
        val clamped = positionMs.coerceIn(0L, dur)
        pendingPositionMs = clamped
        lastKnownPositionMs = clamped
        _playbackClock.value = _playbackClock.value.copy(elapsedMs = clamped)
        if (engineLoadedForCurrentTrack) {
            engine.seekTo(clamped)
        }
    }

    fun saveSession() {
        val item = _state.value.current ?: return
        if (restoredPaused || historySuppressedForCurrent || !engineLoadedForCurrentTrack) return
        val clock = _playbackClock.value
        if (!rules.recordsSession(clock.elapsedMs, clock.durationMs)) return
        lastSavedRealtimeMs = elapsedRealtimeMs()
        history.record(item.recording, clock.elapsedMs, clock.durationMs, clock.ayah)
    }

    fun saveSessionAndFlush() {
        saveSession()
        writeExecutor.flush()
    }

    fun refreshArtwork() = refreshPresentation()

    fun refreshPresentation() {
        val item = _state.value.current ?: return
        if (!engineLoadedForCurrentTrack) return
        val generation = loadGeneration
        val localizedMeta = metadataFormatter(item)
        engine.updateMetadata(localizedMeta)
        activeArtworkJob?.cancel()
        activeArtworkJob = scope.launch {
            val png = try {
                withContext(workDispatcher) { artworkRenderer(item.chapter.id) }
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (_: Throwable) {
                null
            }
            if (generation == loadGeneration && engineLoadedForCurrentTrack && png != null) {
                engine.updateMetadata(metadataFormatter(item).copy(artworkPng = png))
            }
        }
    }

    private fun advance() {
        val currentState = _state.value
        val nextIndex = (currentState.index ?: -1) + 1
        if (nextIndex in currentState.queue.indices) {
            open(newIndex = nextIndex)
        }
    }

    private fun updateQueueOnly(updatedQueue: List<QueueEntry>, updatedIndex: Int?) {
        _state.value = _state.value.copy(queue = updatedQueue, index = updatedIndex)
        engine.notifyQueueCommandsChanged()
        persistQueue(updatedQueue, updatedIndex)
    }

    private fun persistQueue(queue: List<QueueEntry>, index: Int?) {
        val recordings = queue.map { it.item.recording }
        val idx = index ?: -1
        writeExecutor.enqueue {
            queueStore.saveQueue(recordings, idx)
        }
    }

    private fun open(
        newIndex: Int,
        items: List<QueueEntry>? = null,
        positionMs: Long = 0L,
        autoplay: Boolean = true,
        title: String? = null,
    ) {
        val targetQueue = items ?: _state.value.queue
        val queueTitle = if (items != null) title else _state.value.queueTitle
        if (newIndex !in targetQueue.indices) return

        saveSession()
        activeLoadJob?.cancel()
        activeArtworkJob?.cancel()
        loadGeneration += 1
        val generation = loadGeneration

        restoredPaused = !autoplay
        engineLoadedForCurrentTrack = false
        historySuppressedForCurrent = false
        pendingPositionMs = positionMs.coerceAtLeast(0L)
        lastKnownPositionMs = pendingPositionMs

        // Keep the existing Media3 timeline item intact across surah transitions so
        // MediaSessionService never drops out of foreground on Android 12+.
        if (engine.state.value.isActive) {
            engine.pause()
        }
        val item = targetQueue[newIndex].item
        _playbackClock.value = PlaybackClockState(
            elapsedMs = pendingPositionMs,
            durationMs = 0L,
            ayah = null,
        )
        _state.value = NowPlayingState(
            queue = targetQueue,
            index = newIndex,
            spans = emptyList(),
            showsLens = item.edition.hasTiming,
            isLoading = true,
            pendingAutoplay = autoplay,
            hideFromContinue = false,
            errorMessage = null,
            queueTitle = queueTitle,
        )
        engine.notifyQueueCommandsChanged()
        persistQueue(targetQueue, newIndex)

        activeLoadJob = scope.launch {
            loadItem(item = item, generation = generation)
        }
    }

    private suspend fun loadItem(item: QueueItem, generation: Long) {
        if (generation != loadGeneration) return
        val artworkDeferred = scope.async(workDispatcher) {
            try {
                artworkRenderer(item.chapter.id)
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (_: Throwable) {
                null
            }
        }
        activeArtworkJob = artworkDeferred
        var handedOffArtwork = false
        try {
            val (result, reader) = withContext(workDispatcher) {
                val result = if (item.playsSavedCopy) {
                    SurahResult(savedSource(item.chapter.id, item.edition.id), null)
                } else {
                    streamSource(item.chapter.id, item.edition.id)
                }
                result to result.track?.let(readerSource)
            }
            if (generation != loadGeneration) return

            val track = result.track
            if (track == null || track.trackUrl.isBlank()) {
                Diagnostics.logQuranFailure("NowPlaying.surahStream", result.failure?.code)
                _state.value = _state.value.copy(
                    isLoading = false,
                    pendingAutoplay = false,
                    showsLens = false,
                    errorMessage = failureFormatter(result.failure),
                    errorIsNetwork = result.failure?.code == QuranErrorCode.NETWORK,
                )
                engine.notifyQueueCommandsChanged()
                return
            }

            val autoplay = _state.value.pendingAutoplay
            val initialSpans = track.timing?.toAyahSpans().orEmpty()
            _state.value = _state.value.copy(
                spans = initialSpans,
                reader = reader,
                isTrackLoaded = true,
                isLoading = false,
                pendingAutoplay = false,
                errorMessage = null,
            )

            val readyArtwork = if (artworkDeferred.isCompleted && !artworkDeferred.isCancelled) {
                artworkDeferred.await()
            } else {
                null
            }
            val metadata = metadataFormatter(item).copy(artworkPng = readyArtwork)
            engineLoadedForCurrentTrack = true
            engine.load(
                url = DownloadPaths.playbackUrl(track.trackUrl),
                metadata = metadata,
                startAtMs = pendingPositionMs,
                autoplay = autoplay,
            )
            if (readyArtwork == null && !artworkDeferred.isCancelled) {
                handedOffArtwork = true
                activeArtworkJob = scope.launch {
                    try {
                        val png = artworkDeferred.await()
                        if (generation == loadGeneration && png != null) {
                            engine.updateMetadata(metadataFormatter(item).copy(artworkPng = png))
                        }
                    } finally {
                        artworkDeferred.cancel()
                    }
                }
            }

            // A saved copy keeps the timing it was saved with; the catalog's may be for a later version.
            if (initialSpans.isEmpty() && item.edition.hasTiming && !item.playsSavedCopy) {
                val fetched = try {
                    withContext(workDispatcher) {
                        timingSource(item.chapter.id, item.edition.id)
                    }
                } catch (cancelled: CancellationException) {
                    throw cancelled
                } catch (_: Exception) {
                    emptyList()
                }
                if (generation != loadGeneration) return
                val fetchedSpans = fetched.toAyahSpans()
                _state.value = _state.value.copy(
                    spans = fetchedSpans,
                    showsLens = fetchedSpans.isNotEmpty(),
                )
                if (fetchedSpans.isNotEmpty()) {
                    val elapsed = _playbackClock.value.elapsedMs
                    val ayah = ayahAtLookup(item.edition.id, item.chapter.id, elapsed)
                    engine.updateAyah(ayah)
                    _playbackClock.value = _playbackClock.value.copy(
                        ayah = ayah,
                        recited = recitedAyahAtLookup(item.edition.id, item.chapter.id, elapsed),
                    )
                }
            } else {
                _state.value = _state.value.copy(showsLens = initialSpans.isNotEmpty())
            }
        } catch (cancelled: CancellationException) {
            throw cancelled
        } catch (error: Exception) {
            if (generation != loadGeneration) return
            Diagnostics.logError("NowPlaying.load", error::class.simpleName ?: "Exception")
            _state.value = _state.value.copy(
                isLoading = false,
                pendingAutoplay = false,
                showsLens = false,
                errorMessage = failureFormatter(
                    QuranFailure(QuranErrorCode.NETWORK, true, "Load failed")
                ),
                errorIsNetwork = true,
            )
            engine.notifyQueueCommandsChanged()
        } finally {
            if (!handedOffArtwork) {
                artworkDeferred.cancel()
            }
        }
    }

    private fun List<VerseTiming>.toAyahSpans(): List<AyahSpan> =
        map { AyahSpan(ayah = it.verseNumber, startMs = it.startMs, endMs = it.endMs) }
}
