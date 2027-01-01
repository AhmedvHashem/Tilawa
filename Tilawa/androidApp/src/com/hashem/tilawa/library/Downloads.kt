package com.hashem.tilawa.library

import android.content.Context
import android.media.MediaDataSource
import android.net.ConnectivityManager
import android.net.Uri
import androidx.annotation.OptIn
import androidx.core.net.toUri
import androidx.media3.common.util.UnstableApi
import androidx.media3.database.StandaloneDatabaseProvider
import androidx.media3.datasource.DataSource
import androidx.media3.datasource.DataSourceInputStream
import androidx.media3.datasource.DataSpec
import androidx.media3.datasource.DefaultDataSource
import androidx.media3.datasource.DefaultHttpDataSource
import androidx.media3.datasource.cache.Cache
import androidx.media3.datasource.cache.CacheDataSource
import androidx.media3.datasource.cache.ContentMetadata
import androidx.media3.datasource.cache.NoOpCacheEvictor
import androidx.media3.datasource.cache.SimpleCache
import androidx.media3.exoplayer.offline.Download
import androidx.media3.exoplayer.offline.DownloadManager
import androidx.media3.exoplayer.offline.DownloadRequest
import androidx.media3.exoplayer.offline.DownloadService
import androidx.media3.exoplayer.scheduler.Requirements
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.DownloadRecord
import com.hashem.tilawa.domain.model.DownloadStatus
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.playback.QueueItem
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import java.io.File
import java.security.MessageDigest
import java.util.Locale
import java.util.concurrent.Executors

/** One surah of one recording, whichever version of its audio the catalog lists. */
data class TrackKey(val provider: String, val editionId: Int, val chapterId: Int)

val SurahRecording.downloadKey: TrackKey
    get() = TrackKey(provider, editionId, chapterId)

enum class DownloadPhase { QUEUED, WAITING_FOR_NETWORK, DOWNLOADING, PAUSED, VERIFYING, SAVED, FAILED, BLOCKED }

data class DownloadState(val phase: DownloadPhase, val received: Long = 0, val expected: Long = 0) {
    /** Still on its way without anyone's help. */
    val isActive: Boolean
        get() = phase == DownloadPhase.QUEUED || phase == DownloadPhase.WAITING_FOR_NETWORK ||
            phase == DownloadPhase.DOWNLOADING || phase == DownloadPhase.VERIFYING

    val fraction: Float
        get() = if (expected > 0) (received.toFloat() / expected).coerceIn(0f, 1f) else 0f
}

/** A surah kept on this device. [recording] holds the names it was saved under. */
data class SavedSurah(
    val recording: SurahRecording?,
    val bytes: Long,
    val path: String,
    val revision: String?,
    val hasTiming: Boolean,
)

/** A surah that is waiting, transferring, paused or failed. */
data class Transfer(val key: TrackKey, val recording: SurahRecording?, val state: DownloadState)

data class DownloadsState(
    val isLoaded: Boolean = false,
    val saved: Map<TrackKey, SavedSurah> = emptyMap(),
    /** In the order they were asked for. */
    val transfers: List<Transfer> = emptyList(),
    /** No connection at all, as opposed to one the listener hasn't allowed. */
    val isOffline: Boolean = false,
) {
    private val byKey: Map<TrackKey, Transfer> = transfers.associateBy { it.key }

    val savedBytes: Long get() = saved.values.sumOf { it.bytes }
    val partialBytes: Long get() = transfers.sumOf { it.state.received }

    /** Saved in the version the catalog lists: what a row's check means. */
    fun isSaved(recording: SurahRecording): Boolean {
        val copy = saved[recording.downloadKey] ?: return false
        return copy.revision == null || recording.revision == null || copy.revision == recording.revision
    }

    /** What the player opens for the listed version's saved copy. Null when there is none. */
    fun savedUrl(recording: SurahRecording): String? =
        if (isSaved(recording)) saved[recording.downloadKey]?.let { DownloadPaths.playbackUrl(it.path) } else null

    /** One surah's state for a row: its transfer, else whether the listed version is saved. */
    fun state(recording: SurahRecording): DownloadState? =
        byKey[recording.downloadKey]?.state
            ?: if (isSaved(recording)) DownloadState(DownloadPhase.SAVED) else null
}

/** Where saved audio lives and what it is called. Pure, so the JVM tests cover it. */
object DownloadPaths {
    const val SAVED_SCHEME = "tilawa-saved"

