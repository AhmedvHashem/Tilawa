package com.hashem.tilawa.features.history

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.FakeCatalogSource
import com.hashem.tilawa.ImmediateWriteExecutor
import com.hashem.tilawa.InMemoryHistoryStore
import com.hashem.tilawa.MainDispatcherRule
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import kotlinx.coroutines.test.runTest
import org.junit.Rule
import org.junit.Test

class HistoryViewModelTest {

    @get:Rule
    val mainDispatcherRule = MainDispatcherRule()

    @Test
    fun historyIncludesNewestSessionAndSearchesAllSessions() = runTest {
        val basit = TestFixtures.basit
        val husary = TestFixtures.husary
        val basitEd = TestFixtures.edition(53, reciter = basit)
        val husaryEd = TestFixtures.edition(118, reciter = husary)
        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit, husary), null) },
                editionsProvider = { EditionsResult(listOf(basitEd, husaryEd), null) },
                chaptersProvider = { listOf(1, 2, 3).map { TestFixtures.chapter(it) } },
            )
        )
        catalog.load()

        val history = ListeningHistory(InMemoryHistoryStore(), ImmediateWriteExecutor())
        val vm = HistoryViewModel(history, catalog)

        val rec1 = TestFixtures.queueItem(1, reciter = basit, edition = basitEd).recording
        val rec2 = TestFixtures.queueItem(2, reciter = basit, edition = basitEd).recording
        val rec3 = TestFixtures.queueItem(3, reciter = husary, edition = husaryEd).recording

        val sessions = listOf(
            ListeningSession(rec1, positionMs = 15_000L, durationMs = 60_000L, ayah = 2, heardFraction = 0.25, lastPlayedAtMs = 300L),
            ListeningSession(rec2, positionMs = 20_000L, durationMs = 120_000L, ayah = 10, heardFraction = 0.16, lastPlayedAtMs = 200L),
            ListeningSession(rec3, positionMs = 10_000L, durationMs = 90_000L, ayah = null, heardFraction = 0.11, lastPlayedAtMs = 100L),
        )

        assertThat(vm.filterSessions(sessions, "")).containsExactlyElementsIn(sessions).inOrder()
        assertThat(vm.filterSessions(sessions, "الفاتحة")).containsExactly(sessions.first())
        assertThat(vm.filterSessions(sessions, "husary")).containsExactly(sessions.last())
        assertThat(vm.filterSessions(sessions, "zzzzz")).isEmpty()

        // Toggling search off clears query
        vm.toggleSearch()
        vm.setQuery("baqarah")
        assertThat(vm.search.value.isSearchVisible).isTrue()
        assertThat(vm.search.value.query).isEqualTo("baqarah")
        vm.toggleSearch()
        assertThat(vm.search.value.isSearchVisible).isFalse()
        assertThat(vm.search.value.query).isEmpty()
    }
}
