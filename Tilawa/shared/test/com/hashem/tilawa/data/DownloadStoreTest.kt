package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.Document
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.domain.model.VerseTiming
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** Stands in for a file on disk: what one store writes, the next store reads. */
private class FakeDocument(private var text: String? = null) : Document {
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

class DownloadStoreTest {
    private val timings = mutableMapOf<String, FakeDocument>()

    private fun DocumentDownloadStore(document: Document) =
        DocumentDownloadStore(document) { name -> timings.getOrPut(name) { FakeDocument() } }

    private fun saved(chapterId: Int, checksum: Char, startMs: Long) = DownloadRecord(
        editionId = 101,
        chapterId = chapterId,
        status = DownloadStatus.DOWNLOADED,
        localPath = "audio/$chapterId.mp3",
        checksumSha256 = checksum.toString().repeat(64),
        byteCount = 42,
        timing = listOf(VerseTiming(1, startMs, startMs + 5)),
    )

    @Test
    fun `timing stays out of the document that every change rewrites`() {
        val document = FakeDocument()
        val store = DocumentDownloadStore(document)
        store.set(saved(1, 'a', startMs = 70))
        // Saved again as it was: the timing it shares with itself stays.
        store.set(saved(1, 'a', startMs = 70))

        assertFalse("startMs" in document.read().orEmpty())
        val reopened = DocumentDownloadStore(document)
        val record = reopened.record(101, 1)
        assertTrue(record.hasTiming)
        assertEquals(70, reopened.timing(record)?.single()?.startMs)

        // Another version brings its own, and the earlier one's goes.
        reopened.set(saved(1, 'b', startMs = 90))
        assertEquals(90, reopened.timing(reopened.record(101, 1))?.single()?.startMs)
        assertEquals(1, timings.values.count { it.read() != null })
    }

    @Test
    fun `a record the disk refuses leaves the earlier version and its timing`() {
        val document = FakeDocument()
        val store = DocumentDownloadStore(document)
        assertTrue(store.set(saved(1, 'a', startMs = 70)))

        fun assertEarlierStands() {
            for (reader in listOf(store, DocumentDownloadStore(document))) {
                val record = reader.record(101, 1)
                assertEquals("a".repeat(64), record.checksumSha256)
                assertEquals(70, reader.timing(record)?.single()?.startMs)
            }
        }
        document.refuses = true
        assertFalse(store.set(saved(1, 'b', startMs = 90)))
        assertEarlierStands()
        assertEquals(1, timings.values.count { it.read() != null }, "The refused version's timing goes too")

        document.refuses = false
        timings.values.forEach { it.refuses = true }
        assertFalse(store.set(saved(1, 'b', startMs = 90)))
        assertEarlierStands()
    }

    @Test
    fun `a record saved with its timing inside still has it`() {
        val inline = """[{"editionId":101,"chapterId":1,"status":"DOWNLOADED","timing":[{"verseNumber":1,"startMs":7,"endMs":9}]}]"""
        val store = DocumentDownloadStore(FakeDocument(inline))
        val record = store.record(101, 1)
        assertTrue(record.hasTiming)
        assertEquals(7, store.timing(record)?.single()?.startMs)
    }

    @Test
    fun `any number of records leave in one write`() {
        val document = FakeDocument()
        val store = DocumentDownloadStore(document)
        (1..5).forEach { store.set(saved(it, 'a', startMs = 0)) }
        val writes = document.writes

        store.remove(store.all().filter { it.chapterId != 3 })
        assertEquals(writes + 1, document.writes)
        assertEquals(listOf(3), DocumentDownloadStore(document).all().map { it.chapterId })
        assertEquals(1, timings.values.count { it.read() != null })

        store.remove(emptyList())
        assertEquals(writes + 1, document.writes)
    }

    @Test
    fun `download metadata survives a new store instance`() {
        val document = FakeDocument()
        val expected = DownloadRecord(
            editionId = 101,
            chapterId = 1,
            status = DownloadStatus.DOWNLOADED,
            localPath = "file:///path/001.mp3",
            checksumSha256 = "a".repeat(64),
            byteCount = 42,
        )

        DocumentDownloadStore(document).set(expected)

        assertEquals(expected, DocumentDownloadStore(document).record(101, 1))
    }

    @Test
    fun `a corrupt document reads as empty instead of failing`() {
        val document = FakeDocument("not json at all")
        val store = DocumentDownloadStore(document)

        assertEquals(emptyList(), store.all())
        assertEquals(DownloadStatus.NOT_DOWNLOADED, store.record(101, 1).status)

        store.set(DownloadRecord(101, 1, DownloadStatus.DOWNLOADING))
        assertEquals(DownloadStatus.DOWNLOADING, DocumentDownloadStore(document).record(101, 1).status)
    }

    @Test
    fun `records keep separate identities in one document`() {
        val document = FakeDocument()
        val store = DocumentDownloadStore(document)
        store.set(DownloadRecord(101, 1, DownloadStatus.DOWNLOADING))
        store.set(DownloadRecord(102, 1, DownloadStatus.FAILED))

        val reopened = DocumentDownloadStore(document)
        assertEquals(DownloadStatus.DOWNLOADING, reopened.record(101, 1).status)
        assertEquals(DownloadStatus.FAILED, reopened.record(102, 1).status)
        assertEquals(DownloadStatus.NOT_DOWNLOADED, reopened.record(101, 2).status)

        reopened.remove(listOf(reopened.record(101, 1)))
        assertEquals(1, DocumentDownloadStore(document).all().size)
    }

    @Test
    fun `provider namespace isolates download records across providers and migrates legacy json`() {
        val document = FakeDocument("""[{"editionId":101,"chapterId":1,"status":"DOWNLOADING"}]""")
        val store = DocumentDownloadStore(document)
        assertEquals(DownloadStatus.DOWNLOADING, store.record(101, 1, provider = "mp3quran.net").status)
        assertEquals(DownloadStatus.NOT_DOWNLOADED, store.record(101, 1, provider = "itqan.dev").status)

        store.set(DownloadRecord(editionId = 101, chapterId = 1, status = DownloadStatus.FAILED, provider = "itqan.dev"))
        assertTrue(document.read()!!.contains(""""provider":"itqan.dev""""))

        val reopened = DocumentDownloadStore(document)
        assertEquals(DownloadStatus.DOWNLOADING, reopened.record(101, 1, provider = "mp3quran.net").status)
        assertEquals(DownloadStatus.FAILED, reopened.record(101, 1, provider = "itqan.dev").status)
    }
}
