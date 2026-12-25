package com.hashem.tilawa

import android.content.Context
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.SurahRecording
import org.junit.After
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

@RunWith(AndroidJUnit4::class)
class DurableStoreRoundTripTest {

    private lateinit var stateDir: File
    private var previousStateDirProp: String? = null

    @Before
    fun setUp() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        stateDir = File(context.cacheDir, "tilawa_store_test_${java.util.UUID.randomUUID()}").apply {
            mkdirs()
        }
        previousStateDirProp = System.getProperty(STATE_DIR_PROPERTY)
        System.setProperty(STATE_DIR_PROPERTY, stateDir.absolutePath)
    }

    @After
    fun tearDown() {
        val previous = previousStateDirProp
        if (previous != null) {
            System.setProperty(STATE_DIR_PROPERTY, previous)
        } else {
            System.clearProperty(STATE_DIR_PROPERTY)
        }
        stateDir.deleteRecursively()
    }

    companion object {
        private const val STATE_DIR_PROPERTY = "tilawa.state.dir"
    }

    @Test
    fun quranLibraryPersistsSessionsCollectionsAndQueueAcrossFreshInstances() {
        val recording1 = SurahRecording(
            provider = DEFAULT_PROVIDER,
            editionId = 53,
            chapterId = 1,
            reciterId = 51,
            reciterName = "Abdul Basit Abdul Samad",
            riwayah = "Ḥafṣ ʿan ʿĀṣim",
            style = "Murattal",
            revision = "v1",
            reciterArabicName = "عبد الباسط عبد الصمد",
            arabicRiwayah = "حفص عن عاصم",
            arabicStyle = "مرتل",
        )
        val recording2 = recording1.copy(chapterId = 2)

        // TilawaStorageInitializer runs automatically via androidx.startup at process launch
        val writer = QuranLibrary()
        writer.recordSession(
            recording = recording1,
            positionMs = 12_500L,
            durationMs = 45_000L,
            ayah = 3,
            playedAtMs = 1_700_000_000_000L,
        )
        val created = writer.createCollection("Night Recitations", 1_700_000_000_100L)
        assertThat(created).isNotNull()
        writer.addToCollection(created!!.id, recording1, 1_700_000_000_200L)
        writer.addToCollection(RecitationCollection.FAVORITES_ID, recording2, 1_700_000_000_300L)
        writer.addFavoriteReciter(
            provider = DEFAULT_PROVIDER,
            reciterId = 51,
            name = "Abdul Basit Abdul Samad",
            arabicName = "عبد الباسط عبد الصمد",
            nowMs = 1_700_000_000_400L,
        )
        writer.saveQueue(listOf(recording1, recording2), index = 1)

        // Verify all three durable JSON files exist in filesDir/state/
        assertThat(File(stateDir, "sessions.json").exists()).isTrue()
        assertThat(File(stateDir, "collections.json").exists()).isTrue()
        assertThat(File(stateDir, "queue.json").exists()).isTrue()

        // Read everything back in a completely fresh QuranLibrary instance
        val reader = QuranLibrary()

        val sessions = reader.sessions()
        assertThat(sessions).hasSize(1)
        assertThat(sessions.first().recording.chapterId).isEqualTo(1)
        assertThat(sessions.first().positionMs).isEqualTo(12_500L)
        assertThat(sessions.first().ayah).isEqualTo(3)

        val collections = reader.collections()
        val favorites = collections.first { it.isFavorites }
        assertThat(favorites.items.map { it.recording.chapterId }).containsExactly(2)
        assertThat(favorites.reciters.map { it.reciterId }).containsExactly(51)

        val restoredCustom = collections.firstOrNull { it.id == created.id }
        assertThat(restoredCustom).isNotNull()
        assertThat(restoredCustom!!.name).isEqualTo("Night Recitations")
        assertThat(restoredCustom.items.map { it.recording.chapterId }).containsExactly(1)

        val restoredQueue = reader.restoredQueue(recording2)
        assertThat(restoredQueue).isNotNull()
        assertThat(restoredQueue!!.index).isEqualTo(1)
        assertThat(restoredQueue.recordings.map { it.chapterId }).containsExactly(1, 2).inOrder()
    }
}
