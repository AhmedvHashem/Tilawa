package com.hashem.tilawa

import android.content.Context
import androidx.compose.ui.test.DeviceConfigurationOverride
import androidx.compose.ui.test.ForcedSize
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.unit.dp
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.domain.model.RecordingIdentity
import com.hashem.tilawa.domain.model.RevelationPlace
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.domain.model.SurahResult
import com.hashem.tilawa.domain.model.TextAvailability
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogSource
import com.hashem.tilawa.library.CollectionsStore
import com.hashem.tilawa.library.HistoryStore
import com.hashem.tilawa.library.LibraryWriteExecutor
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.PlaybackClockState
import com.hashem.tilawa.playback.PlaybackEngine
import com.hashem.tilawa.playback.PlaybackMetadata
import com.hashem.tilawa.playback.PlaybackState
import com.hashem.tilawa.playback.QueueStore
import com.hashem.tilawa.playback.SurahLengths
import com.hashem.tilawa.shell.AppRouter
import com.hashem.tilawa.shell.AppTab
import com.hashem.tilawa.shell.TilawaRoot
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.swipeLeft
import androidx.compose.ui.test.swipeUp
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import java.util.UUID

@RunWith(AndroidJUnit4::class)
class MobileJourneyUiTest {

    @get:Rule
    val composeTestRule = createComposeRule()

    @Test
    fun mobileFirstJourneyAcrossBrowsePlaybackNavigationHistoryAndRetry() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
        val executor = ImmediateUiWriteExecutor()

        val basit = Reciter(51, "Abdul Basit Abdul Samad", "عبد الباسط عبد الصمد", DEFAULT_PROVIDER)
        val husary = Reciter(118, "Mahmoud Khalil Al-Husary", "محمود خليل الحصري", DEFAULT_PROVIDER)
        val hafs = Riwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم")

        val editionMurattal = RecitationEdition(
            id = 53,
            reciterId = 51,
            riwayah = hafs,
            style = "Murattal",
            serverBaseUrl = "https://example.invalid/53/",
            availableSurahs = setOf(1, 2),
            hasTiming = true,
            isFeatured = true,
            provider = DEFAULT_PROVIDER,
            revision = "v1",
            arabicStyle = "مرتل",
        )
        val editionMujawwad = RecitationEdition(
            id = 51,
            reciterId = 51,
            riwayah = hafs,
            style = "Mujawwad",
            serverBaseUrl = "https://example.invalid/51/",
            availableSurahs = setOf(1, 2),
            hasTiming = true,
            isFeatured = false,
            provider = DEFAULT_PROVIDER,
            revision = "v1",
            arabicStyle = "مجود",
        )
        val editionHusary = RecitationEdition(
            id = 118,
            reciterId = 118,
            riwayah = hafs,
            style = "Murattal",
            serverBaseUrl = "https://example.invalid/118/",
            availableSurahs = setOf(1, 2),
            hasTiming = false,
            isFeatured = true,
            provider = DEFAULT_PROVIDER,
            revision = "v1",
            arabicStyle = "مرتل",
        )

        val chapters = listOf(
            Chapter(1, "Al-Fatihah", "The Opener", "الفاتحة", 7, RevelationPlace.MAKKAH),
            Chapter(2, "Al-Baqarah", "The Cow", "البقرة", 286, RevelationPlace.MADINAH),
        )

        val catalog = Catalog(
            object : CatalogSource {
                override suspend fun reciters() = RecitersResult(listOf(basit, husary), null)
                override suspend fun allEditions() = EditionsResult(
                    editions = listOf(editionMurattal, editionMujawwad, editionHusary),
                    failure = null,
                    filterRiwayat = listOf(hafs),
                    filterStyles = listOf("Murattal", "Mujawwad"),
                )

                override suspend fun chapters() = chapters
            }
        )

        val history = ListeningHistory(InMemoryUiHistoryStore(), executor)
        val userLibrary = UserLibrary(InMemoryUiCollectionsStore(), executor)
        val engine = FakeUiPlaybackEngine()
        var failNextStream = false

