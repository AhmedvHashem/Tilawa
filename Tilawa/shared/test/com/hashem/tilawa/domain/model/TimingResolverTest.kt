package com.hashem.tilawa.domain.model

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class TimingResolverTest {
    private val timing = listOf(
        VerseTiming(1, 1_000, 2_000),
        VerseTiming(2, 3_000, 4_000),
        VerseTiming(1, 5_000, 6_000),
    )

    @Test
    fun `uses half-open bounds and leaves intro gaps and ending unlabeled`() {
        assertNull(verseNumberAt(999, timing))
        assertEquals(1, verseNumberAt(1_000, timing))
        assertNull(verseNumberAt(2_000, timing))
        assertNull(verseNumberAt(2_500, timing))
        assertEquals(2, verseNumberAt(3_000, timing))
        assertEquals(1, verseNumberAt(5_500, timing))
        assertNull(verseNumberAt(6_000, timing))
    }

    @Test
    fun `the recited verse lasts through gaps and the ending and is absent only in the intro`() {
        assertNull(recitedVerseNumberAt(0, timing))
        assertNull(recitedVerseNumberAt(999, timing))
        assertEquals(1, recitedVerseNumberAt(1_000, timing))
        assertEquals(1, recitedVerseNumberAt(2_500, timing))
        assertEquals(2, recitedVerseNumberAt(3_000, timing))
        assertEquals(2, recitedVerseNumberAt(4_999, timing))
        assertEquals(1, recitedVerseNumberAt(6_000, timing))
        assertEquals(1, recitedVerseNumberAt(Long.MAX_VALUE, timing))
        assertNull(recitedVerseNumberAt(0, emptyList()))
    }

    @Test
    fun `rejects partial overlapping and missing timing`() {
        assertNull(null.validatedTiming(2))
        assertNull(listOf(VerseTiming(1, 0, 1_000)).validatedTiming(2))
        assertNull(listOf(VerseTiming(1, 0, 2_000), VerseTiming(2, 1_000, 3_000)).validatedTiming(2))
    }
    @Test
    fun `unlabeled malformed or overlapping segments cannot create a false highlight`() {
        assertNull(verseNumberAt(50, listOf(VerseTiming(0, 0, 100))))
        assertNull(listOf(VerseTiming(0, 50, 150), VerseTiming(1, 100, 200)).validatedTiming(1))
        assertNull(listOf(VerseTiming(-1, 0, 100), VerseTiming(1, 100, 200)).validatedTiming(1))
        assertEquals(timing, timing.validatedTiming(2))
    }

    @Test
    fun `edition surah bitmasks cover boundaries 1 64 65 and 114`() {
        val edition = RecitationEdition(
            id = 1,
            reciterId = 1,
            riwayah = Riwayah(1, "Hafs"),
            style = "Murattal",
            serverBaseUrl = "https://example.com/",
            availableSurahs = setOf(1, 64, 65, 114),
            hasTiming = false,
        )
        assertEquals((1L shl 0) or (1L shl 63), edition.availableSurahsLow)
        assertEquals((1L shl 0) or (1L shl 49), edition.availableSurahsHigh)
    }

}
