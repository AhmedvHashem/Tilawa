package com.hashem.tilawa.library

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.ImmediateWriteExecutor
import com.hashem.tilawa.InMemoryCollectionsStore
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.features.collections.moveDisplayIndex
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.runTest
import org.junit.Test

class UserLibraryTest {

    @Test
    fun favoritesIsImmutableAndAlwaysStaysFirst() = runTest {
        val store = InMemoryCollectionsStore()
        var now = 1_000L
        val library = UserLibrary(store, ImmediateWriteExecutor(), clockMs = { now++ })

        library.rename(RecitationCollection.FAVORITES_ID, "Renamed")
        library.delete(RecitationCollection.FAVORITES_ID)
        library.moveCollection(RecitationCollection.FAVORITES_ID, 2)

        assertThat(library.favorites.id).isEqualTo(RecitationCollection.FAVORITES_ID)
        assertThat(library.favorites.name).isEqualTo("Favorites")
        assertThat(library.collections.value.first().isFavorites).isTrue()
    }

    @Test
    fun collectionCrudAndMoveCollectionKeepFavoritesFirst() = runTest {
        val store = InMemoryCollectionsStore()
        var now = 1_000L
        val library = UserLibrary(store, ImmediateWriteExecutor(), clockMs = { now++ })

        val a = library.create("Morning")!!
        val b = library.create("Evening")!!
        val c = library.create("Night")!!
        assertThat(library.create("   ")).isNull()
        assertThat(library.userCollections.map { it.name }).containsExactly("Morning", "Evening", "Night").inOrder()

        library.rename(b.id, "   ")
        assertThat(library.collection(b.id)?.name).isEqualTo("Evening")
        library.rename(b.id, "  Dusk  ")
        assertThat(library.collection(b.id)?.name).isEqualTo("Dusk")

        val rec1 = TestFixtures.queueItem(1).recording
        library.add(rec1, a.id)
        library.add(rec1, a.id) // duplicate ignored
        assertThat(library.collection(a.id)?.items).hasSize(1)
        assertThat(library.contains(rec1, a.id)).isTrue()

        // Move Night (index 2) to index 0 among user collections
        library.moveCollection(c.id, 0)
        assertThat(library.collections.value.first().isFavorites).isTrue()
        assertThat(library.userCollections.map { it.name }).containsExactly("Night", "Morning", "Dusk").inOrder()
        assertThat(store.collections().drop(1).map { it.name }).containsExactly("Night", "Morning", "Dusk").inOrder()

        // Move Morning (index 1) down to index 2
        library.moveCollection(a.id, 2)
        assertThat(library.userCollections.map { it.name }).containsExactly("Night", "Dusk", "Morning").inOrder()

        library.remove(rec1, a.id)
        assertThat(library.contains(rec1, a.id)).isFalse()

        library.delete(b.id)
        assertThat(library.userCollections.map { it.name }).containsExactly("Night", "Morning").inOrder()
    }

    @Test
    fun moveDisplayIndexReversesOrderForFavoritesAndPreservesOrderForUserCollections() = runTest {
        val store = InMemoryCollectionsStore()
        var now = 1_000L
        val library = UserLibrary(store, ImmediateWriteExecutor(), clockMs = { now++ })

        val rec1 = TestFixtures.queueItem(1).recording
        val rec2 = TestFixtures.queueItem(2).recording
        val rec3 = TestFixtures.queueItem(3).recording

        // Favorites stores [1, 2, 3] oldest->newest, displays [3, 2, 1] newest->oldest
        library.add(rec1, RecitationCollection.FAVORITES_ID)
        library.add(rec2, RecitationCollection.FAVORITES_ID)
        library.add(rec3, RecitationCollection.FAVORITES_ID)

        // Move top displayed item (display 0 = chapter 3) down to display 1 -> displayed becomes [2, 3, 1], stored [1, 3, 2]
        moveDisplayIndex(library.favorites, fromDisplay = 0, toDisplay = 1, userLibrary = library)
        assertThat(library.favorites.items.reversed().map { it.recording.chapterId })
            .containsExactly(2, 3, 1)
            .inOrder()
        assertThat(library.favorites.items.map { it.recording.chapterId })
            .containsExactly(1, 3, 2)
            .inOrder()

        // User collection displays stored order [1, 2, 3]; moving display 0 -> 2 gives [2, 3, 1]
        val custom = library.create("Custom")!!
        library.add(rec1, custom.id)
        library.add(rec2, custom.id)
        library.add(rec3, custom.id)
        moveDisplayIndex(library.collection(custom.id)!!, fromDisplay = 0, toDisplay = 2, userLibrary = library)
        assertThat(library.collection(custom.id)!!.items.map { it.recording.chapterId })
            .containsExactly(2, 3, 1)
            .inOrder()
    }