        val nowPlaying = NowPlaying(
            engine = engine,
            history = history,
            writeExecutor = executor,
            queueStore = InMemoryUiQueueStore(),
            streamSource = { chapterId, editionId ->
                if (failNextStream) {
                    SurahResult(null, QuranFailure(QuranErrorCode.NETWORK, true, "Offline"))
                } else {
                    val timing = if (editionId == 53 || editionId == 51) {
                        listOf(
                            VerseTiming(1, 0L, 6_000L),
                            VerseTiming(2, 6_000L, 14_000L),
                            VerseTiming(3, 14_000L, 22_000L),
                        )
                    } else {
                        null
                    }
                    SurahResult(
                        PlaybackTrack(
                            identity = RecordingIdentity(DEFAULT_PROVIDER, editionId, 51, 1, "Murattal", "v1"),
                            chapterId = chapterId,
                            trackUrl = "https://example.invalid/$editionId/00$chapterId.mp3",
                            verses = emptyList(),
                            timing = timing,
                            textAvailability = TextAvailability.VERIFIED,
                        ),
                        null,
                    )
                }
            },
            timingSource = { _, _ -> emptyList() },
            ayahAtLookup = ::ayahAt,
            recitedAyahAtLookup = ::ayahAt,
            nextAyahStartLookup = { _, _, _ -> 6_000L },
            previousAyahStartLookup = { _, _, _ -> 0L },
            artworkRenderer = { null },
            metadataFormatter = { item ->
                PlaybackMetadata(item.chapter.id, item.chapter.name, item.reciter.name, item.edition.style)
            },
            failureFormatter = { context.getString(R.string.player_failed_banner) },
            scope = scope,
            workDispatcher = Dispatchers.Main.immediate,
        )

        val preferences = AppPreferences(context)
        val router = AppRouter()

        composeTestRule.setContent {
            DeviceConfigurationOverride(DeviceConfigurationOverride.ForcedSize(DpSize(412.dp, 850.dp))) {
                TilawaRoot(
                    catalog = catalog,
                    history = history,
                    userLibrary = userLibrary,
                    nowPlaying = nowPlaying,
                    surahLengths = SurahLengths(),
                    preferences = preferences,
                    router = router,
                )
            }
        }

        // 1. Home loads featured reciters
        composeTestRule.onNodeWithText("Featured reciters").assertIsDisplayed()
        composeTestRule.onNodeWithText("Abdul Basit Abdul Samad").assertIsDisplayed()

        // 2. Reciters tab -> Filter Mujawwad -> open Abdul Basit -> verify Mujawwad selected
        composeTestRule.onNodeWithText("Reciters").performClick()
        composeTestRule.onNodeWithContentDescription("Filter").performClick()
        composeTestRule.onNodeWithText("Mujawwad").performClick()
        composeTestRule.onNodeWithText("Abdul Basit Abdul Samad").performClick()
        composeTestRule.onNodeWithText("Mujawwad · 2 of 114 surahs").assertIsDisplayed()

        // Back retains filter; clearing opens Default Murattal
        composeTestRule.onNodeWithContentDescription("Back").performClick()
        composeTestRule.onNodeWithText("All riwayāt · Mujawwad").assertIsDisplayed()
        composeTestRule.onNodeWithContentDescription("Filter").performClick()
        composeTestRule.onNodeWithText("Clear filters").performClick()
        composeTestRule.onNodeWithText("Abdul Basit Abdul Samad").performClick()
        composeTestRule.onNodeWithText("Default").assertIsDisplayed()

        // 3. Start Al-Fatihah -> MiniPlayerBar reflects active playing state
        composeTestRule.onNodeWithText("Al-Fatihah").performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onAllNodesWithContentDescription("Pause").onFirst().assertIsDisplayed()

        // 4. Navigate away while audio continues
        composeTestRule.onNodeWithText("Library").performClick()
        composeTestRule.onAllNodesWithText("Al-Fatihah").onFirst().assertIsDisplayed()

