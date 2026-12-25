package com.hashem.tilawa.library

import android.content.Context
import com.hashem.tilawa.R
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.domain.model.CollectionItem
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.SurahRecording
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext

interface CollectionsStore {
    fun collections(): List<RecitationCollection>
    fun createCollection(name: String, nowMs: Long): RecitationCollection?
    fun renameCollection(id: String, name: String, nowMs: Long): Boolean
    fun deleteCollection(id: String): Boolean
    fun moveCollection(id: String, toIndex: Int): Boolean
    fun addToCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean
    fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean
    fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long): Boolean
    fun addFavoriteReciter(provider: String, reciterId: Int, name: String, arabicName: String, nowMs: Long): Boolean
    fun removeFavoriteReciter(provider: String, reciterId: Int, nowMs: Long): Boolean
}

class QuranLibraryCollectionsStore(private val library: QuranLibrary) : CollectionsStore {
    override fun collections(): List<RecitationCollection> = library.collections()
    override fun createCollection(name: String, nowMs: Long): RecitationCollection? =
        library.createCollection(name, nowMs)

    override fun renameCollection(id: String, name: String, nowMs: Long): Boolean =
        library.renameCollection(id, name, nowMs)

    override fun deleteCollection(id: String): Boolean = library.deleteCollection(id)
    override fun moveCollection(id: String, toIndex: Int): Boolean = library.moveCollection(id, toIndex)
    override fun addToCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean =
        library.addToCollection(id, recording, nowMs)

    override fun removeFromCollection(id: String, recording: SurahRecording, nowMs: Long): Boolean =
        library.removeFromCollection(id, recording, nowMs)

    override fun moveCollectionItem(id: String, fromIndex: Int, toIndex: Int, nowMs: Long): Boolean =
        library.moveCollectionItem(id, fromIndex, toIndex, nowMs)

    override fun addFavoriteReciter(
        provider: String,
        reciterId: Int,
        name: String,
        arabicName: String,
        nowMs: Long,
    ): Boolean = library.addFavoriteReciter(provider, reciterId, name, arabicName, nowMs)

    override fun removeFavoriteReciter(provider: String, reciterId: Int, nowMs: Long): Boolean =
        library.removeFavoriteReciter(provider, reciterId, nowMs)
}

private data class TrackKey(
    val provider: String,
    val editionId: Int,
    val chapterId: Int,
) {
    constructor(recording: SurahRecording) : this(recording.provider, recording.editionId, recording.chapterId)
}

/**
 * Favorites and user collections, updated immediately in memory and serialized
 * through [LibraryWriteExecutor].
 */
