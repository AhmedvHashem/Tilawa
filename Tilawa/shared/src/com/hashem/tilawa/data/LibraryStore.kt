package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.Document
import com.hashem.tilawa.data.local.FileDocument
import com.hashem.tilawa.domain.model.CollectionItem
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.IMPORT_PROVIDER
import com.hashem.tilawa.domain.model.ImportedRecording
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.RecitationCollection.Companion.FAVORITES_ID
import com.hashem.tilawa.domain.model.SavedQueue
import com.hashem.tilawa.domain.model.SurahRecording
import kotlinx.serialization.json.Json
import kotlin.uuid.ExperimentalUuidApi
import kotlin.uuid.Uuid

/**
 * Listening history and collections, each one durable document rewritten on
 * every change. Times come from the caller so the rules stay pure.
 */
internal class LibraryStore(
    private val sessionsDocument: Document = FileDocument("sessions.json"),
    private val collectionsDocument: Document = FileDocument("collections.json"),
    private val queueDocument: Document = FileDocument("queue.json"),
    private val importsDocument: Document = FileDocument("imports.json"),
    /** Copies kept beside the documents, by name: those from before imports, and any that can't be read. */
    private val backup: (String) -> Document = { FileDocument("$it.json") },
) {
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    private var sessions: List<ListeningSession> =
        sessionsDocument.decode<List<ListeningSession>>("sessions").orEmpty().sortedByDescending { it.lastPlayedAtMs }

    private var collections: List<RecitationCollection> =
        collectionsDocument.decode<List<RecitationCollection>>("collections").orEmpty().withFavoritesFirst()

    private var queue: SavedQueue? = queueDocument.decode<SavedQueue>()

    private var imports: List<ImportedRecording> = importsDocument.decode<List<ImportedRecording>>("imports").orEmpty()

    // MARK: history

    fun sessions(): List<ListeningSession> = sessions

    /** Replaying a surah updates its one session instead of adding another. */
    fun recordSession(recording: SurahRecording, positionMs: Long, durationMs: Long, ayah: Int?, playedAtMs: Long) {
        if (durationMs <= 0) return
        val position = positionMs.coerceIn(0, durationMs)
        val previous = sessions.firstOrNull { it.recording.sameTrack(recording) }
        val sameRevision = previous != null && (
            previous.recording.revision.isNullOrBlank() ||
                recording.revision.isNullOrBlank() ||
                previous.recording.revision == recording.revision
            )
        // ponytail: "heard" is the furthest point reached; revisit when P0 defines it.
        val previousHeard = if (sameRevision) previous.heardFraction else 0.0
        val heard = maxOf(previousHeard, position.toDouble() / durationMs)
        val mergedRecording = if (recording.revision == null && previous?.recording?.revision != null) {
            recording.copy(revision = previous.recording.revision)
        } else {
            recording
        }
        val session = ListeningSession(mergedRecording, position, durationMs, ayah, heard.coerceIn(0.0, 1.0), playedAtMs)
        val remaining = sessions.filterNot { it.recording.sameTrack(recording) }
        sessions = if (remaining.isEmpty() || playedAtMs >= remaining.first().lastPlayedAtMs) {
            listOf(session) + remaining
        } else {
            (remaining + session).sortedByDescending { it.lastPlayedAtMs }
        }
        sessionsDocument.write(json.encodeToString(sessions))
    }

    fun removeSession(recording: SurahRecording) {
        val next = sessions.filterNot { it.recording.sameTrack(recording) }
        if (next.size == sessions.size) return
        sessions = next
        sessionsDocument.write(json.encodeToString(sessions))
    }

    fun removeSession(editionId: Int, chapterId: Int, provider: String = DEFAULT_PROVIDER) {
        val next = sessions.filterNot {
            it.recording.provider == provider && it.recording.editionId == editionId && it.recording.chapterId == chapterId
        }
        if (next.size == sessions.size) return
        sessions = next
        sessionsDocument.write(json.encodeToString(sessions))
    }

    /** Clearing history also forgets the saved queue, which would otherwise keep what was played. */
    fun clearHistory() {
        if (queue != null) saveQueue(emptyList(), 0)
        // The copies hold the same history.
        for (name in listOf(BEFORE_IMPORTS, UNREADABLE)) backup("sessions$name").let { if (it.read() != null) it.write("[]") }
        if (sessions.isEmpty()) return
        sessions = emptyList()
        sessionsDocument.write(json.encodeToString(sessions))
    }

    // MARK: queue

    /** An empty queue clears the saved one. */
    fun saveQueue(recordings: List<SurahRecording>, index: Int) {
        val updated = SavedQueue(recordings, index).takeIf { index in recordings.indices }
        if (updated == queue) return
        queue = updated
        queueDocument.write(updated?.let { json.encodeToString(it) } ?: "null")
    }

    /**
     * The saved queue at [recording], which a relaunch restores: at its saved place, or its
     * first place in the queue. Null when the queue doesn't hold it, so the caller falls back
     * to the surah's edition.
     */
    fun restoredQueue(recording: SurahRecording): SavedQueue? {
        val saved = queue ?: return null
        val at = saved.index.takeIf { saved.recordings.getOrNull(it)?.sameTrack(recording) == true }
            ?: saved.recordings.indexOfFirst { it.sameTrack(recording) }.takeIf { it >= 0 }
            ?: return null
        return saved.copy(index = at)
    }

    // MARK: imports

    /** Newest first. */
    fun imports(): List<ImportedRecording> = imports

    /**
     * Keeps a finished import. Before the first one, history and collections are copied aside: a build
     * from before imports reads an import's reference as a surah that has left the catalog.
     *
     * One that comes back keeps the names its entry has now. False when the entry couldn't be stored.
     */
    fun addImport(recording: ImportedRecording): Boolean {
        if (importsDocument.read() == null) {
            sessionsDocument.read()?.let { backup("sessions$BEFORE_IMPORTS").write(it) }
            collectionsDocument.read()?.let { backup("collections$BEFORE_IMPORTS").write(it) }
        }
        val current = imports.firstOrNull { it.id == recording.id }
        val kept = if (current == null) recording else recording.copy(title = current.title, reciter = current.reciter)
        val updated = listOf(kept) + imports.filterNot { it.id == recording.id }
        if (!importsDocument.write(json.encodeToString(updated))) return false
        imports = updated
        return true
    }

    /** Renames an import. A blank title keeps the old one; a blank reciter clears it. */
    fun updateImport(id: String, title: String, reciter: String?): Boolean {
        val current = imports.firstOrNull { it.id == id } ?: return false
        val updated = current.copy(
            title = title.trim().ifEmpty { current.title },
            reciter = reciter?.trim()?.takeIf { it.isNotEmpty() },
        )
        if (updated == current) return true
        imports = imports.map { if (it.id == id) updated else it }
        importsDocument.write(json.encodeToString(imports))
        return true
    }

    /**
     * Forgets an import and every place that holds it: its session, collections and the saved queue.
     * The entry goes last, so a quit in between leaves it listed to delete again.
     */
    fun removeImport(id: String): Boolean {
        if (imports.none { it.id == id }) return false
        val provider = IMPORT_PROVIDER + id
        if (sessions.any { it.recording.provider == provider }) {
            sessions = sessions.filterNot { it.recording.provider == provider }
            sessionsDocument.write(json.encodeToString(sessions))
        }
        if (collections.any { collection -> collection.items.any { it.recording.provider == provider } }) {
            save(collections.map { collection ->
                collection.copy(items = collection.items.filterNot { it.recording.provider == provider })
            })
        }
        queue?.let { saved ->
            val kept = saved.recordings.filterNot { it.provider == provider }
            if (kept.size != saved.recordings.size) {
                val before = saved.recordings.take(saved.index).count { it.provider == provider }
                saveQueue(kept, (saved.index - before).coerceIn(0, maxOf(kept.size - 1, 0)))
            }
        }
        imports = imports.filterNot { it.id == id }
        importsDocument.write(json.encodeToString(imports))
        return true
    }

    // MARK: collections

    fun collections(): List<RecitationCollection> = collections

    @OptIn(ExperimentalUuidApi::class)
    fun createCollection(name: String, nowMs: Long): RecitationCollection? {
        val trimmed = name.trim().takeIf { it.isNotEmpty() } ?: return null
        val created = RecitationCollection(Uuid.random().toString(), trimmed, emptyList(), nowMs)
        save(collections + created)
        return created
    }

    fun renameCollection(id: String, name: String, nowMs: Long): Boolean {
        val trimmed = name.trim().takeIf { it.isNotEmpty() } ?: return false
        return update(id, userOnly = true) { it.copy(name = trimmed, updatedAtMs = nowMs) }
    }

    fun deleteCollection(id: String): Boolean {
        if (id == FAVORITES_ID || collections.none { it.id == id }) return false
        save(collections.filterNot { it.id == id })
        return true
    }

    /** Moves a user collection to [toIndex] among the user collections; Favorites stays first. */
    fun moveCollection(id: String, toIndex: Int): Boolean {
        val users = collections.filterNot { it.isFavorites }.toMutableList()
        val from = users.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return false
        val moved = users.removeAt(from)
        users.add(toIndex.coerceIn(0, users.size), moved)
        save(listOf(favorites()) + users)
        return true
    }

    /** Adding a recording the collection already holds changes nothing. */
    fun addToCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean = update(id) { collection ->
        if (collection.items.any { it.recording.sameTrack(recording) }) collection
        else collection.copy(items = collection.items + CollectionItem(recording, nowMs), updatedAtMs = nowMs)
    }

    fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean = update(id) { collection ->
        collection.copy(
            items = collection.items.filterNot { it.recording.sameTrack(recording) },
            updatedAtMs = nowMs,
        )
    }

    fun removeFromCollection(
        id: String,
        editionId: Int,
        chapterId: Int,
        nowMs: Long,
        provider: String = DEFAULT_PROVIDER,
    ): Boolean = update(id) { collection ->
        collection.copy(
            items = collection.items.filterNot {
                it.recording.provider == provider && it.recording.editionId == editionId && it.recording.chapterId == chapterId
            },
            updatedAtMs = nowMs,
        )
    }

    fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long): Boolean = update(id) { collection ->
        if (fromIndex !in collection.items.indices) return@update collection
        val items = collection.items.toMutableList()
        val moved = items.removeAt(fromIndex)
        items.add(toIndex.coerceIn(0, items.size), moved)
        collection.copy(items = items, updatedAtMs = nowMs)
    }

    /** Adding a reciter Favorites already holds changes nothing. */
    fun addFavoriteReciter(
        reciterId: Int,
        name: String,
        nowMs: Long,
        provider: String = DEFAULT_PROVIDER,
        arabicName: String? = null,
    ): Boolean = update(FAVORITES_ID) { favorites ->
        if (favorites.reciters.any { it.provider == provider && it.reciterId == reciterId }) favorites
        else favorites.copy(
            reciters = favorites.reciters + FavoriteReciter(reciterId, name, nowMs, provider, arabicName),
            updatedAtMs = nowMs,
        )
    }

    fun removeFavoriteReciter(
        reciterId: Int,
        nowMs: Long,
        provider: String = DEFAULT_PROVIDER,
    ): Boolean = update(FAVORITES_ID) { favorites ->
        favorites.copy(
            reciters = favorites.reciters.filterNot { it.provider == provider && it.reciterId == reciterId },
            updatedAtMs = nowMs,
        )
    }

    private fun favorites() = collections.first { it.isFavorites }

    private fun update(
        id: String,
        userOnly: Boolean = false,
        change: (RecitationCollection) -> RecitationCollection,
    ): Boolean {
        if (userOnly && id == FAVORITES_ID) return false
        val current = collections.firstOrNull { it.id == id } ?: return false
        val updated = change(current)
        if (updated == current) return true
        save(collections.map { if (it.id == id) updated else it })
        return true
    }

    private fun save(updated: List<RecitationCollection>) {
        collections = updated.withFavoritesFirst()
        collectionsDocument.write(json.encodeToString(collections))
    }

    /** A named document that can't be read is copied aside, because the next change writes over it. */
    private inline fun <reified T> Document.decode(name: String? = null): T? {
        val text = read() ?: return null
        return runCatching { json.decodeFromString<T>(text) }
            .onFailure { if (name != null) backup(name + UNREADABLE).write(text) }
            .getOrNull()
    }

    private companion object {
        const val BEFORE_IMPORTS = ".before-imports"
        const val UNREADABLE = ".unreadable"
    }
}

/** Favorites always exists and always comes first. */
private fun List<RecitationCollection>.withFavoritesFirst(): List<RecitationCollection> {
    val favorites = firstOrNull { it.isFavorites }
        ?: RecitationCollection(FAVORITES_ID, "Favorites", emptyList(), 0)
    return listOf(favorites) + filterNot { it.isFavorites }
}