        // 5. Expand Now Playing and verify Ayah Lens + Queue
        composeTestRule.onAllNodesWithText("Al-Fatihah").onFirst().performTouchInput { swipeUp(endY = top - height * 5) }
        composeTestRule.onNodeWithContentDescription("Up next").assertIsDisplayed()
        composeTestRule.onNodeWithContentDescription("Previous Āyah").assertIsDisplayed()
        composeTestRule.onNodeWithContentDescription("Next Āyah").assertIsDisplayed()

        // Open the queue in place, then return to the player from its handle
        composeTestRule.onNodeWithContentDescription("Up next").performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onNodeWithText("Up Next", substring = true).assertIsDisplayed()
        composeTestRule.runOnUiThread {
            nowPlaying.enqueue(requireNotNull(nowPlaying.state.value.current))
        }
        val beforeEdit = nowPlaying.state.value
        composeTestRule.onNodeWithText("Edit").performClick()
        composeTestRule.onAllNodesWithContentDescription("Reorder surah", useUnmergedTree = true)[1]
            .performTouchInput { swipeUp(endY = top - height * 3) }
        composeTestRule.onNodeWithText("Done").performClick()
        composeTestRule.waitForIdle()
        check(nowPlaying.state.value.currentEntry == beforeEdit.currentEntry)
        check(nowPlaying.state.value.upcoming == beforeEdit.upcoming.reversed())
        composeTestRule.onNodeWithContentDescription("Queue").performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onNodeWithContentDescription("Up next").assertIsDisplayed()

        // Simulate listening progress to 15s and pause midway
        composeTestRule.runOnUiThread {
            engine.emitClock(15_000L, 45_000L)
            engine.pause()
        }
        composeTestRule.waitForIdle()

        // Collapse Now Playing and inspect History
        composeTestRule.onNodeWithContentDescription("Collapse").performClick()
        composeTestRule.onNodeWithText("History").performClick()
        composeTestRule.onNodeWithText("Continue listening").assertDoesNotExist()
        composeTestRule.onAllNodesWithText("Al-Fatihah").onFirst().performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onAllNodesWithContentDescription("Pause").onFirst().assertIsDisplayed()

        // 6. Failed stream request shows Retry and recovers
        failNextStream = true
        composeTestRule.runOnUiThread {
            nowPlaying.nextSurah()
        }
        composeTestRule.waitForIdle()
        composeTestRule.onNodeWithText("Couldn’t play · Tap to retry").assertIsDisplayed()

        failNextStream = false
        composeTestRule.onNodeWithContentDescription("Retry").performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onAllNodesWithContentDescription("Pause").onFirst().assertIsDisplayed()

