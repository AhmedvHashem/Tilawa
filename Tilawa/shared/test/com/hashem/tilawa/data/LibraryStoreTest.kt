package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.Document
import com.hashem.tilawa.data.local.FileDocument
import com.hashem.tilawa.domain.model.ImportedRecording
import com.hashem.tilawa.domain.model.RecitationCollection.Companion.FAVORITES_ID
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import kotlinx.io.files.Path
import kotlinx.io.files.SystemFileSystem
import kotlinx.io.files.SystemTemporaryDirectory
import kotlin.random.Random
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

private class MemoryDocument(private var text: String? = null) : Document {
    var writes = 0
    /** Stands in for a full disk. */
    var refuses = false
    override fun read(): String? = text
    override fun write(text: String): Boolean {
        if (refuses) return false
        writes++
        this.text = text
        return true
    }
    override fun delete() {
        text = null
    }
}

private fun recording(
    chapterId: Int,
    editionId: Int = 123,
    provider: String = "mp3quran.net",
    revision: String? = "mp3quran.net:$editionId:https://cdn.mp3quran.net/afs",
) = SurahRecording(
    editionId = editionId,
    chapterId = chapterId,
    reciterId = 123,
    reciterName = "Alafasy",
    style = "Murattal",
    riwayah = "Hafs",
    provider = provider,
    revision = revision,
)

class LibraryStoreTest {
    @Test
    fun `an unreadable document is copied aside before anything writes over it`() {
        imports.write("[{broken")
        assertTrue(store().imports().isEmpty())
        assertEquals("[{broken", backups["imports.unreadable"]?.read())
    }

    @Test
    fun `clearing history also clears the copy made before the first import`() {
        store().recordSession(recording(1), 5_000, 60_000, null, playedAtMs = 1)
        store().addImport(ImportedRecording("a", "video", "a.m4a", "Night", null, 60_000, 9, "a".repeat(64), 1))
        assertTrue("Alafasy" in backups["sessions.before-imports"]?.read().orEmpty())
        store().clearHistory()
        assertEquals("[]", backups["sessions.before-imports"]?.read())
        assertNull(backups["sessions.unreadable"]?.read(), "Nothing is created just to be cleared")
    }

    @Test
    fun `a write the disk refuses keeps the old document and never throws`() {
        val directory = Path(SystemTemporaryDirectory, "tilawa-document-${Random.nextLong().toULong()}")
        val file = Path(directory, "a.json")
        try {
            FileDocument("a.json", directory).write("old")
            // A file stands where the directory should be.
            FileDocument("b.json", file).write("new")
            assertNull(FileDocument("b.json", file).read())
            assertEquals("old", FileDocument("a.json", directory).read())
        } finally {
            SystemFileSystem.delete(file, mustExist = false)
            SystemFileSystem.delete(directory, mustExist = false)
        }
    }

    private val sessions = MemoryDocument()
    private val collections = MemoryDocument()
    private val queue = MemoryDocument()
    private val imports = MemoryDocument()
    private val backups = mutableMapOf<String, MemoryDocument>()
    private fun imported(id: String) = ImportedRecording(id, "video-$id", "$id.m4a", "Night $id", null, 60_000, 9, "a".repeat(64), 1)
    private fun store() = LibraryStore(sessions, collections, queue, imports) { backups.getOrPut(it) { MemoryDocument() } }

