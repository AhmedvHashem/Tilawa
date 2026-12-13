package com.hashem.tilawa.api

import kotlin.random.Random

/** Stateless rules for native lists. Keys never replace the original display strings. */
class ListeningRules {
    fun searchKey(value: String): String = buildString(value.length) {
        for (raw in value.trim()) {
            val c = if (raw in '！'..'～') raw - 0xfee0 else raw
            if (c.category == CharCategory.NON_SPACING_MARK ||
                c.category == CharCategory.COMBINING_SPACING_MARK ||
                c.category == CharCategory.ENCLOSING_MARK) continue
            append(when (val lower = c.lowercaseChar()) {
                'ـ', 'ʿ', 'ʾ', '’', '‘', '\'', 'ʼ', 'ʻ', 'ˈ' -> continue
                'أ', 'إ', 'آ', 'ٱ' -> 'ا'
                'ؤ' -> 'و'
                'ئ', 'ى', 'ی' -> 'ي'
                'ک' -> 'ك'
                in '٠'..'٩' -> '0' + (c - '٠')
                in '۰'..'۹' -> '0' + (c - '۰')
                'á','à','â','ä','ã','å','ā','ă','ạ','ǎ' -> 'a'
                'ç','č','ć' -> 'c'
                'ḍ','ḏ','ď' -> 'd'
                'é','è','ê','ë','ē','ě' -> 'e'
                'ġ','ğ','ǧ' -> 'g'
                'ḥ','ḩ','ḫ' -> 'h'
                'í','ì','î','ï','ī','ı' -> 'i'
                'ḳ' -> 'k'
                'ḷ' -> 'l'
                'ñ','ń' -> 'n'
                'ó','ò','ô','ö','õ','ō' -> 'o'
                'ṛ','ř' -> 'r'
                'ṣ','š','ş','ś' -> 's'
                'ṭ','ṯ','ţ' -> 't'
                'ú','ù','û','ü','ū' -> 'u'
                'ý','ÿ' -> 'y'
                'ẓ','ž','ż' -> 'z'
                else -> lower
            })
        }
    }

    fun matches(value: String, query: String): Boolean = searchKey(value).contains(searchKey(query))

    /** Apply to each edition in preferred order. All active filters must match the same edition. */
    fun matchesEdition(riwayah: String, style: String, timed: Boolean,
                       selectedRiwayah: String?, selectedStyle: String?, syncOnly: Boolean): Boolean =
        (selectedRiwayah == null || selectedRiwayah == riwayah) &&
            (selectedStyle == null || selectedStyle == style) && (!syncOnly || timed)

    /** Shuffle playable queue slots once, including duplicate tracks, without mutating the source. */
    fun shuffleOrder(size: Int, seed: Int): List<Int> = (0 until size).shuffled(Random(seed))
}
