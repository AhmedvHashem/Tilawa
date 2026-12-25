package com.hashem.tilawa.features.reciters

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.FakeCatalogSource
import com.hashem.tilawa.MainDispatcherRule
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.library.Catalog
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.runTest
import org.junit.Rule
import org.junit.Test

class RecitersViewModelTest {

    @get:Rule
    val mainDispatcherRule = MainDispatcherRule()

    @Test
    fun unfilteredListsEveryReciterWithoutFilteredEditions() = runTest {
        val basit = TestFixtures.basit
        val namesake = TestFixtures.namesake
        val husary = TestFixtures.husary
        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit, namesake, husary), null) },
                editionsProvider = {
                    EditionsResult(
                        editions = listOf(
                            TestFixtures.edition(53, reciter = basit),
                            TestFixtures.edition(51, reciter = namesake),
                            TestFixtures.edition(118, reciter = husary),
                        ),
                        failure = null,
                    )
                },
            )
        )
        catalog.load()

        val vm = RecitersViewModel(catalog)
        val state = vm.uiState.value as RecitersUiState.Content
        assertThat(state.reciters).containsExactly(basit, namesake, husary).inOrder()
        assertThat(state.isFiltering).isFalse()
        assertThat(vm.filteredEditionOf(basit)).isNull()
    }

    @Test
    fun combinedFiltersSelectExactEditionAndDistinguishSameIdAcrossProviders() = runTest {
        val basit = TestFixtures.basit
        val namesake = TestFixtures.namesake
        val husary = TestFixtures.husary
        val basitMurattal = TestFixtures.edition(53, reciter = basit, style = "Murattal", hasTiming = false)
        val basitMujawwad = TestFixtures.edition(51, reciter = basit, style = "Mujawwad", hasTiming = true)
        val namesakeMurattal = TestFixtures.edition(51, reciter = namesake, style = "Murattal", hasTiming = false)
        val husaryMuallim = TestFixtures.edition(119, reciter = husary, style = "Muʿallim", hasTiming = true)

        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit, namesake, husary), null) },
                editionsProvider = {
                    EditionsResult(
                        editions = listOf(basitMurattal, basitMujawwad, namesakeMurattal, husaryMuallim),
                        failure = null,
                    )
                },
            )
        )
        catalog.load()

        val vm = RecitersViewModel(catalog)
        vm.selectStyle("Mujawwad")
        vm.toggleSyncOnly()

        val state = vm.uiState.value as RecitersUiState.Content
        assertThat(state.reciters).containsExactly(basit)
        assertThat(vm.filteredEditionOf(basit)?.id).isEqualTo(51)
        assertThat(vm.filteredEditionOf(namesake)).isNull()

        // Search narrows results while keeping the exact filtered edition
        vm.setQuery("عبدالباسط")
        val arabicMatched = vm.uiState.value as RecitersUiState.Content
        assertThat(arabicMatched.reciters).containsExactly(basit)
        assertThat(vm.filteredEditionOf(basit)?.id).isEqualTo(51)

        vm.setQuery("husary")
        assertThat(vm.uiState.value).isInstanceOf(RecitersUiState.NoResults::class.java)

        vm.clearAll()
        val restored = vm.uiState.value as RecitersUiState.Content
        assertThat(restored.reciters).containsExactly(basit, namesake, husary).inOrder()
    }

    @Test
    fun emptyFilteredEditionRemainsAddressableWithZeroSurahs() = runTest {
        val basit = TestFixtures.basit
        val defaultMurattal = TestFixtures.edition(53, reciter = basit, style = "Murattal")
        val emptyMujawwad = TestFixtures.edition(51, reciter = basit, style = "Mujawwad", surahs = emptySet())
        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit), null) },
                editionsProvider = { EditionsResult(listOf(defaultMurattal, emptyMujawwad), null) },
            )
        )
        catalog.load()

        val vm = RecitersViewModel(catalog)
        vm.selectStyle("Mujawwad")

        val resolved = vm.filteredEditionOf(basit)
        assertThat(resolved?.id).isEqualTo(51)
        assertThat(resolved?.availableSurahCount).isEqualTo(0)
    }

    @Test
    fun errorThenRetryRecoversIntoLoadedContent() = runTest {
        var shouldFail = true
        val basit = TestFixtures.basit
        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = {
                    if (shouldFail) {
                        RecitersResult(emptyList(), QuranFailure(QuranErrorCode.NETWORK, true, "Offline"))
                    } else {
                        RecitersResult(listOf(basit), null)
                    }
                },
                editionsProvider = {
                    EditionsResult(listOf(TestFixtures.edition(53, reciter = basit)), null)
                },
            )
        )

        val vm = RecitersViewModel(catalog)
        catalog.load()
        assertThat(vm.uiState.value).isInstanceOf(RecitersUiState.Error::class.java)

        shouldFail = false
        catalog.load(forceRetry = true)
        val content = vm.uiState.value as RecitersUiState.Content
        assertThat(content.reciters).containsExactly(basit)
    }

    @Test
    fun emptyCatalogShowsEmptyStateAndSupersededRetryIgnoresStaleResponse() = runTest {
        val emptyCatalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(emptyList(), null) },
                editionsProvider = { EditionsResult(emptyList(), null) },
            )
        )
        val emptyVm = RecitersViewModel(emptyCatalog)
        emptyCatalog.load()
        assertThat(emptyVm.uiState.value).isEqualTo(RecitersUiState.Empty)

        // Superseded slow load cancelled before retry must not overwrite newer result
        val firstStarted = kotlinx.coroutines.CompletableDeferred<Unit>()
        val firstGate = kotlinx.coroutines.CompletableDeferred<RecitersResult>()
        var calls = 0
        val basit = TestFixtures.basit
        val husary = TestFixtures.husary
        val catalog = Catalog(
            source = FakeCatalogSource(
                recitersProvider = {
                    calls += 1
                    if (calls == 1) {
                        firstStarted.complete(Unit)
                        firstGate.await()
                    } else {
                        RecitersResult(listOf(husary), null)
                    }
                },
                editionsProvider = {
                    EditionsResult(
                        listOf(TestFixtures.edition(53, reciter = basit), TestFixtures.edition(118, reciter = husary)),
                        null,
                    )
                },
            ),
            workDispatcher = kotlinx.coroutines.Dispatchers.Default,
        )
        val vm = RecitersViewModel(catalog)
        val firstJob = launch(kotlinx.coroutines.Dispatchers.Default) { catalog.load() }
        firstStarted.await()
        firstJob.cancel()
        firstJob.join()
        catalog.load(forceRetry = true)
        firstGate.complete(RecitersResult(listOf(basit), null))

        val content = vm.uiState.value as RecitersUiState.Content
        assertThat(content.reciters).containsExactly(husary)
    }

    @Test
    fun catalogLoadSurvivesActivityRecreationCancellationWithoutStrandingIdle() = runTest {
        val gate = kotlinx.coroutines.CompletableDeferred<RecitersResult>()
        val started = kotlinx.coroutines.CompletableDeferred<Unit>()
        val basit = TestFixtures.basit
        val appScope = kotlinx.coroutines.CoroutineScope(
            kotlinx.coroutines.SupervisorJob() + kotlinx.coroutines.Dispatchers.Default
        )
        val catalog = Catalog(
            source = FakeCatalogSource(
                recitersProvider = {
                    started.complete(Unit)
                    gate.await()
                },
                editionsProvider = {
                    EditionsResult(listOf(TestFixtures.edition(53, reciter = basit)), null)
                },
            ),
            workDispatcher = kotlinx.coroutines.Dispatchers.Default,
            appScope = appScope,
        )

        // First Activity composition starts load(), then gets cancelled mid-request (recreation)
        val activity1Job = launch(kotlinx.coroutines.Dispatchers.Default) { catalog.load() }
        started.await()
        // Second Activity composition calls load() while first is unwinding cancellation
        val activity2Job = launch(kotlinx.coroutines.Dispatchers.Default) { catalog.load() }
        activity1Job.cancel()
        activity1Job.join()

        gate.complete(RecitersResult(listOf(basit), null))
        activity2Job.join()

        assertThat(catalog.state.value.isLoaded).isTrue()
        assertThat(catalog.state.value.chapters).isNotEmpty()
        assertThat(catalog.state.value.reciters).containsExactly(basit)
    }
}
