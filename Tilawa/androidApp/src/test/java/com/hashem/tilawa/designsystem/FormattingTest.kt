package com.hashem.tilawa.designsystem

import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.FakeCatalogSource
import com.hashem.tilawa.TestFixtures
import com.hashem.tilawa.components.ContinueState
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.library.Catalog
import kotlinx.coroutines.test.runTest
import org.junit.Test

class FormattingTest {

    @Test
    fun clockAndRemainingTimeFormatEnglishAndArabicIndic() {
        assertThat(formatClockTime(-1L, isArabic = false)).isEqualTo("--:--")
        assertThat(formatClockTime(22_000L, isArabic = false)).isEqualTo("0:22")
        assertThat(formatClockTime(3_725_000L, isArabic = false)).isEqualTo("1:02:05")
        assertThat(formatClockTime(22_000L, isArabic = true)).isEqualTo("٠:٢٢")
        assertThat(formatRemainingTime(10_000L, 70_000L, isArabic = false)).isEqualTo("\u22121:00")
        assertThat(formatRemainingTime(10_000L, 70_000L, isArabic = true)).isEqualTo("\u2212١:٠٠")
    }

    @Test
    fun shortRiwayahHandlesEnglishAndArabicSeparators() {
        assertThat(shortRiwayahName("Ḥafṣ ʿan ʿĀṣim")).isEqualTo("Ḥafṣ")
        assertThat(shortRiwayahName("Hafs A'n Assem")).isEqualTo("Hafs")
        assertThat(shortRiwayahName("حفص عن عاصم")).isEqualTo("حفص")
    }

    @Test
    fun continueStateExcludesCompletedOrRevisionMismatchedSessions() = runTest {
        val basit = TestFixtures.basit
        val edition = TestFixtures.edition(53, reciter = basit, revision = "rev-2")
        val catalog = Catalog(
            FakeCatalogSource(
                recitersProvider = { RecitersResult(listOf(basit), null) },
                editionsProvider = { EditionsResult(listOf(edition), null) },
                chaptersProvider = { listOf(1, 2, 3).map { TestFixtures.chapter(it) } },
            )
        )
        catalog.load()

        val rec1 = TestFixtures.queueItem(1, reciter = basit, edition = edition).recording
        val rec2 = TestFixtures.queueItem(2, reciter = basit, edition = edition).recording
        val rec3 = TestFixtures.queueItem(3, reciter = basit, edition = edition).recording

        val completed = ListeningSession(rec1, 59_500L, 60_000L, null, 0.99, 300L)
        val staleRevision = ListeningSession(rec2.copy(revision = "rev-1"), 20_000L, 60_000L, null, 0.33, 200L)
        val resumable = ListeningSession(rec3, 25_000L, 60_000L, null, 0.41, 100L)

        val resolved = ContinueState.resolve(listOf(completed, staleRevision, resumable), current = null, catalog = catalog)
        assertThat(resolved.resumable).isEqualTo(resumable)
        assertThat(resolved.continuing).isEqualTo(rec3)
        assertThat(resolved.earlier).containsExactly(completed, staleRevision).inOrder()
    }
}
