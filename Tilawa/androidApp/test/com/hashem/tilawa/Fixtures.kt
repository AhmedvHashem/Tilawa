package com.hashem.tilawa

import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.domain.model.RevelationPlace
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.CatalogSource
import com.hashem.tilawa.library.CollectionsStore
import com.hashem.tilawa.library.HistoryStore
import com.hashem.tilawa.library.LibraryWriteExecutor
import com.hashem.tilawa.playback.PlaybackClockState
import com.hashem.tilawa.playback.PlaybackEngine
import com.hashem.tilawa.playback.PlaybackMetadata
import com.hashem.tilawa.playback.PlaybackState
import com.hashem.tilawa.playback.QueueItem
import com.hashem.tilawa.playback.QueueStore
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.test.TestDispatcher
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.setMain
import org.junit.rules.TestWatcher
import org.junit.runner.Description
import java.util.UUID

@OptIn(ExperimentalCoroutinesApi::class)
class MainDispatcherRule(
    val testDispatcher: TestDispatcher = UnconfinedTestDispatcher(),
) : TestWatcher() {
    override fun starting(description: Description) {
        Dispatchers.setMain(testDispatcher)
    }

    override fun finished(description: Description) {
        Dispatchers.resetMain()
    }
}

object TestFixtures {
    val basit = Reciter(
        id = 51,
        name = "Abdul Basit Abdul Samad",
        arabicName = "عبد الباسط عبد الصمد",
        provider = DEFAULT_PROVIDER,
    )
    val namesake = Reciter(
        id = 51,
        name = "Namesake Reciter",
        arabicName = "سمي",
        provider = "other.provider",
    )
    val husary = Reciter(
        id = 118,
        name = "Mahmoud Khalil Al-Husary",
        arabicName = "محمود خليل الحصري",
        provider = DEFAULT_PROVIDER,
    )

    val hafs = Riwayah(id = 1, name = "Ḥafṣ ʿan ʿĀṣim", arabicName = "حفص عن عاصم")
    val warsh = Riwayah(id = 2, name = "Warsh ʿan Nāfiʿ", arabicName = "ورش عن نافع")

    fun edition(
        id: Int,
        reciter: Reciter = basit,
        riwayah: Riwayah = hafs,
        style: String = "Murattal",
        arabicStyle: String = "مرتل",
        variant: String? = null,
        hasTiming: Boolean = false,
        isFeatured: Boolean = false,
        surahs: Set<Int> = (1..114).toSet(),
        revision: String = "${reciter.provider}:$id:v1",
    ): RecitationEdition = RecitationEdition(
        id = id,
        reciterId = reciter.id,
        riwayah = riwayah,
        style = style,
        serverBaseUrl = "https://example.invalid/$id/",
        availableSurahs = surahs,
        hasTiming = hasTiming,
        isFeatured = isFeatured,
        provider = reciter.provider,
        revision = revision,
        arabicStyle = arabicStyle,
        variant = variant,
        arabicVariant = variant,
    )

    fun chapter(id: Int, name: String? = null, arabicName: String? = null, versesCount: Int = 7): Chapter = Chapter(
        id = id,
        name = name ?: when (id) {
            1 -> "Al-Fatihah"
            2 -> "Al-Baqarah"
            3 -> "Ali 'Imran"
            else -> "Surah $id"
        },
        translatedName = "Surah $id",
        arabicName = arabicName ?: when (id) {
            1 -> "الفاتحة"
            2 -> "البقرة"
            3 -> "آل عمران"
            else -> "سورة $id"
        },
        versesCount = versesCount,
        revelationPlace = RevelationPlace.MAKKAH,
    )

    fun queueItem(
        chapterId: Int,
        reciter: Reciter = basit,
        edition: RecitationEdition = edition(53, reciter = reciter),
    ): QueueItem = QueueItem(
        reciter = reciter,
        edition = edition,
        chapter = chapter(chapterId),
    )

    fun key(reciter: Reciter): CatalogKey = CatalogKey(reciter.provider, reciter.id)
}

