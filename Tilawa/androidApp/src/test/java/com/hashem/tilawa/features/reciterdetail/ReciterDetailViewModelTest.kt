package com.hashem.tilawa.features.reciterdetail

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.FakeCatalogSource
import com.hashem.tilawa.MainDispatcherRule
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import kotlinx.coroutines.test.runTest
import org.junit.Rule
import org.junit.Test

class ReciterDetailViewModelTest {

    @get:Rule
    val mainDispatcherRule = MainDispatcherRule()

    @Test
    fun missingExplicitSelectionNeverFallsBackToDefaultOrOtherProvider() {
        val basit = TestFixtures.basit
        val murattal = TestFixtures.edition(53, reciter = basit, style = "Murattal")
        val mujawwad = TestFixtures.edition(51, reciter = basit, style = "Mujawwad")
        val editions = listOf(murattal, mujawwad)

        assertThat(ReciterDetailViewModel.selectedEdition(editions, null)?.id).isEqualTo(53)
        assertThat(ReciterDetailViewModel.selectedEdition(editions, CatalogKey(basit.provider, 51))?.id).isEqualTo(51)
        assertThat(ReciterDetailViewModel.selectedEdition(listOf(murattal), CatalogKey(basit.provider, 51))).isNull()
        assertThat(ReciterDetailViewModel.selectedEdition(editions, CatalogKey(TestFixtures.namesake.provider, 51))).isNull()
    }

    @Test
    fun duplicateStyleNamesAreNumberedAndRiwayahTabsSplitTitleAndReader() {
        val basit = TestFixtures.basit
        val e1 = TestFixtures.edition(53, reciter = basit, riwayah = TestFixtures.hafs, style = "Murattal")
        val e2 = TestFixtures.edition(54, reciter = basit, riwayah = TestFixtures.hafs, style = "Murattal")
        val e3 = TestFixtures.edition(55, reciter = basit, riwayah = TestFixtures.warsh, style = "Murattal")

        val tabs = ReciterDetailViewModel.buildTabs(listOf(e1, e2, e3), isArabic = false)
        assertThat(tabs).hasSize(2)
        assertThat(tabs[0].title).isEqualTo("Ḥafṣ")
        assertThat(tabs[0].subtitle).isEqualTo("ʿan ʿĀṣim")
        assertThat(tabs[1].title).isEqualTo("Warsh")
        assertThat(tabs[1].subtitle).isEqualTo("ʿan Nāfiʿ")

        val chipsEn = ReciterDetailViewModel.numberedChipNames(tabs[0].editions, isArabic = false)
        assertThat(chipsEn).containsExactly("Murattal", "Murattal 2").inOrder()

        val chipsAr = ReciterDetailViewModel.numberedChipNames(tabs[0].editions, isArabic = true)
        assertThat(chipsAr).containsExactly("مرتل", "مرتل ٢").inOrder()
    }

    @Test
    fun surahSearchMatchesEnglishArabicAndNumberAndEmptyEditionDisablesStart() = runTest {
        val basit = TestFixtures.basit
        val playable = TestFixtures.edition(53, reciter = basit, surahs = setOf(1, 2, 3))
        val empty = TestFixtures.edition(51, reciter = basit, style = "Mujawwad", surahs = emptySet())

        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit), null) },
                editionsProvider = { EditionsResult(listOf(playable, empty), null) },
                chaptersProvider = { listOf(1, 2, 3).map { TestFixtures.chapter(it) } },
            )
        )
        catalog.load()

        val vm = ReciterDetailViewModel(basit.provider, basit.id, catalog)
        vm.setSurahQuery("2")
        val byNumber = vm.buildSnapshot(catalog.state.value, vm.inputs.value, isArabic = false)
        assertThat(byNumber.shownIndices.map { byNumber.fullQueue[it].chapter.id }).containsExactly(2)

        vm.setSurahQuery("البقرة")
        val byArabic = vm.buildSnapshot(catalog.state.value, vm.inputs.value, isArabic = false)
        assertThat(byArabic.shownIndices.map { byArabic.fullQueue[it].chapter.id }).containsExactly(2)

        vm.selectEdition(empty)
        vm.setSurahQuery("")
        val emptySnap = vm.buildSnapshot(catalog.state.value, vm.inputs.value, isArabic = false)
        assertThat(emptySnap.fullQueue).isEmpty()
    }
}