        // Favorites display the newest item first. Dragging must update the reversed storage order.
        val tracks = catalog.queue(editionMurattal).map { it.recording }
        val playing = nowPlaying.state.value.currentEntry
        composeTestRule.runOnUiThread {
            tracks.forEach { userLibrary.add(it, RecitationCollection.FAVORITES_ID) }
            router.openFavorites()
        }
        composeTestRule.onNodeWithText("Edit").performClick()
        composeTestRule.onAllNodesWithContentDescription("Reorder surah", useUnmergedTree = true)[1]
            .performTouchInput { swipeUp(endY = top - height * 3) }
        composeTestRule.onNodeWithText("Done").performClick()
        composeTestRule.waitForIdle()
        check(userLibrary.collections.value.first().items.map { it.recording } == tracks.reversed())
        composeTestRule.onAllNodesWithText("Al-Fatihah").onFirst().performTouchInput { swipeLeft() }
        composeTestRule.waitForIdle()
        check(userLibrary.collections.value.first().items.single().recording == tracks.last())
        check(nowPlaying.state.value.currentEntry == playing)
    }

    @Test
    fun tabletWidthRendersTwoPaneListDetailOnRecitersAndLibraryTabs() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
        val executor = ImmediateUiWriteExecutor()

        val basit = Reciter(51, "Abdul Basit Abdul Samad", "عبد الباسط عبد الصمد", DEFAULT_PROVIDER)
        val hafs = Riwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم")
        val edition = RecitationEdition(
            id = 53,
            reciterId = 51,
            riwayah = hafs,
            style = "Murattal",
            serverBaseUrl = "https://example.invalid/53/",
            availableSurahs = setOf(1, 2),
            hasTiming = true,
            isFeatured = true,
            provider = DEFAULT_PROVIDER,
            revision = "v1",
            arabicStyle = "مرتل",
        )
        val chapters = listOf(
            Chapter(1, "Al-Fatihah", "The Opener", "الفاتحة", 7, RevelationPlace.MAKKAH),
            Chapter(2, "Al-Baqarah", "The Cow", "البقرة", 286, RevelationPlace.MADINAH),
        )
        val catalog = Catalog(
            object : CatalogSource {
                override suspend fun reciters() = RecitersResult(listOf(basit), null)
                override suspend fun allEditions() = EditionsResult(
                    editions = listOf(edition),
                    failure = null,
                    filterRiwayat = listOf(hafs),
                    filterStyles = listOf("Murattal"),
                )

                override suspend fun chapters() = chapters
            }
        )
        val history = ListeningHistory(InMemoryUiHistoryStore(), executor)
        val userLibrary = UserLibrary(InMemoryUiCollectionsStore(), executor)
        val engine = FakeUiPlaybackEngine()
        val nowPlaying = NowPlaying(
            engine = engine,
            history = history,
            writeExecutor = executor,
            queueStore = InMemoryUiQueueStore(),
            streamSource = { _, _ -> SurahResult(null, null) },
            timingSource = { _, _ -> emptyList() },
            ayahAtLookup = { _, _, _ -> null },
            recitedAyahAtLookup = { _, _, _ -> null },
            nextAyahStartLookup = { _, _, _ -> null },
            previousAyahStartLookup = { _, _, _ -> null },
            artworkRenderer = { null },
            metadataFormatter = { item ->
                PlaybackMetadata(item.chapter.id, item.chapter.name, item.reciter.name, item.edition.style)
            },
            failureFormatter = { context.getString(R.string.player_failed_banner) },
            scope = scope,
            workDispatcher = Dispatchers.Main.immediate,
        )
        val router = AppRouter()
        router.selectTab(AppTab.RECITERS)

        composeTestRule.setContent {
            DeviceConfigurationOverride(DeviceConfigurationOverride.ForcedSize(DpSize(1024.dp, 768.dp))) {
                TilawaRoot(
                    catalog = catalog,
                    history = history,
                    userLibrary = userLibrary,
                    nowPlaying = nowPlaying,
                    surahLengths = SurahLengths(),
                    preferences = AppPreferences(context),
                    router = router,
                )
            }
        }

        // Reciters tab shows list pane and detail placeholder side-by-side
        composeTestRule.onNodeWithText("Select a reciter").assertIsDisplayed()
        composeTestRule.onNodeWithText("Abdul Basit Abdul Samad").performClick()
        composeTestRule.waitForIdle()

        // Both list filter summary and detail surah list remain visible simultaneously
        composeTestRule.onNodeWithText("Al-Fatihah").assertIsDisplayed()
        composeTestRule.onNodeWithContentDescription("Filter").assertIsDisplayed()

        // Library tab shows Library list and History detail side-by-side
        composeTestRule.onNodeWithText("Library").performClick()
        composeTestRule.waitForIdle()
        composeTestRule.onAllNodesWithText("History").onFirst().assertIsDisplayed()
        composeTestRule.onNodeWithText(context.getString(R.string.history_empty_title)).assertIsDisplayed()
    }
}

private class ImmediateUiWriteExecutor : LibraryWriteExecutor {
    override val dispatcher: CoroutineDispatcher = Dispatchers.Unconfined
    override fun enqueue(block: () -> Unit) = block()
    override fun <T> runSync(block: () -> T): T = block()
    override fun flush() {}
}

private class InMemoryUiHistoryStore : HistoryStore {
    private val list = ArrayList<ListeningSession>()
    override fun sessions(): List<ListeningSession> = list.toList()
    override fun recordSession(
        recording: SurahRecording,
        positionMs: Long,
        durationMs: Long,
        ayah: Int?,
        playedAtMs: Long,
    ) {
        if (durationMs <= 0L) return
        list.removeAll { it.recording.sameTrack(recording) }
        list.add(
            0,
            ListeningSession(
                recording = recording,
                positionMs = positionMs,
                durationMs = durationMs,
                ayah = ayah,
                heardFraction = (positionMs.toDouble() / durationMs).coerceIn(0.0, 1.0),
                lastPlayedAtMs = playedAtMs,
            )
        )
    }