class FakeCatalogSource(
    var recitersProvider: suspend () -> RecitersResult = { RecitersResult(emptyList(), null) },
    var editionsProvider: suspend () -> EditionsResult = { EditionsResult(emptyList(), null) },
    var chaptersProvider: suspend () -> List<Chapter> = { (1..10).map { TestFixtures.chapter(it) } },
) : CatalogSource {
    override suspend fun reciters(): RecitersResult = recitersProvider()
    override suspend fun allEditions(): EditionsResult = editionsProvider()
    override suspend fun chapters(): List<Chapter> = chaptersProvider()
}

class ImmediateWriteExecutor : LibraryWriteExecutor {
    override val dispatcher: CoroutineDispatcher = Dispatchers.Unconfined
    override fun enqueue(block: () -> Unit) = block()
    override fun <T> runSync(block: () -> T): T = block()
    override fun flush() {}
}

class InMemoryHistoryStore : HistoryStore {
    private val items = ArrayList<ListeningSession>()

    override fun sessions(): List<ListeningSession> = items.toList()

    override fun recordSession(
        recording: SurahRecording,
        positionMs: Long,
        durationMs: Long,
        ayah: Int?,
        playedAtMs: Long,
    ) {
        if (durationMs <= 0L) return
        val session = ListeningSession(
            recording = recording,
            positionMs = positionMs.coerceIn(0L, durationMs),
            durationMs = durationMs,
            ayah = ayah,
            heardFraction = (positionMs.toDouble() / durationMs).coerceIn(0.0, 1.0),
            lastPlayedAtMs = playedAtMs,
        )
        items.removeAll { it.recording.sameTrack(recording) }
        items.add(0, session)
    }

    override fun removeSession(recording: SurahRecording) {
        items.removeAll { it.recording.sameTrack(recording) }
    }

    override fun clearHistory() {
        items.clear()
    }
}

class InMemoryCollectionsStore : CollectionsStore {
    private val items = mutableListOf(
        RecitationCollection(RecitationCollection.FAVORITES_ID, "Favorites", emptyList(), 0L, emptyList())
    )

    override fun collections(): List<RecitationCollection> = items.toList()

    override fun createCollection(name: String, nowMs: Long): RecitationCollection? {
        val trimmed = name.trim().takeIf { it.isNotEmpty() } ?: return null
        return RecitationCollection(UUID.randomUUID().toString(), trimmed, emptyList(), nowMs).also { items.add(it) }
    }

    override fun renameCollection(id: String, name: String, nowMs: Long): Boolean {
        val trimmed = name.trim()
        if (id == RecitationCollection.FAVORITES_ID || trimmed.isEmpty()) return false
        val idx = items.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        items[idx] = items[idx].copy(name = trimmed, updatedAtMs = nowMs)
        return true
    }

    override fun deleteCollection(id: String): Boolean = items.removeAll { !it.isFavorites && it.id == id }

    override fun moveCollection(id: String, toIndex: Int): Boolean {
        if (id == RecitationCollection.FAVORITES_ID) return false
        val users = items.filterNot { it.isFavorites }.toMutableList()
        val from = users.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        val moved = users.removeAt(from)
        users.add(toIndex.coerceIn(0, users.size), moved)
        val fav = items.first { it.isFavorites }
        items.clear()
        items.add(fav)
        items.addAll(users)
        return true
    }

    override fun addToCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean {
        val idx = items.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        val col = items[idx]
        if (col.items.any { it.recording.sameTrack(recording) }) return false
        items[idx] = col.copy(
            items = col.items + com.hashem.tilawa.domain.model.CollectionItem(recording, nowMs),
            updatedAtMs = nowMs,
        )
        return true
    }

    override fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean {
        val idx = items.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        val col = items[idx]
        items[idx] = col.copy(
            items = col.items.filterNot { it.recording.sameTrack(recording) },
            updatedAtMs = nowMs,
        )
        return true
    }