class UserLibrary(
    private val store: CollectionsStore,
    private val writeExecutor: LibraryWriteExecutor,
    private val clockMs: () -> Long = System::currentTimeMillis,
    private val appScope: CoroutineScope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined),
) {
    constructor(
        library: QuranLibrary,
        writeExecutor: LibraryWriteExecutor,
        appScope: CoroutineScope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined),
    ) : this(QuranLibraryCollectionsStore(library), writeExecutor, appScope = appScope)

    private val lock = Any()
    private val _collections = MutableStateFlow<List<RecitationCollection>>(emptyList())
    val collections: StateFlow<List<RecitationCollection>> = _collections.asStateFlow()

    private var collectionsById: Map<String, RecitationCollection> = emptyMap()
    private var trackKeysByCollection: Map<String, Set<TrackKey>> = emptyMap()
    private var favoriteReciterKeys: Set<CatalogKey> = emptySet()

    init {
        val initial = writeExecutor.runSync { store.collections() }
        synchronized(lock) { applyCollectionsLocked(initial) }
    }

    private fun applyCollectionsLocked(raw: List<RecitationCollection>) {
        val fav = raw.firstOrNull { it.isFavorites }
            ?: RecitationCollection(RecitationCollection.FAVORITES_ID, "Favorites", emptyList(), 0L, emptyList())
        val updated = listOf(fav) + raw.filterNot { it.isFavorites }
        val byId = HashMap<String, RecitationCollection>(updated.size)
        val tracks = HashMap<String, Set<TrackKey>>(updated.size)
        for (collection in updated) {
            byId[collection.id] = collection
            tracks[collection.id] = collection.items.mapTo(HashSet()) { TrackKey(it.recording) }
        }
        collectionsById = byId
        trackKeysByCollection = tracks
        favoriteReciterKeys = updated.first().reciters.mapTo(HashSet()) { CatalogKey(it.provider, it.reciterId) }
        _collections.value = updated
    }

    private inline fun updateCollection(
        id: String,
        userOnly: Boolean = false,
        change: (RecitationCollection) -> RecitationCollection,
    ) {
        synchronized(lock) {
            if (userOnly && id == RecitationCollection.FAVORITES_ID) return
            val current = collectionsById[id] ?: return
            val updated = change(current)
            if (updated == current) return
            applyCollectionsLocked(_collections.value.map { if (it.id == id) updated else it })
        }
    }

    val favorites: RecitationCollection
        get() = _collections.value.first()

    val userCollections: List<RecitationCollection>
        get() = _collections.value.drop(1)

    fun collection(id: String): RecitationCollection? = synchronized(lock) { collectionsById[id] }

    fun contains(recording: SurahRecording, collectionId: String): Boolean = synchronized(lock) {
        trackKeysByCollection[collectionId]?.contains(TrackKey(recording)) == true
    }

    fun isFavorite(recording: SurahRecording): Boolean = contains(recording, RecitationCollection.FAVORITES_ID)

    fun toggleFavorite(recording: SurahRecording) {
        if (isFavorite(recording)) {
            remove(recording, RecitationCollection.FAVORITES_ID)
        } else {
            add(recording, RecitationCollection.FAVORITES_ID)
        }
    }

    fun isFavorite(reciter: Reciter): Boolean = synchronized(lock) {
        favoriteReciterKeys.contains(CatalogKey(reciter.provider, reciter.id))
    }

    fun toggleFavorite(reciter: Reciter) {
        val now = clockMs()
        if (isFavorite(reciter)) {
            updateCollection(RecitationCollection.FAVORITES_ID) { fav ->
                fav.copy(
                    updatedAtMs = now,
                    reciters = fav.reciters.filterNot { it.provider == reciter.provider && it.reciterId == reciter.id },
                )
            }
            writeExecutor.enqueue {
                store.removeFavoriteReciter(reciter.provider, reciter.id, now)
            }
        } else {
            updateCollection(RecitationCollection.FAVORITES_ID) { fav ->
                if (fav.reciters.any { it.provider == reciter.provider && it.reciterId == reciter.id }) fav
                else fav.copy(
                    updatedAtMs = now,
                    reciters = fav.reciters + FavoriteReciter(
                        reciterId = reciter.id,
                        name = reciter.name,
                        addedAtMs = now,
                        provider = reciter.provider,
                        arabicName = reciter.arabicName,
                    ),
                )
            }
            writeExecutor.enqueue {
                store.addFavoriteReciter(reciter.provider, reciter.id, reciter.name, reciter.arabicName, now)
            }
        }
    }

    fun removeFavoriteReciter(favorite: FavoriteReciter) {
        val now = clockMs()
        updateCollection(RecitationCollection.FAVORITES_ID) { fav ->
            fav.copy(
                updatedAtMs = now,
                reciters = fav.reciters.filterNot { it.provider == favorite.provider && it.reciterId == favorite.reciterId },
            )
        }
        writeExecutor.enqueue {
            store.removeFavoriteReciter(favorite.provider, favorite.reciterId, now)
        }
    }

    suspend fun create(named: String, addingRecording: SurahRecording? = null): RecitationCollection? {
        return appScope.async {
            val now = clockMs()
            val created = withContext(writeExecutor.dispatcher) {
                store.createCollection(named, now)
            } ?: return@async null
            synchronized(lock) {
                applyCollectionsLocked(_collections.value + created)
            }
            if (addingRecording != null) {
                add(addingRecording, created.id)
            }
            created
        }.await()
    }

    fun rename(id: String, toName: String) {
        val trimmed = toName.trim()
        if (trimmed.isEmpty() || id == RecitationCollection.FAVORITES_ID) return
        val now = clockMs()
        updateCollection(id, userOnly = true) {
            it.copy(name = trimmed, updatedAtMs = now)
        }
        writeExecutor.enqueue {
            store.renameCollection(id, toName, now)
        }
    }

    fun delete(id: String) {
        if (id == RecitationCollection.FAVORITES_ID) return
        synchronized(lock) {
            if (!collectionsById.containsKey(id)) return
            applyCollectionsLocked(_collections.value.filterNot { it.id == id })
        }
        writeExecutor.enqueue {
            store.deleteCollection(id)
        }
    }

    /** Moves a user collection to [toIndex] among user collections; Favorites stays first. */
    fun moveCollection(id: String, toIndex: Int) {
        if (id == RecitationCollection.FAVORITES_ID) return
        synchronized(lock) {
            val users = _collections.value.drop(1).toMutableList()
            val from = users.indexOfFirst { it.id == id }
            if (from < 0) return
            val target = toIndex.coerceIn(0, users.lastIndex)
            if (from == target) return
            val moved = users.removeAt(from)
            users.add(target, moved)
            applyCollectionsLocked(listOf(_collections.value.first()) + users)
        }
        writeExecutor.enqueue {
            store.moveCollection(id, toIndex)
        }
    }

    fun add(recording: SurahRecording, collectionId: String) {
        val now = clockMs()
        updateCollection(collectionId) { collection ->
            if (collection.items.any { it.recording.sameTrack(recording) }) collection
            else collection.copy(
                items = collection.items + CollectionItem(recording, now),
                updatedAtMs = now,
            )
        }
        writeExecutor.enqueue {
            store.addToCollection(collectionId, recording, now)
        }
    }

    fun remove(recording: SurahRecording, collectionId: String) {
        val now = clockMs()
        updateCollection(collectionId) { collection ->
            collection.copy(
                items = collection.items.filterNot { it.recording.sameTrack(recording) },
                updatedAtMs = now,
            )
        }
        writeExecutor.enqueue {
            store.removeFromCollection(collectionId, recording, now)
        }
    }

    fun moveItem(collectionId: String, fromIndex: Int, toIndex: Int) {
        val now = clockMs()
        updateCollection(collectionId) { collection ->
            if (fromIndex !in collection.items.indices) return@updateCollection collection
            val items = collection.items.toMutableList()
            val moved = items.removeAt(fromIndex)
            items.add(toIndex.coerceIn(0, items.size), moved)
            collection.copy(items = items, updatedAtMs = now)
        }
        writeExecutor.enqueue {
            store.moveCollectionItem(collectionId, fromIndex, toIndex, now)
        }
    }
}

fun RecitationCollection.displayTitle(context: Context): String =
    if (isFavorites) context.getString(R.string.home_favorites) else name