    override fun removeSession(recording: SurahRecording) {
        list.removeAll { it.recording.sameTrack(recording) }
    }

    override fun clearHistory() {
        list.clear()
    }
}

private class InMemoryUiCollectionsStore : CollectionsStore {
    private val list = mutableListOf(
        RecitationCollection(RecitationCollection.FAVORITES_ID, "Favorites", emptyList(), 0L, emptyList())
    )

    override fun collections(): List<RecitationCollection> = list.toList()
    override fun createCollection(name: String, nowMs: Long): RecitationCollection? =
        RecitationCollection(UUID.randomUUID().toString(), name, emptyList(), nowMs).also { list.add(it) }

    override fun renameCollection(id: String, name: String, nowMs: Long) = true
    override fun deleteCollection(id: String) = true
    override fun moveCollection(id: String, toIndex: Int) = true
    override fun addToCollection(id: String, recording: SurahRecording, nowMs: Long) = true
    override fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long) = true
    override fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long) = true
    override fun addFavoriteReciter(provider: String, reciterId: Int, name: String, arabicName: String, nowMs: Long) = true
    override fun removeFavoriteReciter(provider: String, reciterId: Int, nowMs: Long) = true
}

private class InMemoryUiQueueStore : QueueStore {
    private var saved: SavedQueue? = null
    override fun saveQueue(recordings: List<SurahRecording>, index: Int) {
        saved = if (index in recordings.indices) SavedQueue(recordings, index) else null
    }

    override fun restoredQueue(recording: SurahRecording): SavedQueue? = saved
}

private class FakeUiPlaybackEngine : PlaybackEngine {
    private val _state = MutableStateFlow<PlaybackState>(PlaybackState.Idle)
    override val state: StateFlow<PlaybackState> = _state.asStateFlow()

    private val _clock = MutableStateFlow(PlaybackClockState())
    override val clock: StateFlow<PlaybackClockState> = _clock.asStateFlow()

    override var onFinish: (() -> Unit)? = null

    override fun load(url: String?, metadata: PlaybackMetadata?, startAtMs: Long, autoplay: Boolean) {
        if (url == null) {
            _state.value = PlaybackState.Idle
            _clock.value = PlaybackClockState()
        } else {
            _clock.value = PlaybackClockState(elapsedMs = startAtMs, durationMs = 45_000L, ayah = 1)
            _state.value = if (autoplay) PlaybackState.Playing else PlaybackState.Paused
        }
    }

    override fun updateMetadata(metadata: PlaybackMetadata) {}

    override fun play() {
        _state.value = PlaybackState.Playing
    }

    override fun pause() {
        _state.value = PlaybackState.Paused
    }

    override fun toggle() {
        if (_state.value.isActive) pause() else play()
    }

    override fun seekTo(positionMs: Long) {
        _clock.value = _clock.value.copy(elapsedMs = positionMs)
    }

    override fun restart() {
        seekTo(0L)
    }

    override fun clear() {
        _state.value = PlaybackState.Idle
        _clock.value = PlaybackClockState()
    }

    override fun updateAyah(ayah: Int?) {
        _clock.value = _clock.value.copy(ayah = ayah)
    }

    override fun notifyQueueCommandsChanged() {}

    fun emitClock(elapsedMs: Long, durationMs: Long) {
        _clock.value = _clock.value.copy(elapsedMs = elapsedMs, durationMs = durationMs)
    }
}

/** Three back-to-back ayat, so the ayah at a position is also the one recited last. */
@Suppress("UNUSED_PARAMETER")
private fun ayahAt(editionId: Int, chapterId: Int, positionMs: Long): Int = when {
    positionMs < 6_000L -> 1
    positionMs < 14_000L -> 2
    else -> 3
}