    /**
     * The name a surah's audio is kept under. Built from ids and a hash alone, so no reciter
     * name, remote path or raw revision reaches storage.
     */
    fun relativePath(key: TrackKey, revision: String): String? {
        if (key.provider != DEFAULT_PROVIDER) return null
        val hash = MessageDigest.getInstance("SHA-256").digest(revision.toByteArray())
            .joinToString("") { "%02x".format(Locale.ROOT, it) }
        return "audio/v1/$DEFAULT_PROVIDER/${key.editionId}/$hash/${"%03d".format(Locale.ROOT, key.chapterId)}.mp3"
    }

    /** The surah a saved name belongs to, or null for anything this app didn't name. */
    fun key(path: String): TrackKey? {
        val parts = path.split('/')
        if (parts.size != 6 || parts[0] != "audio" || parts[1] != "v1" || !parts[5].endsWith(".mp3")) return null
        val edition = parts[3].toIntOrNull() ?: return null
        val chapter = parts[5].removeSuffix(".mp3").toIntOrNull() ?: return null
        return TrackKey(parts[2], edition, chapter)
    }

    /** What the player opens: a stream's address, or the saved copy the core resolved. */
    fun playbackUrl(trackUrl: String): String =
        if (trackUrl.startsWith("http://") || trackUrl.startsWith("https://")) trackUrl else "$SAVED_SCHEME:///$trackUrl"

    /** The saved name inside a [playbackUrl], or null for a stream. */
    fun savedPath(scheme: String?, path: String?): String? =
        if (scheme == SAVED_SCHEME) path.orEmpty().removePrefix("/") else null

    // ponytail: an ID3 tag or a frame sync at the first byte. A decoder's own probe if a provider
    // ever serves audio that starts with neither.
    fun isAudio(head: ByteArray, count: Int): Boolean =
        count >= 3 && ((head[0] == 'I'.code.toByte() && head[1] == 'D'.code.toByte() && head[2] == '3'.code.toByte()) ||
            (head[0] == 0xFF.toByte() && (head[1].toInt() and 0xE0) == 0xE0))
}

/**
 * Surahs kept for listening without a connection. Media3's download manager transfers them into
 * its own cache, which the player reads back through; the core records each one once its bytes
 * have been checked.
 */
