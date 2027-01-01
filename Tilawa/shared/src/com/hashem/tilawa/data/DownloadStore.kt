package com.hashem.tilawa.data

import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.data.local.Document
import com.hashem.tilawa.data.local.FileDocument
import com.hashem.tilawa.data.local.tilawaStateDirectory
import kotlinx.io.files.Path
import kotlinx.serialization.json.Json
import kotlin.concurrent.Volatile

private data class DownloadKey(
    val provider: String,
    val editionId: Int,
    val chapterId: Int,
)

private val DownloadRecord.key get() = DownloadKey(provider, editionId, chapterId)

internal interface DownloadStore {
    fun all(): List<DownloadRecord>
    fun record(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER): DownloadRecord
    /** The timing a record was saved with. */
    fun timing(record: DownloadRecord): List<VerseTiming>?
    /** False when the record couldn't be stored. What was saved before then still stands. */
    fun set(record: DownloadRecord): Boolean
    fun remove(records: List<DownloadRecord>)
}

internal class InMemoryDownloadStore : DownloadStore {
    private val records = mutableMapOf<DownloadKey, DownloadRecord>()

    override fun all(): List<DownloadRecord> = records.values.toList()

    override fun record(editionId: Int, chapterId: Int, provider: String): DownloadRecord =
        records[DownloadKey(provider, editionId, chapterId)] ?: emptyRecord(editionId, chapterId, provider)

    override fun timing(record: DownloadRecord): List<VerseTiming>? = record.timing

    override fun set(record: DownloadRecord): Boolean {
        records[record.key] = record
        return true
    }

    override fun remove(records: List<DownloadRecord>) {
        records.forEach { this.records.remove(it.key) }
    }
}

/**
 * Every record lives in one durable document, rewritten on each change. A surah's timing is most of
 * what is known about it and never changes, so each has a document of its own.
 */
internal class DocumentDownloadStore(
    private val document: Document,
    private val json: Json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    },
    private val timings: (String) -> Document,
) : DownloadStore {
    // Replaced whole, never mutated: playback looks a surah up on one thread while a finished
    // transfer saves on another. Writers still take turns, as the apps' write queues make them.
    @Volatile
    private var records: Map<DownloadKey, DownloadRecord> = document.read()
        ?.let { runCatching { json.decodeFromString<List<DownloadRecord>>(it) }.getOrNull() }
        .orEmpty()
        .associateBy { it.key }

    override fun all(): List<DownloadRecord> = records.values.toList()

    override fun record(editionId: Int, chapterId: Int, provider: String): DownloadRecord =
        records[DownloadKey(provider, editionId, chapterId)] ?: emptyRecord(editionId, chapterId, provider)

    // A record saved before timing had its own document still carries it.
    override fun timing(record: DownloadRecord): List<VerseTiming>? = record.timing
        ?: record.timingName?.let { timings(it).read() }
            ?.let { runCatching { json.decodeFromString<List<VerseTiming>>(it) }.getOrNull() }

    override fun set(record: DownloadRecord): Boolean {
        val before = records
        val replaced = before[record.key]?.timingName
        val name = record.timingName
        if (name != null) record.timing?.let { if (!timings(name).write(json.encodeToString(it))) return false }
        records = before + (record.key to if (name != null) record.copy(timing = null) else record)
        if (!persist()) {
            records = before
            if (name != null && name != replaced) timings(name).delete()
            return false
        }
        if (replaced != null && replaced != name) timings(replaced).delete()
        return true
    }

    override fun remove(records: List<DownloadRecord>) {
        val removed = records.mapNotNull { this.records[it.key] }
        if (removed.isEmpty()) return
        this.records -= removed.map { it.key }.toSet()
        persist()
        removed.forEach { record -> record.timingName?.let { timings(it).delete() } }
    }

    /** Named after the audio it times, so one version's timing never stands in for another's. */
    private val DownloadRecord.timingName: String?
        get() = checksumSha256?.takeIf { hasTiming }?.let { "$provider-$editionId-$chapterId-$it.json" }

    private fun persist(): Boolean = document.write(json.encodeToString(records.values.toList()))
}

internal fun emptyRecord(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER) = DownloadRecord(
    editionId = editionId,
    chapterId = chapterId,
    status = DownloadStatus.NOT_DOWNLOADED,
    provider = provider,
)

internal fun defaultDownloadStore(): DownloadStore = DocumentDownloadStore(FileDocument("downloads.json")) {
    FileDocument(it, Path(tilawaStateDirectory(), "timing"))
}

private val sha256 = Regex("[0-9a-fA-F]{64}")

internal fun DownloadRecord.hasCompleteMetadata(): Boolean =
    status == DownloadStatus.DOWNLOADED && chapterId in 1..114 && editionId > 0 &&
        provider.isNotBlank() &&
        !localPath.isNullOrBlank() &&
        checksumSha256?.matches(sha256) == true &&
        (byteCount ?: 0) > 0 && identity?.editionId == editionId &&
        identity.provider == provider &&
        !identity.revision.isBlank() && !identity.provider.isBlank()