    @Test
    fun `an import is kept once and renamed in place then forgotten everywhere it was held`() {
        store().addToCollection(FAVORITES_ID, recording(1), nowMs = 1)
        val before = collections.read()

        store().addImport(imported("a"))
        assertEquals(before, backups["collections.before-imports"]?.read(), "Collections are copied aside before the first import")
        assertNull(backups["sessions.before-imports"], "History had nothing to copy")
        store().addImport(imported("b"))
        store().addImport(imported("a"))
        assertEquals(listOf("a", "b"), store().imports().map { it.id }, "Newest first, each once")
        assertEquals(1, backups["collections.before-imports"]?.writes, "The copy is made once")

        val a = imported("a").recording
        assertEquals("a", a.importId)
        assertNull(recording(1).importId)
        assertFalse(a.sameTrack(imported("b").recording), "Two imports are two tracks")
        store().addToCollection(FAVORITES_ID, a, nowMs = 2)
        store().recordSession(a, 5_000, 60_000, null, playedAtMs = 3)
        store().saveQueue(listOf(recording(1), a, recording(2)), index = 2)

        assertTrue(store().updateImport("a", "  Tarawih  ", " "))
        assertEquals("Tarawih" to null, store().imports().first().let { it.title to it.reciter })
        assertTrue(store().updateImport("a", " ", "Reciter"))
        assertEquals("Tarawih" to "Reciter", store().imports().first().let { it.title to it.reciter }, "A blank title keeps the name")
        assertFalse(store().updateImport("missing", "x", null))

        assertTrue(store().removeImport("a"))
        assertFalse(store().removeImport("a"))
        assertEquals(listOf("b"), store().imports().map { it.id })
        assertEquals(listOf(recording(1)), store().collections().first().items.map { it.recording })
        assertTrue(store().sessions().isEmpty())
        assertEquals(SavedQueue(listOf(recording(1), recording(2)), 1), store().restoredQueue(recording(2)), "The queue keeps its place")
    }

    @Test
    fun `a relaunch restores the saved queue at the restored surah`() {
        val playlist = listOf(recording(36), recording(1, editionId = 7), recording(36))
        store().saveQueue(playlist, index = 2)
        assertEquals(SavedQueue(playlist, 2), store().restoredQueue(recording(36)), "The saved place wins over an earlier copy")
        assertEquals(1, store().restoredQueue(recording(1, editionId = 7))?.index, "Another surah in the queue moves the place")
        assertNull(store().restoredQueue(recording(2)), "A surah outside the queue restores its edition instead")

        store().recordSession(recording(36), 5_000, 60_000, null, playedAtMs = 1)
        store().clearHistory()
        assertNull(store().restoredQueue(recording(36)), "Clearing history forgets the queue")
        store().saveQueue(emptyList(), index = -1)
        assertNull(store().restoredQueue(recording(36)), "An empty queue clears it")
    }

    @Test
    fun partialReplayAfterCompletionUsesLatestSafePosition() {
        val track = recording(1, revision = "a")
        val writer = store()
        for (position in listOf(60_000L, 59_000L, 30_000L)) {
            writer.recordSession(track, position, 60_000L, null, 1L)
            val saved = store().sessions().single()
            assertEquals(if (position == 30_000L) position else 0L, saved.resumePositionMs("a"))
            assertEquals(0L, saved.resumePositionMs("b"))
        }
    }

    @Test
    fun `a replayed surah updates one session newest first across instances`() {
        store().apply {
            recordSession(recording(1), positionMs = 30_000, durationMs = 60_000, ayah = 3, playedAtMs = 1)
            recordSession(recording(2), positionMs = 10_000, durationMs = 100_000, ayah = null, playedAtMs = 2)
            recordSession(recording(1), positionMs = 6_000, durationMs = 60_000, ayah = 1, playedAtMs = 3)
        }

        val loaded = store().sessions()
        assertEquals(listOf(1, 2), loaded.map { it.recording.chapterId })
        assertEquals(6_000, loaded[0].positionMs)
        assertEquals(0.5, loaded[0].heardFraction, "heard keeps the furthest point reached")
    }

    @Test
    fun `removing and clearing history is durable`() {
        store().apply {
            recordSession(recording(1), 1_000, 60_000, null, 1)
            recordSession(recording(2), 1_000, 60_000, null, 2)
            removeSession(123, 1)
        }
        assertEquals(listOf(2), store().sessions().map { it.recording.chapterId })
        store().clearHistory()
        assertTrue(store().sessions().isEmpty())
    }

    @Test
    fun `favorites always exists and cannot be renamed moved or deleted`() {
        val store = store()
        assertEquals(FAVORITES_ID, store.collections().single().id)
        assertFalse(store.renameCollection(FAVORITES_ID, "Mine", 1))
        assertFalse(store.deleteCollection(FAVORITES_ID))
        assertFalse(store.moveCollection(FAVORITES_ID, 1))

        val night = store.createCollection("Night", 1)!!
        store.moveCollection(night.id, 0)
        assertEquals(FAVORITES_ID, store().collections().first().id)
    }