    @Test
    fun favoriteReciterAddRemoveSupportsLiveAndDepartedReciters() = runTest {
        val store = InMemoryCollectionsStore()
        var now = 1_000L
        // Seed a departed reciter that is no longer in the catalog
        val departed = FavoriteReciter(
            reciterId = 999,
            name = "Departed Reciter",
            addedAtMs = 500L,
            provider = "legacy.provider",
            arabicName = "قارئ سابق",
        )
        store.addFavoriteReciter(departed.provider, departed.reciterId, departed.name, departed.arabicName!!, 500L)

        val library = UserLibrary(store, ImmediateWriteExecutor(), clockMs = { now++ })
        assertThat(library.favorites.reciters.map { it.reciterId }).containsExactly(999)

        library.toggleFavorite(TestFixtures.basit)
        assertThat(library.isFavorite(TestFixtures.basit)).isTrue()
        assertThat(library.favorites.reciters.map { it.reciterId }).containsExactly(999, TestFixtures.basit.id).inOrder()

        // Removing the departed reciter works without needing a live Reciter object from Catalog
        library.removeFavoriteReciter(departed)
        assertThat(library.favorites.reciters.map { it.reciterId }).containsExactly(TestFixtures.basit.id)

        // Toggling live reciter off removes it
        library.toggleFavorite(TestFixtures.basit)
        assertThat(library.isFavorite(TestFixtures.basit)).isFalse()
        assertThat(library.favorites.reciters).isEmpty()
    }

    @Test
    fun createCollectionCompletesSnapshotAndAddEvenIfCallerScopeCancels() = runTest {
        val gate = java.util.concurrent.CountDownLatch(1)
        val started = java.util.concurrent.CountDownLatch(1)
        val innerStore = InMemoryCollectionsStore()
        val blockingStore = object : CollectionsStore by innerStore {
            override fun createCollection(name: String, nowMs: Long): RecitationCollection? {
                started.countDown()
                gate.await(5, java.util.concurrent.TimeUnit.SECONDS)
                return innerStore.createCollection(name, nowMs)
            }
        }
        val appScope = kotlinx.coroutines.CoroutineScope(
            kotlinx.coroutines.SupervisorJob() + kotlinx.coroutines.Dispatchers.Default
        )
        val executor = object : LibraryWriteExecutor {
            override val dispatcher = kotlinx.coroutines.Dispatchers.IO
            override fun enqueue(block: () -> Unit) = block()
            override fun <T> runSync(block: () -> T): T = block()
            override fun flush() {}
        }
        val library = UserLibrary(blockingStore, executor, clockMs = { 1_000L }, appScope = appScope)
        val rec1 = TestFixtures.queueItem(1).recording

        val uiJob = kotlinx.coroutines.CoroutineScope(kotlinx.coroutines.Dispatchers.Default).launch {
            library.create("Survived Cancel", addingRecording = rec1)
        }
        assertThat(started.await(5, java.util.concurrent.TimeUnit.SECONDS)).isTrue()
        // Cancel the UI caller coroutine mid-write (simulating activity recreation)
        uiJob.cancel()
        gate.countDown()

        // App-scoped mutation must still finish updating in-memory snapshot and adding the recording
        val deadline = System.currentTimeMillis() + 5_000L
        while (library.userCollections.none { it.name == "Survived Cancel" } && System.currentTimeMillis() < deadline) {
            Thread.sleep(15L)
        }
        val created = library.userCollections.firstOrNull { it.name == "Survived Cancel" }
        assertThat(created).isNotNull()
        assertThat(library.contains(rec1, created!!.id)).isTrue()
    }
}
