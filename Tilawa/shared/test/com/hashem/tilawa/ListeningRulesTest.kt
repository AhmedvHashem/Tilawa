package com.hashem.tilawa.api

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class ListeningRulesTest {
    private val rules = ListeningRules()

    @Test fun bilingualSearch() {
        assertTrue(rules.matches("Ḥafṣ ʿan ʿĀṣim", " HAFS AN ASIM "))
        assertTrue(rules.matches("الْإِخْلَاص", "الاخلاص"))
        assertTrue(rules.matches("Muʿallim", "Mu'allim"))
        assertEquals("114", rules.searchKey("١۱４"))
        assertEquals("hafs", rules.searchKey("Ḥafṣ"))
        assertTrue(rules.matches("عبدالباسط عبدالصمد", "عبد الباسط"))
        assertTrue(rules.matches("عَبْد الصَّمَد", "عبدالصمد"))
        assertEquals("محمد علي", rules.searchKey("محمد علي"))
        assertFalse(rules.matches("Murattal", "Mujawwad"))
    }

    @Test fun combinedFilters() {
        assertTrue(rules.matchesEdition("1", "Murattal", false, null, null, false))
        assertFalse(rules.matchesEdition("1", "Murattal", true, "1", "Mujawwad", true))
        assertFalse(rules.matchesEdition("1", "Mujawwad", false, "1", "Mujawwad", true))
        assertTrue(rules.matchesEdition("1", "Mujawwad", true, "1", "Mujawwad", true))
    }

    @Test fun shufflePreservesEverySlot() {
        for (size in listOf(0, 1, 2, 114)) {
            val order = rules.shuffleOrder(size, 42)
            assertEquals((0 until size).toList(), order.sorted())
            assertEquals(order, rules.shuffleOrder(size, 42))
        }
    }
}