    @Test
    fun `a collection keeps its manual order and ignores duplicates across instances`() {
        val id = store().createCollection("  Night recitation ", 1)!!.id
        store().apply {
            addToCollection(id, recording(67), 2)
            addToCollection(id, recording(36), 3)
            addToCollection(id, recording(67), 4)
            moveCollectionItem(id, fromIndex = 1, toIndex = 0, nowMs = 5)
        }

        val loaded = store().collections().first { it.id == id }
        assertEquals("Night recitation", loaded.name)
        assertEquals(listOf(36, 67), loaded.items.map { it.recording.chapterId })
        assertEquals(5, loaded.updatedAtMs)
    }

    @Test
    fun `user collections can be renamed reordered and deleted`() {
        val store = store()
        val a = store.createCollection("A", 1)!!
        val b = store.createCollection("B", 2)!!
        assertFalse(store.createCollection("   ", 3) != null)

        assertTrue(store.moveCollection(b.id, 0))
        assertTrue(store.renameCollection(a.id, "Renamed", 4))
        assertEquals(listOf("Favorites", "B", "Renamed"), store().collections().map { it.name })

        assertTrue(store.deleteCollection(b.id))
        assertEquals(listOf("Favorites", "Renamed"), store().collections().map { it.name })
    }

    @Test
    fun `favorite reciters are kept once and survive a new instance`() {
        // A document written before favorite reciters existed still loads.
        collections.write("""[{"id":"favorites","name":"Favorites","items":[],"updatedAtMs":0}]""")
        store().apply {
            assertTrue(addFavoriteReciter(123, "Mishary Rashid Alafasy", 1))
            addFavoriteReciter(54, "Abdur-Rahman As-Sudais", 2)
            addFavoriteReciter(123, "Mishary Rashid Alafasy", 3)
        }
        assertEquals(listOf(123, 54), store().collections().first().reciters.map { it.reciterId })

        store().removeFavoriteReciter(123, 4)
        assertEquals(listOf(54), store().collections().first().reciters.map { it.reciterId })
    }

