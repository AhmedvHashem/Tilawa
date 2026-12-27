package com.hashem.tilawa.playback

import android.content.Context
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.FakeCatalogSource
import com.hashem.tilawa.FakePlaybackEngine
import com.hashem.tilawa.ImmediateWriteExecutor
import com.hashem.tilawa.InMemoryHistoryStore
import com.hashem.tilawa.InMemoryQueueStore
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.domain.model.RecordingIdentity
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.domain.model.SurahResult
import com.hashem.tilawa.domain.model.TextAvailability
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.platform.FirstAudioTimer
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runTest
import org.junit.Test
import org.mockito.Mockito.mockConstruction
import org.mockito.Mockito.mockStatic
import org.mockito.kotlin.doReturn
import org.mockito.kotlin.mock

@OptIn(ExperimentalCoroutinesApi::class)
class NowPlayingTest {

    // Unmocked platform stubs throw. A mocked Looper reports every thread as the main one.
    private fun runPlayerTest(body: suspend TestScope.() -> Unit) {
        val mocks = listOf(
            mockStatic(Looper::class.java),
            mockStatic(SystemClock::class.java),
            mockStatic(Uri::class.java),
            mockConstruction(Handler::class.java),
        )
        try {
            runTest(UnconfinedTestDispatcher(), testBody = body)
        } finally {
            mocks.forEach { it.close() }
        }
    }

    private fun createNowPlaying(
        scope: TestScope,
        streamSource: StreamSource = { _, _ -> SurahResult(null, null) },
        timingSource: TimingSource = { _, _ -> emptyList() },
        artworkRenderer: ArtworkRenderer = { null },
        readerSource: ReaderSource = { null },
    ): Triple<NowPlaying, FakePlaybackEngine, ListeningHistory> {
        val engine = FakePlaybackEngine()
        val executor = ImmediateWriteExecutor()
        val history = ListeningHistory(InMemoryHistoryStore(), executor, clockMs = { 10_000L })
        val queueStore = InMemoryQueueStore()
        val nowPlaying = NowPlaying(
            engine = engine,
            history = history,
            writeExecutor = executor,
            queueStore = queueStore,
            streamSource = streamSource,
            timingSource = timingSource,
            ayahAtLookup = { _, _, _ -> null },
            recitedAyahAtLookup = { _, _, _ -> null },
            nextAyahStartLookup = { _, _, _ -> null },
            previousAyahStartLookup = { _, _, _ -> null },
            artworkRenderer = artworkRenderer,
            metadataFormatter = { item ->
                PlaybackMetadata(item.chapter.id, item.chapter.name, item.reciter.name, item.edition.style)
            },
            failureFormatter = { it?.message ?: "Failed" },
            scope = scope.backgroundScope,
            elapsedRealtimeMs = { 0L },
            workDispatcher = UnconfinedTestDispatcher(scope.testScheduler),
            readerSource = readerSource,
        )
        return Triple(nowPlaying, engine, history)
    }

    @Test
    fun readerTextArrivesWithTheTrackAndClearsWhenASurahOpens() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val secondSurah = CompletableDeferred<Unit>()
        val (nowPlaying, _, _) = createNowPlaying(
            this,
            streamSource = { chapterId, _ ->
                if (chapterId == 2) secondSurah.await()
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
            readerSource = { track -> ReaderText(null, listOf(Verse(track.chapterId, "text", "plain"))) },
        )
        nowPlaying.play(listOf(1, 2).map { TestFixtures.queueItem(it) })
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.reader?.verses?.single()?.number).isEqualTo(1)

        nowPlaying.nextSurah()
        assertThat(nowPlaying.state.value.reader).isNull()

