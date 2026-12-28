package com.hashem.tilawa.data

import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.data.local.Document
import com.hashem.tilawa.data.local.FileDocument
import kotlinx.serialization.json.Json
import kotlin.concurrent.Volatile

private data class DownloadKey(
    val provider: String,
    val editionId: Int,
    val chapterId: Int,
)

internal interface DownloadStore {
    fun all(): List<DownloadRecord>
    fun record(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER): DownloadRecord
    fun set(record: DownloadRecord)
    fun remove(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER)

    fun reconcile(
        editionId: Int,
        chapterId: Int,
        fileExists: Boolean,
        actualChecksumSha256: String?,
        actualByteCount: Long?,
        provider: String = DEFAULT_PROVIDER,
    ): DownloadRecord {
        val record = record(editionId, chapterId, provider)
        if (record.status == DownloadStatus.DOWNLOADING) {
            return record.copy(status = DownloadStatus.FAILED, failureMessage = "Download interrupted. Retry to continue.")
                .also(::set)
        }
        if (record.status != DownloadStatus.DOWNLOADED) return record

        val valid = fileExists && record.hasCompleteMetadata() &&
            record.checksumSha256.equals(actualChecksumSha256, ignoreCase = true) &&
            record.byteCount == actualByteCount
        if (valid) return record

        remove(editionId, chapterId, provider)
        return emptyRecord(editionId, chapterId, provider)
    }
}

internal class InMemoryDownloadStore : DownloadStore {
    private val records = mutableMapOf<DownloadKey, DownloadRecord>()

    override fun all(): List<DownloadRecord> = records.values.toList()

    override fun record(editionId: Int, chapterId: Int, provider: String): DownloadRecord =
        records[DownloadKey(provider, editionId, chapterId)] ?: emptyRecord(editionId, chapterId, provider)

    override fun set(record: DownloadRecord) {
        records[DownloadKey(record.provider, record.editionId, record.chapterId)] = record
    }

    override fun remove(editionId: Int, chapterId: Int, provider: String) {
        records.remove(DownloadKey(provider, editionId, chapterId))
    }
}

/** Every record lives in one durable document, rewritten on each change. */
internal class DocumentDownloadStore(
    private val document: Document,
    private val json: Json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    },
) : DownloadStore {
    // Replaced whole, never mutated: playback looks a surah up on one thread while a finished
    // transfer saves on another. Writers still take turns, as the apps' write queues make them.
    @Volatile
    private var records: Map<DownloadKey, DownloadRecord> = document.read()
        ?.let { runCatching { json.decodeFromString<List<DownloadRecord>>(it) }.getOrNull() }
        .orEmpty()
        .associateBy { DownloadKey(it.provider, it.editionId, it.chapterId) }

    override fun all(): List<DownloadRecord> = records.values.toList()

    override fun record(editionId: Int, chapterId: Int, provider: String): DownloadRecord =
        records[DownloadKey(provider, editionId, chapterId)] ?: emptyRecord(editionId, chapterId, provider)

    override fun set(record: DownloadRecord) {
        records = records + (DownloadKey(record.provider, record.editionId, record.chapterId) to record)
        persist()
    }

    override fun remove(editionId: Int, chapterId: Int, provider: String) {
        records = records - DownloadKey(provider, editionId, chapterId)
        persist()
    }

    private fun persist() {
        document.write(json.encodeToString(records.values.toList()))
    }
}

internal fun emptyRecord(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER) = DownloadRecord(
    editionId = editionId,
    chapterId = chapterId,
    status = DownloadStatus.NOT_DOWNLOADED,
    provider = provider,
)

internal fun defaultDownloadStore(): DownloadStore = DocumentDownloadStore(FileDocument("downloads.json"))

internal fun DownloadRecord.hasCompleteMetadata(): Boolean =
    status == DownloadStatus.DOWNLOADED && chapterId in 1..114 && editionId > 0 &&
        provider.isNotBlank() &&
        !localPath.isNullOrBlank() &&
        checksumSha256?.matches(Regex("[0-9a-fA-F]{64}")) == true &&
        (byteCount ?: 0) > 0 && identity?.editionId == editionId &&
        identity.provider == provider &&
        !identity.revision.isBlank() && !identity.provider.isBlank()
