package com.hashem.tilawa.domain.policy

import com.hashem.tilawa.domain.model.VerseTiming
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

class PlaybackPolicyTest {
    // An opening before āyah 1 and a gap between āyāt 2 and 3, as validated timing can have.
    private val timing = listOf(VerseTiming(1, 2_000, 5_000), VerseTiming(2, 5_000, 9_000), VerseTiming(3, 9_500, 12_000))

    @Test fun `previous goes back only within the first three seconds and never before the first surah`() {
        assertTrue(previousSurahGoesBack(0, 1))
        assertTrue(previousSurahGoesBack(3_000, 1))
        assertFalse(previousSurahGoesBack(3_001, 1))
        assertFalse(previousSurahGoesBack(0, 0))
    }

    @Test fun `a second or less or an unknown duration is not a session`() {
        assertFalse(recordsSession(1_000, 60_000))
        assertTrue(recordsSession(1_001, 60_000))
        assertFalse(recordsSession(5_000, 0))
        assertFalse(periodicSaveDue(10_000))
        assertTrue(periodicSaveDue(10_001))
    }

    @Test fun `next ayah starts the first ayah from the opening and stays in the surah after the last`() {
        assertEquals(2_000, nextAyahStartMs(0, timing))
        assertEquals(5_000, nextAyahStartMs(2_000, timing))
        assertEquals(9_500, nextAyahStartMs(9_200, timing))
        assertNull(nextAyahStartMs(9_500, timing))
        assertNull(nextAyahStartMs(0, emptyList()))
    }

    @Test fun `a seek that lands just before an ayah start counts as inside it`() {
        assertEquals(1, segmentIndexAt(4_960, timing))
        assertEquals(9_500, nextAyahStartMs(4_960, timing))
        assertEquals(2_000, previousAyahStartMs(4_960, timing))
    }

    @Test fun `previous ayah restarts the surah from the first ayah or the opening`() {
        assertEquals(0, previousAyahStartMs(0, timing))
        assertEquals(0, previousAyahStartMs(3_000, timing))
        assertEquals(2_000, previousAyahStartMs(6_000, timing))
        assertEquals(5_000, previousAyahStartMs(11_000, timing))
    }
}