        secondSurah.complete(Unit)
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.reader?.verses?.single()?.number).isEqualTo(2)
    }

    @Test
    fun previousSurahGoesBackOnlyWithinThreeSeconds() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
        )
        val queue = listOf(1, 2, 3).map { TestFixtures.queueItem(it) }
        nowPlaying.play(queue, startingAt = 2)
        advanceUntilIdle()

        engine.emitClock(elapsedMs = 3_500L, durationMs = 30_000L)
        nowPlaying.previousSurah()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(3)
        assertThat(engine.restartCount).isEqualTo(1)

        engine.emitClock(elapsedMs = 3_000L, durationMs = 30_000L)
        nowPlaying.previousSurah()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(2)

        nowPlaying.play(queue, startingAt = 0)
        engine.emitClock(elapsedMs = 1_000L, durationMs = 30_000L)
        nowPlaying.previousSurah()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(1)
    }

    @Test
    fun repeatSurahPlaysTheSurahAgainWhenItEnds() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, history) = createNowPlaying(this, streamSource = { chapterId, _ ->
            SurahResult(
                PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        })
        nowPlaying.play(listOf(1, 2).map { TestFixtures.queueItem(it) })
        advanceUntilIdle()
        nowPlaying.toggleRepeatSurah()

        engine.emitClock(elapsedMs = 30_000L, durationMs = 30_000L)
        engine.emitState(PlaybackState.Ended)
        engine.onFinish?.invoke()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(1)
        assertThat(engine.loadCalls).hasSize(1)
        assertThat(engine.state.value).isEqualTo(PlaybackState.Playing)
        assertThat(history.sessions.value.single().recording.chapterId).isEqualTo(1)

        nowPlaying.toggleRepeatSurah()
        engine.emitState(PlaybackState.Ended)
        engine.onFinish?.invoke()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(2)
    }

    @Test
    fun retryAfterPausedRestartStartsAtZero() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(this, streamSource = { chapterId, _ ->
            SurahResult(
                PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        })
        nowPlaying.play(listOf(TestFixtures.queueItem(1)), positionMs = 5_000L)
        advanceUntilIdle()
        engine.emitClock(elapsedMs = 8_000L, durationMs = 30_000L)
        nowPlaying.pause()
        nowPlaying.previousSurah()
        assertThat(engine.restartCount).isEqualTo(1)
        engine.emitState(PlaybackState.Failed("Network drop"))
        nowPlaying.retry()
        advanceUntilIdle()
        assertThat(engine.loadCalls).hasSize(2)
        assertThat(engine.loadCalls.last().startAtMs).isEqualTo(0L)
    }

    @Test
    fun lastTransportCommandDuringNextControlsAutoplay() = runTest(UnconfinedTestDispatcher()) {
        val gate = CompletableDeferred<Unit>()
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(this, streamSource = { chapterId, _ ->
            if (chapterId == 2) gate.await()
            SurahResult(
                PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        })
        nowPlaying.play(listOf(TestFixtures.queueItem(1), TestFixtures.queueItem(2)))
        advanceUntilIdle()
        nowPlaying.nextSurah()
        assertThat(nowPlaying.state.value.pendingAutoplay).isTrue()
        nowPlaying.setPendingAutoplay(false)
        nowPlaying.setPendingAutoplay(true)
        assertThat(engine.state.value).isEqualTo(PlaybackState.Paused)
        nowPlaying.setPendingAutoplay(false)
        gate.complete(Unit)
        advanceUntilIdle()
        assertThat(engine.loadCalls).hasSize(2)
        assertThat(engine.loadCalls.last().autoplay).isFalse()
    }

    @Test
    fun rapidSelectionIgnoresStaleStreamResponses() = runTest(UnconfinedTestDispatcher()) {
        val surah1Gate = CompletableDeferred<SurahResult>()
        val surah2Gate = CompletableDeferred<SurahResult>()
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                if (chapterId == 1) surah1Gate.await() else surah2Gate.await()
            },
        )
        val queue = listOf(1, 2).map { TestFixtures.queueItem(it) }

        nowPlaying.play(queue, startingAt = 0)
        nowPlaying.play(queue, startingAt = 1)

        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        surah2Gate.complete(
            SurahResult(
                PlaybackTrack(identity, 2, "https://example.invalid/002.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        )
        surah1Gate.complete(
            SurahResult(
                PlaybackTrack(identity, 1, "https://example.invalid/001.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        )
        advanceUntilIdle()

        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(2)
        assertThat(engine.loadCalls.map { it.url }).containsExactly("https://example.invalid/002.mp3")
    }

    @Test
    fun failedStreamRecoversOnRetryAndUntimedTimingFailureNeverBlocksAudio() = runTest(UnconfinedTestDispatcher()) {
        var shouldFailStream = true
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                if (shouldFailStream) {
                    SurahResult(null, QuranFailure(QuranErrorCode.NETWORK, true, "Offline"))
                } else {
                    SurahResult(
                        PlaybackTrack(identity, chapterId, "https://example.invalid/001.mp3", emptyList(), null, TextAvailability.VERIFIED),
                        null,
                    )
                }
            },
            timingSource = { _, _ -> throw IllegalStateException("Timing unavailable") },
        )
        val timedEdition = TestFixtures.edition(53, hasTiming = true)
        val queue = listOf(TestFixtures.queueItem(1, edition = timedEdition))

        nowPlaying.play(queue)
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.errorMessage).isEqualTo("Offline")
        assertThat(engine.loadCalls).isEmpty()

        shouldFailStream = false
        nowPlaying.retry()
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.errorMessage).isNull()
        assertThat(nowPlaying.state.value.showsLens).isFalse()
        assertThat(engine.loadCalls.last().url).isEqualTo("https://example.invalid/001.mp3")
    }

    @Test
    fun sessionSavedOnlyAfterMoreThanOneSecondAndPausedRestoreDoesNotSave() = runTest(UnconfinedTestDispatcher()) {
        val basit = TestFixtures.basit
        val edition = TestFixtures.edition(53, reciter = basit)
        val catalog = Catalog(
            source = FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit), null) },
                editionsProvider = { EditionsResult(listOf(edition), null) },
                chaptersProvider = { listOf(1, 2, 3).map { TestFixtures.chapter(it) } },
            ),
            workDispatcher = UnconfinedTestDispatcher(testScheduler),
        )
        catalog.load()

        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        var streamRequests = 0
        val (nowPlaying, engine, history) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                streamRequests += 1
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
        )

        val recording1 = TestFixtures.queueItem(1, reciter = basit, edition = edition).recording
        val savedSession = ListeningSession(recording1, 15_000L, 60_000L, null, 0.25, 5_000L)
        nowPlaying.restore(savedSession, catalog)
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(1)
        assertThat(nowPlaying.state.value.isLoading).isFalse()
        assertThat(streamRequests).isEqualTo(0)
        assertThat(engine.loadCalls).isEmpty()
        assertThat(nowPlaying.playbackClock.value.elapsedMs).isEqualTo(15_000L)
        assertThat(nowPlaying.playbackClock.value.durationMs).isEqualTo(60_000L)

        // Restoring paused must not write a new session on pause/background flush
        nowPlaying.saveSession()
        assertThat(history.sessions.value).isEmpty()

        // Pressing play lazily resolves the stream; 1s is ignored, > 1s is recorded
        nowPlaying.play()
        advanceUntilIdle()
        assertThat(streamRequests).isEqualTo(1)
        assertThat(engine.loadCalls).hasSize(1)
        assertThat(engine.loadCalls.last().startAtMs).isEqualTo(15_000L)
        engine.emitState(PlaybackState.Playing)
        engine.emitClock(elapsedMs = 1_000L, durationMs = 60_000L)
        nowPlaying.nextSurah()
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(2)
        assertThat(nowPlaying.state.value.isLoading).isFalse()
        assertThat(history.sessions.value).isEmpty()

        engine.emitClock(elapsedMs = 5_000L, durationMs = 60_000L)
        engine.emitState(PlaybackState.Paused)
        advanceUntilIdle()
        assertThat(history.sessions.value).hasSize(1)
        assertThat(history.sessions.value.first().recording.chapterId).isEqualTo(2)
        assertThat(history.sessions.value.first().positionMs).isEqualTo(5_000L)
    }

    @Test
    fun queueMutationsSupportPlayNextAddReorderRemoveAndClear() = runTest(UnconfinedTestDispatcher()) {
        val (nowPlaying, _, _) = createNowPlaying(this)
        val item1 = TestFixtures.queueItem(1)
        val item2 = TestFixtures.queueItem(2)
        val item3 = TestFixtures.queueItem(3)

        nowPlaying.play(listOf(item1))
        nowPlaying.enqueue(item3, next = false)
        nowPlaying.enqueue(item2, next = true)

        assertThat(nowPlaying.state.value.upcoming.map { it.item.chapter.id }).containsExactly(2, 3).inOrder()

        val firstUpcomingId = nowPlaying.state.value.upcoming.first().id
        nowPlaying.moveQueuedByDelta(firstUpcomingId, +1)
        assertThat(nowPlaying.state.value.upcoming.map { it.item.chapter.id }).containsExactly(3, 2).inOrder()

        nowPlaying.removeQueued(firstUpcomingId)
        assertThat(nowPlaying.state.value.upcoming.map { it.item.chapter.id }).containsExactly(3)

        nowPlaying.clearUpcoming()
        assertThat(nowPlaying.state.value.upcoming).isEmpty()
        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(1)
    }

    @Test
    fun errorMessageClearsOnExternalPlayingAndBuffering() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
        )
        nowPlaying.play(listOf(TestFixtures.queueItem(1)))
        advanceUntilIdle()

        engine.emitState(PlaybackState.Failed("Network drop"))
        assertThat(nowPlaying.state.value.errorMessage).isEqualTo("Network drop")

        engine.emitState(PlaybackState.Buffering)
        assertThat(nowPlaying.state.value.errorMessage).isNull()

        engine.emitState(PlaybackState.Failed("Transient error"))
        assertThat(nowPlaying.state.value.errorMessage).isEqualTo("Transient error")

        engine.emitState(PlaybackState.Playing)
        assertThat(nowPlaying.state.value.errorMessage).isNull()
    }

    @Test
    fun firstAudioTimerStartsOnInitialLoadAndFirstStartOfRestoredTrackNotPauseResume() = runPlayerTest {
        val context = mock<Context>()
        val mediaController = mock<MediaController> {
            on { isConnected } doReturn true
            on { mediaItemCount } doReturn 1
            on { playbackState } doReturn Player.STATE_READY
            on { playerError } doReturn null
        }
        var timerCreations = 0
        val controller = PlaybackController(
            context = context,
            scope = backgroundScope,
            firstAudioTimerFactory = {
                timerCreations += 1
                FirstAudioTimer()
            },
        )
        controller.attachControllerForTest(mediaController)

        // Initial load with autoplay starts FirstAudioTimer once
        controller.load(url = "https://example.invalid/001.mp3", metadata = null, startAtMs = 0L, autoplay = true)
        assertThat(timerCreations).isEqualTo(1)

        // Ordinary pause -> resume must NOT restart FirstAudioTimer
        controller.pause()
        controller.play()
        assertThat(timerCreations).isEqualTo(1)

        // Restored paused track (autoplay = false) does not start timer until first play()
        controller.load(url = "https://example.invalid/002.mp3", metadata = null, startAtMs = 10_000L, autoplay = false)
        assertThat(timerCreations).isEqualTo(1)

        controller.play()
        assertThat(timerCreations).isEqualTo(2)

        // Subsequent pause -> resume on restored track must NOT restart FirstAudioTimer
        controller.pause()
        controller.play()
        assertThat(timerCreations).isEqualTo(2)
    }

    @Test
    fun delayedAndFailingArtworkNeverBlockEngineLoadAndStaleArtworkIsIgnored() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val art1Gate = CompletableDeferred<ByteArray?>()
        val art2Gate = CompletableDeferred<ByteArray?>()
        var shouldThrowArtwork = false

        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/00$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
            artworkRenderer = { chapterId ->
                if (shouldThrowArtwork) throw IllegalStateException("PNG render error")
                if (chapterId == 1) art1Gate.await() else art2Gate.await()
            },
        )

        val queue = listOf(1, 2, 3).map { TestFixtures.queueItem(it) }

        // 1. Slow artwork must NOT block engine.load
        nowPlaying.play(queue, startingAt = 0)
        assertThat(engine.loadCalls).hasSize(1)
        assertThat(engine.loadCalls.last().url).isEqualTo("https://example.invalid/001.mp3")
        assertThat(engine.loadCalls.last().metadata?.artworkPng).isNull()

        // 2. Switching to Surah 2 before Surah 1 artwork finishes ignores stale Surah 1 artwork
        nowPlaying.play(queue, startingAt = 1)
        assertThat(engine.loadCalls).hasSize(2)
        assertThat(engine.loadCalls.last().url).isEqualTo("https://example.invalid/002.mp3")

        art1Gate.complete(byteArrayOf(1, 1, 1))
        advanceUntilIdle()
        assertThat(engine.metadataUpdates).isEmpty()

        // Completing active Surah 2 artwork updates metadata asynchronously
        art2Gate.complete(byteArrayOf(2, 2, 2))
        advanceUntilIdle()
        assertThat(engine.metadataUpdates).hasSize(1)
        assertThat(engine.metadataUpdates.last().chapterId).isEqualTo(2)
        assertThat(engine.metadataUpdates.last().artworkPng).isEqualTo(byteArrayOf(2, 2, 2))

        // 3. Artwork exception never blocks or fails engine.load
        shouldThrowArtwork = true
        nowPlaying.play(queue, startingAt = 2)
        advanceUntilIdle()
        assertThat(nowPlaying.state.value.errorMessage).isNull()
        assertThat(engine.loadCalls).hasSize(3)
        assertThat(engine.loadCalls.last().url).isEqualTo("https://example.invalid/003.mp3")
    }

    @Test
    fun surahTransitionsNeverClearMediaTimelineToKeepForegroundServiceAlive() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/00$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
        )
        val queue = listOf(1, 2, 3).map { TestFixtures.queueItem(it) }
        nowPlaying.play(queue, startingAt = 0)
        advanceUntilIdle()
        nowPlaying.nextSurah()
        advanceUntilIdle()
        engine.emitFinish()
        advanceUntilIdle()

        assertThat(nowPlaying.state.value.current?.chapter?.id).isEqualTo(3)
        assertThat(engine.clearCount).isEqualTo(0)
        assertThat(engine.loadCalls).hasSize(3)
    }

    @Test
    fun clearHistorySuppressesBackgroundResurrectionAndHidesContinueUntilNextPlay() = runTest(UnconfinedTestDispatcher()) {
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, history) = createNowPlaying(
            scope = this,
            streamSource = { chapterId, _ ->
                SurahResult(
                    PlaybackTrack(identity, chapterId, "https://example.invalid/00$chapterId.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                    null,
                )
            },
        )

        nowPlaying.play(listOf(TestFixtures.queueItem(1)))
        advanceUntilIdle()
        engine.emitState(PlaybackState.Playing)
        engine.emitClock(elapsedMs = 6_000L, durationMs = 60_000L)
        engine.emitState(PlaybackState.Paused)
        assertThat(history.sessions.value).hasSize(1)

        // Clearing History hides Continue Listening and suppresses re-saving on background
        history.clearHistory()
        assertThat(history.sessions.value).isEmpty()
        assertThat(nowPlaying.state.value.hideFromContinue).isTrue()

        nowPlaying.saveSessionAndFlush()
        assertThat(history.sessions.value).isEmpty()

        // Resuming genuine playback re-enables Continue Listening and session recording
        engine.emitState(PlaybackState.Playing)
        assertThat(nowPlaying.state.value.hideFromContinue).isFalse()
        engine.emitClock(elapsedMs = 8_000L, durationMs = 60_000L)
        engine.emitState(PlaybackState.Paused)
        assertThat(history.sessions.value).hasSize(1)
        assertThat(history.sessions.value.first().positionMs).isEqualTo(8_000L)
    }

    @Test
    fun pauseDuringInFlightStreamResolutionCancelsAutoplay() = runTest(UnconfinedTestDispatcher()) {
        val gate = CompletableDeferred<SurahResult>()
        val identity = RecordingIdentity("mp3quran.net", 53, 51, 1, "Murattal", "v1")
        val (nowPlaying, engine, _) = createNowPlaying(
            scope = this,
            streamSource = { _, _ -> gate.await() },
        )

        nowPlaying.play(listOf(TestFixtures.queueItem(1)))
        assertThat(nowPlaying.state.value.isLoading).isTrue()
        assertThat(nowPlaying.state.value.pendingAutoplay).isTrue()

        nowPlaying.togglePlay()
        assertThat(nowPlaying.state.value.pendingAutoplay).isFalse()

        gate.complete(
            SurahResult(
                PlaybackTrack(identity, 1, "https://example.invalid/001.mp3", emptyList(), null, TextAvailability.AUDIO_ONLY),
                null,
            )
        )
        advanceUntilIdle()
        assertThat(engine.loadCalls).hasSize(1)
        assertThat(engine.loadCalls.last().autoplay).isFalse()
    }

    @Test
    fun replayingEndedTrackResetsCompletionGuardForSecondFinish() = runPlayerTest {
        val context = mock<Context>()
        var currentPlaybackState = Player.STATE_READY
        var currentIsPlaying = true
        var capturedListener: Player.Listener? = null
        val mediaController = mock<MediaController> {
            on { isConnected } doReturn true
            on { mediaItemCount } doReturn 1
            on { playbackState }.thenAnswer { currentPlaybackState }
            on { isPlaying }.thenAnswer { currentIsPlaying }
            on { playWhenReady } doReturn true
            on { playbackSuppressionReason } doReturn Player.PLAYBACK_SUPPRESSION_REASON_NONE
            on { playerError } doReturn null
            on { currentPosition } doReturn 5_000L
            on { duration } doReturn 5_000L
            on { addListener(org.mockito.kotlin.any()) }.thenAnswer { inv ->
                capturedListener = inv.getArgument(0)
                Unit
            }
        }
        val controller = PlaybackController(context = context, scope = backgroundScope)
        controller.attachControllerForTest(mediaController)
        var finishCount = 0
        controller.onFinish = { finishCount += 1 }

        controller.load(url = "https://example.invalid/001.mp3", metadata = null, startAtMs = 0L, autoplay = true)
        currentPlaybackState = Player.STATE_ENDED
        currentIsPlaying = false
        capturedListener?.onPlaybackStateChanged(Player.STATE_ENDED)
        assertThat(finishCount).isEqualTo(1)

        // Replay the same ended track -> completion guard resets so second finish fires onFinish again
        controller.play()
        currentPlaybackState = Player.STATE_READY
        currentIsPlaying = true
        capturedListener?.onPlaybackStateChanged(Player.STATE_READY)

        currentPlaybackState = Player.STATE_ENDED
        currentIsPlaying = false
        capturedListener?.onPlaybackStateChanged(Player.STATE_ENDED)
        assertThat(finishCount).isEqualTo(2)
    }

    @Test
    fun surahLengthsHandlesImmediateFailureAndConcurrentWaiterCancellation() = runTest {
        val fastFail = SurahLengths(probe = { null })
        assertThat(fastFail.durationMs("https://example.invalid/bad.mp3")).isNull()

        val gate = CompletableDeferred<Long?>()
        val lengths = SurahLengths(probe = { gate.await() })
        val waiter1 = async(kotlinx.coroutines.Dispatchers.Default) {
            lengths.durationMs("https://example.invalid/shared.mp3")
        }
        val waiter2 = async(kotlinx.coroutines.Dispatchers.Default) {
            lengths.durationMs("https://example.invalid/shared.mp3")
        }
        delay(30L)
        waiter1.cancel()
        gate.complete(42_000L)
        assertThat(waiter2.await()).isEqualTo(42_000L)
    }
}