    @Test
    fun `legacy documents without provider or revision load as mp3quran and write explicit provider`() {
        sessions.write(
            """[{"recording":{"editionId":123,"chapterId":1,"reciterId":123,"reciterName":"Alafasy","style":"Murattal","riwayah":"Hafs"},"positionMs":15000,"durationMs":60000,"ayah":2,"heardFraction":0.25,"lastPlayedAtMs":10}]"""
        )
        collections.write(
            """[{"id":"favorites","name":"Favorites","items":[{"recording":{"editionId":123,"chapterId":1,"reciterId":123,"reciterName":"Alafasy","style":"Murattal","riwayah":"Hafs"},"addedAtMs":10}],"updatedAtMs":10,"reciters":[{"reciterId":123,"name":"Alafasy","addedAtMs":10}]}]"""
        )

        val migratedSession = store().sessions().single()
        assertEquals("mp3quran.net", migratedSession.recording.provider)
        assertEquals(15_000L, migratedSession.resumePositionMs("mp3quran.net:123:https://cdn.mp3quran.net/afs"))

        val migratedFavorites = store().collections().first()
        assertEquals("mp3quran.net", migratedFavorites.items.single().recording.provider)
        assertEquals("mp3quran.net", migratedFavorites.reciters.single().provider)

        // Updating writes the explicit provider namespace back to disk.
        store().recordSession(recording(1), positionMs = 20_000, durationMs = 60_000, ayah = 3, playedAtMs = 20)
        assertTrue(sessions.read()!!.contains(""""provider":"mp3quran.net""""))
    }

    @Test
    fun `provider namespace isolates records and changed revision resets stale resume`() {
        val mp3Recording = recording(chapterId = 1, editionId = 11, provider = "mp3quran.net", revision = "rev-1")
        val itqanRecording = recording(chapterId = 1, editionId = 11, provider = "itqan.dev", revision = "itqan-rev-1")

        store().apply {
            recordSession(mp3Recording, positionMs = 30_000, durationMs = 60_000, ayah = 4, playedAtMs = 1)
            recordSession(itqanRecording, positionMs = 12_000, durationMs = 46_896, ayah = 2, playedAtMs = 2)
            addToCollection(FAVORITES_ID, mp3Recording, 1)
            addToCollection(FAVORITES_ID, itqanRecording, 2)
            addFavoriteReciter(11, "Reciter A", 1, provider = "mp3quran.net")
            addFavoriteReciter(11, "Reciter B", 2, provider = "itqan.dev")
        }

        assertEquals(2, store().sessions().size)
        assertEquals(2, store().collections().first().items.size)
        assertEquals(2, store().collections().first().reciters.size)

        val savedMp3 = store().sessions().first { it.recording.provider == "mp3quran.net" }
        assertEquals(30_000L, savedMp3.resumePositionMs("rev-1"))
        assertEquals(0L, savedMp3.resumePositionMs("rev-2"), "changed audio master revision must not seek to stale offset")

        // Replaying on a new audio revision resets heardFraction instead of carrying over old master progress.
        store().recordSession(mp3Recording.copy(revision = "rev-2"), positionMs = 6_000, durationMs = 60_000, ayah = 1, playedAtMs = 3)
        val updatedMp3 = store().sessions().first { it.recording.provider == "mp3quran.net" }
        assertEquals(0.1, updatedMp3.heardFraction)

        store().removeSession(mp3Recording)
        assertEquals(listOf("itqan.dev"), store().sessions().map { it.recording.provider })

        store().removeFromCollection(FAVORITES_ID, mp3Recording, 4)
        assertEquals(listOf("itqan.dev"), store().collections().first().items.map { it.recording.provider })

        store().removeFavoriteReciter(11, 5, provider = "mp3quran.net")
        assertEquals(listOf("itqan.dev"), store().collections().first().reciters.map { it.provider })
    }

    @Test
    fun `no-op mutations skip redundant document writes`() {
        val store = store()
        val id = store.createCollection("Daily", 1)!!.id
        val rec = recording(1)
        assertTrue(store.addToCollection(id, rec, 2))
        val writesAfterAdd = collections.writes
        assertTrue(store.addToCollection(id, rec, 3))
        assertEquals(writesAfterAdd, collections.writes)

        assertTrue(store.addFavoriteReciter(123, "Alafasy", 4))
        val writesAfterFav = collections.writes
        assertTrue(store.addFavoriteReciter(123, "Alafasy", 5))
        assertEquals(writesAfterFav, collections.writes)

        val sessionWrites = sessions.writes
        store.clearHistory()
        assertEquals(sessionWrites, sessions.writes)
    }

    @Test
    fun `an import that comes back keeps the names its entry has now`() {
        val store = store()
        assertTrue(store.addImport(imported("a")))
        store.updateImport("a", "Tarawih", "Reciter")
        assertTrue(store.addImport(imported("a").copy(byteCount = 10)))
        assertEquals(Triple("Tarawih", "Reciter", 10L), store().imports().single().let { Triple(it.title, it.reciter, it.byteCount) })
    }

    @Test
    fun `an import the disk refuses isn't listed`() {
        val store = store()
        imports.refuses = true
        assertFalse(store.addImport(imported("a")))
        assertTrue(store.imports().isEmpty())
    }

    @Test
    fun `an import whose removal is cut short is still there to remove`() {
        val store = store()
        store.addImport(imported("a"))
        store.recordSession(imported("a").recording, 5_000, 60_000, null, playedAtMs = 1)
        // Its entry is written last, so a quit before that is an entry that never went.
        imports.refuses = true
        store.removeImport("a")

        val reopened = store()
        assertTrue(reopened.sessions().isEmpty())
        assertEquals(listOf("a"), reopened.imports().map { it.id })
        imports.refuses = false
        assertTrue(reopened.removeImport("a"))
        assertTrue(store().imports().isEmpty())
    }
}