    override fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long): Boolean {
        val idx = items.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        val col = items[idx]
        if (fromIndex !in col.items.indices) return false
        val list = col.items.toMutableList()
        val moved = list.removeAt(fromIndex)
        list.add(toIndex.coerceIn(0, list.size), moved)
        items[idx] = col.copy(items = list, updatedAtMs = nowMs)
        return true
    }

    override fun addFavoriteReciter(
        provider: String,
        reciterId: Int,
        name: String,
        arabicName: String,
        nowMs: Long,
    ): Boolean {
        val fav = items.first()
        if (fav.reciters.any { it.provider == provider && it.reciterId == reciterId }) return false
        items[0] = fav.copy(
            reciters = fav.reciters + com.hashem.tilawa.domain.model.FavoriteReciter(
                reciterId = reciterId,
                name = name,
                addedAtMs = nowMs,
                provider = provider,
                arabicName = arabicName,
            ),
            updatedAtMs = nowMs,
        )
        return true
    }

    override fun removeFavoriteReciter(provider: String, reciterId: Int, nowMs: Long): Boolean {
        val fav = items.first()
        items[0] = fav.copy(
            reciters = fav.reciters.filterNot { it.provider == provider && it.reciterId == reciterId },
            updatedAtMs = nowMs,
        )
        return true
    }
}

class InMemoryQueueStore : QueueStore {
    var savedQueue: SavedQueue? = null
    var saveCalls = 0

    override fun saveQueue(recordings: List<SurahRecording>, index: Int) {
        saveCalls += 1
        savedQueue = if (index in recordings.indices) SavedQueue(recordings, index) else null
    }

    override fun restoredQueue(recording: SurahRecording): SavedQueue? {
        val saved = savedQueue ?: return null
        val at = saved.index.takeIf { saved.recordings.getOrNull(it)?.sameTrack(recording) == true }
            ?: saved.recordings.indexOfFirst { it.sameTrack(recording) }.takeIf { it >= 0 }
            ?: return null
        return saved.copy(index = at)
    }
}

class FakePlaybackEngine : PlaybackEngine {
    data class LoadCall(
        val url: String?,
        val metadata: PlaybackMetadata?,
        val startAtMs: Long,
        val autoplay: Boolean,
    )

    private val _state = MutableStateFlow<PlaybackState>(PlaybackState.Idle)
    override val state: StateFlow<PlaybackState> = _state.asStateFlow()

    private val _clock = MutableStateFlow(PlaybackClockState())
    override val clock: StateFlow<PlaybackClockState> = _clock.asStateFlow()

    override var onFinish: (() -> Unit)? = null

    val loadCalls = mutableListOf<LoadCall>()
    val metadataUpdates = mutableListOf<PlaybackMetadata>()
    var restartCount = 0
    var clearCount = 0
    var commandNotifyCount = 0

    override fun load(url: String?, metadata: PlaybackMetadata?, startAtMs: Long, autoplay: Boolean) {
        loadCalls += LoadCall(url, metadata, startAtMs, autoplay)
        if (url == null) {
            _state.value = PlaybackState.Idle
            _clock.value = PlaybackClockState()
        } else {
            _clock.value = PlaybackClockState(elapsedMs = startAtMs, durationMs = 0L, ayah = null)
            _state.value = if (autoplay) PlaybackState.Playing else PlaybackState.Paused
        }
    }

    override fun updateMetadata(metadata: PlaybackMetadata) {
        metadataUpdates += metadata
    }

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
        _clock.value = _clock.value.copy(elapsedMs = positionMs.coerceAtLeast(0L))
    }

    override fun restart() {
        restartCount += 1
        seekTo(0L)
    }

    override fun clear() {
        clearCount += 1
        _state.value = PlaybackState.Idle
        _clock.value = PlaybackClockState()
    }

    override fun updateAyah(ayah: Int?) {
        _clock.value = _clock.value.copy(ayah = ayah)
    }

    override fun notifyQueueCommandsChanged() {
        commandNotifyCount += 1
    }

    fun emitClock(elapsedMs: Long, durationMs: Long) {
        _clock.value = _clock.value.copy(elapsedMs = elapsedMs, durationMs = durationMs)
    }

    fun emitState(state: PlaybackState) {
        _state.value = state
    }

    fun emitFinish() {
        _state.value = PlaybackState.Ended
        onFinish?.invoke()
    }
}
