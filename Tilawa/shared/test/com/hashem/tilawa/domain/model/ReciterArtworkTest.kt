package com.hashem.tilawa.domain.model

import kotlin.test.Test
import kotlin.test.assertEquals

class ReciterArtworkTest {
    @Test
    fun namesWorkForCatalogEntriesAndOlderFavorites() {
        assertEquals("عبد الباسط", Reciter(51, "Abdul Basit", "").artworkName)
        assertEquals("الحصري", FavoriteReciter(118, "Al-Husary", 0).artworkName)
        assertEquals("الغامدي", Reciter(118, "Other", "سعد الغامدي", "other").artworkName)
        assertEquals("آل الشيخ", Reciter(162, "Hussein Al-Sheikh", "حسين آل الشيخ").artworkName)
        assertEquals("الجليل", Reciter(20, "Khalid Al-Jalil", "خالد الجليل").artworkName)
        assertEquals("علي عبد الله", Reciter(0, "Ali", "علي عبد الله").artworkName)
        assertEquals("Saved name", FavoriteReciter(0, "Saved name", 0).artworkName)
    }
}