@OptIn(UnstableApi::class)
class Downloads(
    context: Context,
    private val library: QuranLibrary,
    private val writes: LibraryWriteExecutor,
    private val preferences: AppPreferences,
    private val scope: CoroutineScope,
) {
    private val context = context.applicationContext
    private val database = StandaloneDatabaseProvider(this.context)
    // In files, not the cache directory: the system never empties it, and nothing here is evicted.
    private val root = File(this.context.filesDir, "audio")
    private val cache: Cache = SimpleCache(root, NoOpCacheEvictor(), database)

    val manager: DownloadManager = DownloadManager(
        this.context,
        database,
        cache,
        DefaultHttpDataSource.Factory(),
        Executors.newFixedThreadPool(MAX_PARALLEL),
    )

    private val _state = MutableStateFlow(DownloadsState())
    val state: StateFlow<DownloadsState> = _state.asStateFlow()

    /** Every download Media3 holds, by saved name, in the order asked for. */
    private val known = LinkedHashMap<String, Download>()
    private val verifying = HashSet<String>()
    /** Transfers whose bytes arrived but didn't pass. True when the bytes themselves were wrong. */
    private val failedChecks = HashMap<String, Boolean>()
    private var saved: Map<TrackKey, SavedSurah> = emptyMap()
    private var loaded = false
    private var allowedOnce = false
    private var poll: Job? = null

    /** Copies already removed from the library that the player is still reading. */
    private val heldByPlayer = HashSet<String>()

    /** What the player has open. It reads the cache as it plays, so its copy goes only once it moves on. */
    var playing: TrackKey? = null
        set(value) {
            field = value
            val ready = heldByPlayer.filter { DownloadPaths.key(it) != value }
            heldByPlayer.removeAll(ready.toSet())
            ready.forEach(::removeContent)
        }

    private val listener = object : DownloadManager.Listener {
        override fun onDownloadChanged(downloadManager: DownloadManager, download: Download, finalException: Exception?) {
            known[download.request.id] = download
            if (download.state == Download.STATE_COMPLETED && loaded) verify(download)
            // A short surah can finish between two polls, so a full store turns a transfer away as
            // it starts. ponytail: its size is unknown until bytes arrive, so one surah can still
            // land past the limit; a HEAD before starting if that ever matters.
            if (download.state == Download.STATE_DOWNLOADING && !hasRoom(listOf(download))) block(download)
            publish()
        }

        override fun onDownloadRemoved(downloadManager: DownloadManager, download: Download) {
            known.remove(download.request.id)
            publish()
        }

        override fun onRequirementsStateChanged(downloadManager: DownloadManager, requirements: Requirements, notMetRequirements: Int) =
            publish()

        override fun onIdle(downloadManager: DownloadManager) {
            if (!allowedOnce) return
            allowedOnce = false
            downloadManager.requirements = requirements()
            releaseWaiting()
        }
    }

    init {
        manager.maxParallelDownloads = MAX_PARALLEL
        manager.minRetryCount = 3
        manager.requirements = requirements()
        manager.addListener(listener)
        scope.launch { load() }
        scope.launch {
            preferences.downloadsOnMobileData.drop(1).collect { if (!allowedOnce) manager.requirements = requirements() }
        }
        scope.launch {
            preferences.downloadLimitBytes.drop(1).collect { resume(blocked()) }
        }
    }

    /**
     * A record whose audio is gone stops counting, and its surah streams again. Unfinished
     * transfers come back as Media3 left them.
     */
    private suspend fun load() {
        val kept = withContext(writes.dispatcher) {
            val found = HashMap<TrackKey, SavedSurah>()
            val gone = mutableListOf<DownloadRecord>()
            for (record in library.downloads()) {
                if (record.status != DownloadStatus.DOWNLOADED) continue
                val key = TrackKey(record.provider, record.editionId, record.chapterId)
                val path = record.localPath
                val bytes = record.byteCount
                if (path != null && bytes != null && cache.isCached(path, 0, bytes)) {
                    found[key] = SavedSurah(record.recording, bytes, path, record.identity?.revision, record.hasTiming)
                } else {
                    gone += record
                }
            }
            library.removeDownloads(gone)
            found
        }
        val held = withContext(Dispatchers.IO) {
            buildList { manager.downloadIndex.getDownloads().use { cursor -> while (cursor.moveToNext()) add(cursor.download) } }
        }
        saved = kept
        for (download in held) known.putIfAbsent(download.request.id, download)
        loaded = true
        // A transfer that finished as Tilawa closed still needs its check.
        val paths = kept.values.mapTo(HashSet()) { it.path }
        known.values.filter { it.state == Download.STATE_COMPLETED && it.request.id !in paths }.forEach {
            if (it.stopReason == STOP_REMOVED) removeContent(it.request.id) else verify(it)
        }
        if (!allowedOnce) releaseWaiting()
        appOpened()
        publish()
    }

    // Requests

    /**
     * Saves each surah that isn't saved or on its way, so two lists asking for one surah transfer
     * it once. A surah that stopped goes back in line.
     */
    fun download(items: List<QueueItem>) {
        for (item in items) {
            val recording = item.recording
            val key = recording.downloadKey
            val path = DownloadPaths.relativePath(key, item.edition.revision) ?: continue
            if (saved[key]?.path == path) continue
            if (heldByPlayer.remove(path)) {
                // Removed while it plays and wanted again: its bytes never left.
                manager.setStopReason(path, Download.STOP_REASON_NONE)
                known[path]?.let(::verify)
                continue
            }
            // One transfer per surah: what an earlier version left behind goes.
            transferIds(listOf(key)).filter { it != path }.forEach(::discard)
            val existing = known[path]
            if (existing != null && path !in failedChecks && existing.state != Download.STATE_FAILED) {
                if (existing.state == Download.STATE_STOPPED) manager.setStopReason(path, startReason)
                continue
            }
            // Wrong bytes go first, or the transfer would find them in the cache and end with them again.
            if (failedChecks.remove(path) == true) manager.removeDownload(path)
            enqueue(path, item.audioUrl, recording)
        }
        keepAlive()
    }

    private fun enqueue(path: String, url: String, recording: SurahRecording) = manager.addDownload(
        DownloadRequest.Builder(path, url.toUri())
            .setCustomCacheKey(path)
            .setData(Json.encodeToString(SurahRecording.serializer(), recording).toByteArray())
            .build(),
        startReason,
    )

    /** Puts stopped transfers back in line: paused, failed, or blocked for room. */
    fun resume(keys: Collection<TrackKey>) {
        for (id in transferIds(keys)) {
            val download = known[id] ?: continue
            when {
                failedChecks.remove(id) == true -> {
                    // The bytes were wrong, so they go and the transfer starts over.
                    manager.removeDownload(id)
                    manager.addDownload(download.request, startReason)
                }
                download.state == Download.STATE_COMPLETED -> verify(download)
                download.state == Download.STATE_FAILED -> manager.addDownload(download.request, startReason)
                download.state == Download.STATE_STOPPED -> manager.setStopReason(id, startReason)
            }
        }
        keepAlive()
        publish()
    }

    /** Stops transfers and keeps what has arrived, to carry on from later. */
    fun pause(keys: Collection<TrackKey>) {
        for (id in transferIds(keys)) {
            val download = known[id] ?: continue
            val state = download.state
            if (state == Download.STATE_QUEUED || state == Download.STATE_DOWNLOADING || state == Download.STATE_RESTARTING ||
                download.stopReason == STOP_WAITING
            ) {
                manager.setStopReason(id, STOP_PAUSED)
            }
        }
    }

    /**
     * Lets these transfers use mobile data. Media3 allows a network for all of them or none, so the
     * others are held until these are done.
     */
    fun allowOnce(keys: Collection<TrackKey>) {
        val allowed = transferIds(keys).toSet()
        for ((id, download) in known) {
            if (id in allowed) {
                if (download.stopReason == STOP_WAITING) manager.setStopReason(id, Download.STOP_REASON_NONE)
            } else if (!allowedOnce && !download.isTerminalState && download.state != Download.STATE_STOPPED) {
                manager.setStopReason(id, STOP_WAITING)
            }
        }
        allowedOnce = true
        manager.requirements = Requirements(Requirements.NETWORK)
    }

    /** What joins the line while mobile data is allowed for others waits for them, and a full store turns it away. */
    private val startReason: Int
        get() = when {
            !hasRoom(emptyList()) -> STOP_BLOCKED
            allowedOnce -> STOP_WAITING
            else -> Download.STOP_REASON_NONE
        }

    /** Stops a transfer that doesn't fit, and the line behind it: each would start in its place and leave a part. */
    private fun block(download: Download) {
        for ((id, other) in known) {
            if (id == download.request.id || other.state == Download.STATE_QUEUED) manager.setStopReason(id, STOP_BLOCKED)
        }
    }

    private fun releaseWaiting() {
        for ((id, download) in known) if (download.stopReason == STOP_WAITING) manager.setStopReason(id, Download.STOP_REASON_NONE)
    }

    /** Stops transfers and discards what has arrived. Saved surahs stay. */
    fun cancel(keys: Collection<TrackKey>) {
        transferIds(keys).forEach(::discard)
        publish()
    }

    private fun discard(id: String) {
        failedChecks.remove(id)
        // A check under way finds its place gone and records nothing.
        verifying.remove(id)
        manager.removeDownload(id)
    }

    /** Removes saved audio. The surahs stay in collections and history, and stream. */
    fun remove(keys: Collection<TrackKey>) {
        val gone = keys.mapNotNull { key -> saved[key]?.let { key to it } }
        if (gone.isEmpty()) return
        saved = saved - gone.map { it.first }.toSet()
        for ((_, copy) in gone) removeContent(copy.path)
        writes.enqueue { library.removeDownloads(gone.map { (key) -> library.download(key.provider, key.editionId, key.chapterId) }) }
        publish()
    }

    fun transferKeys(): List<TrackKey> = _state.value.transfers.map { it.key }

    private fun blocked(): List<TrackKey> =
        _state.value.transfers.filter { it.state.phase == DownloadPhase.BLOCKED }.map { it.key }

    /** A surah's transfers by saved name, apart from the copy it already has and one the player is still reading. */
    private fun transferIds(keys: Collection<TrackKey>): List<String> {
        val wanted = keys.toSet()
        return known.keys.filter { id ->
            DownloadPaths.key(id) in wanted && saved[DownloadPaths.key(id)]?.path != id && id !in heldByPlayer
        }
    }

    private fun removeContent(path: String) {
        if (playing != null && DownloadPaths.key(path) == playing) {
            heldByPlayer += path
            // Kept with the download, so a relaunch removes it instead of checking it again.
            if (known.containsKey(path)) manager.setStopReason(path, STOP_REMOVED)
            return
        }
        if (known.containsKey(path)) manager.removeDownload(path)
        else scope.launch(Dispatchers.IO) { try { cache.removeResource(path) } catch (_: Exception) {} }
    }

    /** Tilawa came to the front. A launch in the background, such as for a headset button, couldn't start the service. */
    fun appOpened() {
        if (known.values.any { !it.isTerminalState }) keepAlive()
    }

    // ponytail: the service holds the process only while Tilawa was opened by the listener. A
    // PlatformScheduler restarts transfers after the system kills it, if that is ever needed.
    private fun keepAlive() {
        // Refused while the app is in the background, where the transfers wait for it to be opened.
        try { DownloadService.start(context, TilawaDownloadService::class.java) } catch (_: IllegalStateException) {}
    }

    // Checks

    /** A finished transfer counts only once its bytes are whole audio and the core has recorded it. */
    private fun verify(download: Download) {
        val id = download.request.id
        val key = DownloadPaths.key(id) ?: return
        val recording = recordingOf(download)
        if (recording == null) {
            manager.removeDownload(id)
            return
        }
        if (!verifying.add(id)) return
        failedChecks.remove(id)
        scope.launch {
            // The checked track when it passed; otherwise whether the bytes themselves were wrong.
            var badBytes = false
            val passed = withContext(Dispatchers.IO) {
                val checked = runCatching { check(id, download.request.uri, download.contentLength) }.getOrNull()
                badBytes = checked == null
                if (checked == null) return@withContext null
                val track = runCatching { library.remoteSurah(key.chapterId, key.editionId).track }.getOrNull()
                    ?: return@withContext null
                checked to track
            }
            // Cancelled while it was checked: its bytes are gone, and whatever was saved before stays.
            if (!verifying.remove(id)) return@launch
            if (passed == null) {
                failedChecks[id] = badBytes
            } else if (DownloadPaths.relativePath(key, passed.second.identity.revision) != id) {
                // The catalog moved on while this transferred, so the version it lists now is fetched instead.
                val track = passed.second
                manager.removeDownload(id)
                DownloadPaths.relativePath(key, track.identity.revision)
                    ?.let { enqueue(it, track.trackUrl, recording.copy(revision = track.identity.revision)) }
            } else {
                val (checked, track) = passed
                val previous = saved[key]
                writes.enqueue {
                    val isRecorded = library.completeDownload(key.chapterId, track, id, checked.first, checked.second, recording)
                    scope.launch { recorded(key, id, previous, isRecorded) }
                }
                saved = saved + (key to SavedSurah(recording, checked.second, id, track.identity.revision, track.timing != null))
            }
            publish()
        }
        publish()
    }

    /**
     * The earlier version goes only once the new one is on record. When the disk refused the record,
     * what was there before still stands, and Retry checks the new bytes again.
     */
    private fun recorded(key: TrackKey, id: String, previous: SavedSurah?, isRecorded: Boolean) {
        if (isRecorded) {
            if (previous != null && previous.path != id) removeContent(previous.path)
        } else if (saved[key]?.path == id) {
            saved = if (previous != null) saved + (key to previous) else saved - key
            failedChecks[id] = false
            publish()
        }
    }

    /** The cached audio's SHA-256 and size when it is whole MPEG audio; null for anything else. */
    private fun check(id: String, uri: Uri, expected: Long): Pair<String, Long>? {
        val digest = MessageDigest.getInstance("SHA-256")
        val head = ByteArray(3)
        var total = 0L
        // No upstream: a byte the cache doesn't hold fails the read instead of fetching it.
        DataSourceInputStream(CacheDataSource(cache, null), DataSpec.Builder().setUri(uri).setKey(id).build()).use { input ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val count = input.read(buffer)
                if (count < 0) break
                var copied = 0
                while (total + copied < head.size && copied < count) {
                    head[(total + copied).toInt()] = buffer[copied]
                    copied++
                }
                digest.update(buffer, 0, count)
                total += count
            }
        }
        if (!DownloadPaths.isAudio(head, minOf(total, 3L).toInt()) || (expected > 0 && total != expected)) return null
        return digest.digest().joinToString("") { "%02x".format(Locale.ROOT, it) } to total
    }

    private fun recordingOf(download: Download): SurahRecording? =
        runCatching { Json.decodeFromString(SurahRecording.serializer(), String(download.request.data)) }.getOrNull()

    // State

    private fun publish() {
        val waits = manager.notMetRequirements != 0
        val transfers = known.values.mapNotNull { download ->
            val id = download.request.id
            val key = DownloadPaths.key(id) ?: return@mapNotNull null
            val phase = when {
                id in verifying -> DownloadPhase.VERIFYING
                id in failedChecks -> DownloadPhase.FAILED
                download.state == Download.STATE_COMPLETED || download.state == Download.STATE_REMOVING -> return@mapNotNull null
                download.state == Download.STATE_FAILED -> DownloadPhase.FAILED
                download.state == Download.STATE_STOPPED ->
                    when (download.stopReason) {
                        STOP_BLOCKED -> DownloadPhase.BLOCKED
                        STOP_WAITING -> DownloadPhase.WAITING_FOR_NETWORK
                        else -> DownloadPhase.PAUSED
                    }
                waits -> DownloadPhase.WAITING_FOR_NETWORK
                download.state == Download.STATE_DOWNLOADING -> DownloadPhase.DOWNLOADING
                else -> DownloadPhase.QUEUED
            }
            Transfer(key, recordingOf(download), DownloadState(phase, download.bytesDownloaded, download.contentLength.coerceAtLeast(0)))
        }
        _state.value = DownloadsState(
            isLoaded = loaded,
            saved = saved,
            transfers = transfers,
            isOffline = context.getSystemService(ConnectivityManager::class.java)?.activeNetwork == null,
        )
        if (poll?.isActive != true && transfers.any { it.state.phase == DownloadPhase.DOWNLOADING }) poll = scope.launch { poll() }
    }

    /** Media3 reports progress only when asked, so ask twice a second while something transfers. */
    private suspend fun poll() {
        while (true) {
            delay(500)
            val current = manager.currentDownloads
            for (download in current) known[download.request.id] = download
            val running = current.filter { it.state == Download.STATE_DOWNLOADING }
            // The newest transfer gives way first, and nothing saved is ever removed to make room.
            if (running.isNotEmpty() && !hasRoom(running)) block(running.last())
            publish()
            if (running.isEmpty()) return
        }
    }

    /** Whether what is transferring fits under the listener's limit and on the disk. */
    private fun hasRoom(running: List<Download>): Boolean {
        val owed = running.sumOf { (it.contentLength - it.bytesDownloaded).coerceAtLeast(0) }
        val limit = preferences.downloadLimitBytes.value
        // Everything the cache holds: saved surahs, partial ones and any still being checked.
        if (limit > 0 && cache.cacheSpace + owed > limit) return false
        return root.usableSpace >= owed + MARGIN
    }

    private fun requirements(): Requirements =
        Requirements(if (preferences.downloadsOnMobileData.value) Requirements.NETWORK else Requirements.NETWORK_UNMETERED)

    val onMobileData: StateFlow<Boolean> get() = preferences.downloadsOnMobileData

    /** Room left on the volume that holds the downloads. */
    val freeBytes: Long get() = root.usableSpace

    // Playback

    /** Reads a saved copy from the cache and everything else from the network. Never writes. */
    fun playbackDataSource(): DataSource.Factory = CacheDataSource.Factory()
        .setCache(cache)
        .setUpstreamDataSourceFactory(DefaultDataSource.Factory(context))
        .setCacheWriteDataSinkFactory(null)
        .setCacheKeyFactory { spec -> DownloadPaths.savedPath(spec.uri.scheme, spec.uri.path) ?: spec.key ?: spec.uri.toString() }

    /** The bytes behind a saved copy's [DownloadPaths.playbackUrl], from the cache alone. Null for a stream. */
    fun savedAudio(url: String): MediaDataSource? {
        val uri = url.toUri()
        val id = DownloadPaths.savedPath(uri.scheme, uri.path) ?: return null
        return object : MediaDataSource() {
            override fun getSize(): Long = ContentMetadata.getContentLength(cache.getContentMetadata(id))

            override fun readAt(position: Long, buffer: ByteArray, offset: Int, size: Int): Int {
                if (size == 0) return 0
                if (position >= getSize()) return -1
                val source = CacheDataSource(cache, null)
                return try {
                    source.open(DataSpec.Builder().setUri(uri).setKey(id).setPosition(position).build())
                    source.read(buffer, offset, size)
                } finally {
                    source.close()
                }
            }

            override fun close() = Unit
        }
    }

    companion object {
        const val MAX_PARALLEL = 2
        const val STOP_PAUSED = 1
        const val STOP_BLOCKED = 2
        /** Held while other transfers use mobile data that was allowed for them alone. */
        const val STOP_WAITING = 3
        /** Removed from the library while the player was still reading it. */
        const val STOP_REMOVED = 4
        /** Kept free on the disk beyond what transfers still expect. */
        const val MARGIN = 200L * 1024 * 1024
    }
}
