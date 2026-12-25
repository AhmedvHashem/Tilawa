package com.hashem.tilawa.data.local

import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.ContentManifest
import com.hashem.tilawa.domain.model.Verse
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/**
 * Provides Quran text and chapter metadata locally without requiring any network calls.
 * Backed by the King Fahd Complex Hafs text and chapter metadata. Draw the text only with the Complex's
 * Uthmanic Hafs font from the same package, and never alter either.
 */
internal class LocalQuranTextSource(
    private val chaptersList: List<Chapter> = QuranTextData.chapters,
    private val versesProvider: (Int) -> List<Verse> = { QuranTextData.versesForChapter(it) },
    val manifest: ContentManifest = CONTENT_MANIFEST,
) {
    fun chapters(): List<Chapter> = chaptersList

    fun verses(chapterId: Int): List<Verse> = versesProvider(chapterId)

    companion object {
        val CONTENT_MANIFEST = ContentManifest(
            textEditionId = "kfgqpc-hafs-v2.0",
            displayName = "King Fahd Complex Uthmanic Hafs text, version 2.0",
            source = "King Fahd Glorious Quran Printing Complex, UthmanicHafs_v2-0.zip (hafsData_v2-0.json, " +
                "SHA-256 d2960b3217962e7e4252abdcece67bea3d6b48271e4cd3af45bbbb2dd5c872ca), downloaded on " +
                "2026-12-25 from the quran-ws/kfgqpc-resources mirror; the package checksums match the Complex's developer page",
            revision = "UthmanicHafs 2.0, update 13.0, package dated 2023-09-19",
            checksumSha256 = "738176b33262de2eea7676515b043b2d343380eba2d62c64f73074da1b279696",
            license = "Free of cost to use, copy and distribute unmodified, under the licence embedded in the " +
                "Complex's font; the package carries no separate terms for the text",
            notices = "Text and font are the property of the King Fahd Glorious Quran Printing Complex. Keep the " +
                "checksum-pinned text and the font file unchanged, and draw the text only with that font. " +
                "A paid Tilawa needs the Complex's written approval.",
            supportedRiwayahIds = setOf(1),
            isVerified = true,
        )

        fun fromJson(jsonString: String, json: Json = Json { ignoreUnknownKeys = true }): LocalQuranTextSource {
            val payload = json.decodeFromString<QuranTextPayloadDto>(jsonString)
            val chapters = payload.chapters.map { dto ->
                Chapter(
                    id = dto.id,
                    name = dto.name,
                    translatedName = dto.translatedName,
                    arabicName = dto.arabicName,
                    versesCount = dto.versesCount,
                    revelationPlace = dto.revelationPlace,
                )
            }
            val surahsMap = payload.surahs.mapNotNull { (key, versesDto) ->
                key.toIntOrNull()?.let { surahId ->
                    surahId to versesDto.map { Verse(it.number, it.text, it.plain) }
                }
            }.toMap()

            return LocalQuranTextSource(
                chaptersList = chapters,
                versesProvider = { surahsMap[it].orEmpty() },
                manifest = CONTENT_MANIFEST.copy(
                    textEditionId = "unverified-import",
                    source = "Imported JSON; provenance unverified",
                    checksumSha256 = "",
                    isVerified = false,
                ),
            )
        }
    }
}

@Serializable
internal data class QuranTextPayloadDto(
    val chapters: List<ChapterPayloadDto>,
    val surahs: Map<String, List<VersePayloadDto>>,
)

@Serializable
internal data class ChapterPayloadDto(
    val id: Int,
    val name: String,
    val translatedName: String,
    val arabicName: String,
    val versesCount: Int,
    val revelationPlace: com.hashem.tilawa.domain.model.RevelationPlace,
)

@Serializable
internal data class VersePayloadDto(
    val number: Int,
    val text: String,
    val plain: String = "",
)
