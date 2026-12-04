package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.LocalQuranTextSource
import com.hashem.tilawa.data.remote.Mp3QuranApi
import com.hashem.tilawa.data.remote.Mp3QuranAyahTimingDto
import com.hashem.tilawa.data.remote.Mp3QuranMoshafDto
import com.hashem.tilawa.data.remote.Mp3QuranReciterDto
import com.hashem.tilawa.data.remote.Mp3QuranTimedReadDto
import com.hashem.tilawa.domain.QuranRepository
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.DEFAULT_PROVIDER
import com.hashem.tilawa.domain.model.PlaybackTrack
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranException
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.RecordingIdentity
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.TextAvailability
import com.hashem.tilawa.domain.model.defaultRecordingRevision
import com.hashem.tilawa.domain.model.surahAudioUrl
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.domain.model.validatedTiming
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

internal class QuranRepositoryImpl(
    private val api: Mp3QuranApi,
    private val localTextSource: LocalQuranTextSource = LocalQuranTextSource(),
    private val downloadStore: DownloadStore,
) : QuranRepository {
    private val mutex = Mutex()
    private val timingMutex = Mutex()
    private var cachedReciters: Pair<List<Mp3QuranReciterDto>, List<Mp3QuranReciterDto>>? = null
    private var cachedRiwayat: Map<Int, String>? = null
    private var cachedTimedReads: List<Mp3QuranTimedReadDto>? = null
    private val cachedTimings = mutableMapOf<Pair<Int, Int>, List<VerseTiming>>()

    companion object {
        private const val PROVIDER = DEFAULT_PROVIDER
        private val FEATURED_RECITER_ORDER = listOf(123, 54, 31, 118, 112, 51, 30, 74, 102, 92)
        private val FEATURED_EDITION_IDS = setOf(123, 54, 31, 118, 112, 51, 30, 74, 102, 92)

        /**
         * MP3Quran's read 74 (Ali Al-Huthaify, Ḥafṣ Murattal) omits the final ayah on
         * 112 of 114 surahs upstream (2026-12-04 audit); do not advertise broken Verse Sync.
         */
        private val EXCLUDED_TIMED_EDITION_IDS = setOf(74)

        /** Editorial English names for the featured seed; provider transliterations vary (PRODUCT.md). */
        private val FEATURED_NAMES = mapOf(
            123 to "Mishary Rashid Alafasy",
            54 to "Abdur-Rahman As-Sudais",
            31 to "Saud Ash-Shuraym",
            118 to "Mahmoud Khalil Al-Husary",
            112 to "Mohamed Siddiq Al-Minshawi",
            51 to "Abdul Basit Abdul Samad",
            30 to "Saad Al-Ghamdi",
            74 to "Ali Al-Huthaify",
            102 to "Maher Al Muaiqly",
            92 to "Yasser Al-Dosari",
        )

        /** Formal transliterations for MP3Quran riwayah ids; unknown ids keep the provider's name. */
        private val RIWAYAH_NAMES = mapOf(
            1 to "Ḥafṣ ʿan ʿĀṣim",
            2 to "Warsh ʿan Nāfiʿ",
            3 to "Khalaf ʿan Ḥamzah",
            4 to "Al-Bazzī ʿan Ibn Kathīr",
            5 to "Qālūn ʿan Nāfiʿ",
            6 to "Qunbul ʿan Ibn Kathīr",
            7 to "Al-Sūsī ʿan Abī ʿAmr",
            8 to "Qālūn ʿan Nāfiʿ, ṭarīq Abī Nashīṭ",
            9 to "Ruways and Rawḥ ʿan Yaʿqūb al-Ḥaḍramī",
            10 to "Warsh ʿan Nāfiʿ, ṭarīq al-Aṣbahānī",
            11 to "Al-Bazzī and Qunbul ʿan Ibn Kathīr",
            12 to "Al-Dūrī ʿan Al-Kisāʾī",
            13 to "Al-Dūrī ʿan Abī ʿAmr",
            15 to "Shuʿbah ʿan ʿĀṣim",
            16 to "Ibn Dhakwān ʿan Ibn ʿĀmir",
            18 to "Warsh ʿan Nāfiʿ, ṭarīq al-Azraq",
            19 to "Hishām ʿan Ibn ʿĀmir",
            20 to "Ibn Jammāz ʿan Abī Jaʿfar",
        )

        /** MP3Quran spells two recitation styles as muṣḥaf names; show the canonical term. */
        private val PROVIDER_STYLES = mapOf(
            "Almusshaf Al Mojawwad" to "Mujawwad",
            "Almusshaf Al Mo'lim" to "Muʿallim",
        )
    }

    override suspend fun reciters(): List<Reciter> {
        val (english, arabic) = loadRecitersData()
        val arabicNames = arabic.associate { it.id to it.name }
        return english.sortedWith(compareBy {
            FEATURED_RECITER_ORDER.indexOf(it.id).takeIf { index -> index >= 0 } ?: Int.MAX_VALUE
        }).map {
            Reciter(it.id, FEATURED_NAMES[it.id] ?: it.name, arabicNames[it.id] ?: it.name, PROVIDER)
        }
    }

    override suspend fun editions(reciterId: Int): List<RecitationEdition> {
        val reciter = loadRecitersData().first.find { it.id == reciterId } ?: return emptyList()
        val riwayat = loadRiwayat()
        val timedReads = loadTimedReads()
        return reciter.moshaf.map { it.toEdition(reciterId, riwayat, timedReads) }
    }

    override suspend fun allEditions(): List<RecitationEdition> {
        val riwayat = loadRiwayat()
        val timedReads = loadTimedReads()
        return loadRecitersData().first.flatMap { reciter ->
            reciter.moshaf.map { it.toEdition(reciter.id, riwayat, timedReads) }
        }
    }

    override suspend fun chapters(): List<Chapter> = localTextSource.chapters()

    override suspend fun verses(chapterId: Int): List<Verse> = localTextSource.verses(chapterId)

    override suspend fun playbackStream(chapterId: Int, editionId: Int): PlaybackTrack {
        validateChapterId(chapterId)
        downloadedTrack(chapterId, editionId)?.let { return it }
        return resolveEditionTrack(chapterId, editionId).second
    }

    override suspend fun timing(chapterId: Int, editionId: Int): List<VerseTiming>? {
        validateChapterId(chapterId)
        downloadedTrack(chapterId, editionId)?.let { return it.timing }
        val (moshaf, track) = resolveEditionTrack(chapterId, editionId)
        if (track.textAvailability != TextAvailability.VERIFIED) return null
        track.timing?.let { return it }
        if (!moshaf.matchesTiming(loadTimedReads())) return null

        val resolved = try {
            val verseCount = track.verses.size
            remote { api.timing(chapterId, editionId) }
                .map { it.toVerseTiming(verseCount) }
                .validatedTiming(verseCount)
        } catch (_: QuranException) {
            null
        }
        if (resolved != null) {
            timingMutex.withLock { cachedTimings[editionId to chapterId] = resolved }
        }
        return resolved
    }

    override suspend fun playbackTrack(chapterId: Int, editionId: Int): PlaybackTrack {
        validateChapterId(chapterId)
        downloadedTrack(chapterId, editionId)?.let { return it }
        val stream = playbackStream(chapterId, editionId)
        if (stream.timing != null || stream.textAvailability != TextAvailability.VERIFIED) return stream
        return stream.copy(timing = timing(chapterId, editionId))
    }

    private fun validateChapterId(chapterId: Int) {
        if (chapterId !in 1..114) {
            throw QuranException(QuranErrorCode.SURAH_UNAVAILABLE, false, "Invalid surah $chapterId")
        }
    }

    private fun downloadedTrack(chapterId: Int, editionId: Int): PlaybackTrack? {
        val downloaded = downloadStore.record(editionId = editionId, chapterId = chapterId, provider = PROVIDER)
        if (!downloaded.hasCompleteMetadata()) return null
        val identity = checkNotNull(downloaded.identity)
        val compatible = downloaded.textEditionId == localTextSource.manifest.textEditionId &&
            isTextCompatible(identity)
        val verses = if (compatible) localTextSource.verses(chapterId) else emptyList()
        return PlaybackTrack(
            identity = identity,
            chapterId = chapterId,
            trackUrl = checkNotNull(downloaded.localPath),
            verses = verses,
            timing = if (compatible) downloaded.timing.validatedTiming(verses.size) else null,
            textAvailability = if (compatible) TextAvailability.VERIFIED else TextAvailability.AUDIO_ONLY,
        )
    }

    private suspend fun resolveEditionTrack(
        chapterId: Int,
        editionId: Int,
    ): Pair<Mp3QuranMoshafDto, PlaybackTrack> {
        val reciter = loadRecitersData().first.firstOrNull { item -> item.moshaf.any { it.id == editionId } }
            ?: throw QuranException(QuranErrorCode.EDITION_NOT_FOUND, false, "Recording edition $editionId was not found")
        val moshaf = reciter.moshaf.first { it.id == editionId }
        val availableSurahs = moshaf.availableSurahs()
        if (chapterId !in availableSurahs) {
            throw QuranException(
                QuranErrorCode.SURAH_UNAVAILABLE,
                false,
                "Surah $chapterId is unavailable in recording edition $editionId",
            )
        }

        val (riwayah, style) = deriveRiwayahAndStyle(moshaf, loadRiwayat())
        val baseUrl = moshaf.server.withTrailingSlash()
        val identity = RecordingIdentity(
            provider = PROVIDER,
            editionId = editionId,
            reciterId = reciter.id,
            riwayahId = riwayah.id,
            style = style,
            revision = defaultRecordingRevision(PROVIDER, editionId, baseUrl),
        )
        val compatible = isTextCompatible(identity)
        val verses = if (compatible) localTextSource.verses(chapterId) else emptyList()
        val cachedTiming = if (compatible) timingMutex.withLock { cachedTimings[editionId to chapterId] } else null
        return moshaf to PlaybackTrack(
            identity = identity,
            chapterId = chapterId,
            trackUrl = surahAudioUrl(baseUrl, chapterId),
            verses = verses,
            timing = cachedTiming,
            textAvailability = if (compatible) TextAvailability.VERIFIED else TextAvailability.AUDIO_ONLY,
        )
    }

    private fun isTextCompatible(identity: RecordingIdentity): Boolean =
        localTextSource.manifest.isVerified && identity.riwayahId in localTextSource.manifest.supportedRiwayahIds

    private suspend fun loadRecitersData(): Pair<List<Mp3QuranReciterDto>, List<Mp3QuranReciterDto>> = mutex.withLock {
        cachedReciters?.let { return@withLock it }
        val loaded = remote {
            coroutineScope {
                val english = async { api.reciters("eng") }
                val arabic = async { api.reciters("ar") }
                english.await() to arabic.await()
            }
        }
        cachedReciters = loaded
        loaded
    }

    private suspend fun loadRiwayat(): Map<Int, String> = mutex.withLock {
        cachedRiwayat?.let { return@withLock it }
        remote { api.riwayat("eng") }.associate { it.id to it.name }.also { cachedRiwayat = it }
    }

    private suspend fun loadTimedReads(): List<Mp3QuranTimedReadDto> = try {
        mutex.withLock {
            cachedTimedReads?.let { return@withLock it }
            remote { api.timedReads() }.also { cachedTimedReads = it }
        }
    } catch (_: QuranException) {
        // Timing is optional; do not cache an outage as a successful empty response.
        emptyList()
    }

    private suspend fun <T> remote(block: suspend () -> T): T = try {
        block()
    } catch (cancelled: CancellationException) {
        throw cancelled
    } catch (failure: QuranException) {
        throw failure
    } catch (failure: Exception) {
        throw QuranException(QuranErrorCode.NETWORK, true, failure.message ?: "Network request failed")
    }

    internal fun deriveRiwayahAndStyle(
        moshaf: Mp3QuranMoshafDto,
        riwayatMap: Map<Int, String>,
    ): Pair<Riwayah, String> {
        val canonicalName = moshaf.rewayaId?.let(riwayatMap::get)
        if (canonicalName != null) {
            val cleaned = cleanRiwayahName(canonicalName)
            return Riwayah(moshaf.rewayaId, displayName(moshaf.rewayaId, cleaned)) to extractStyle(moshaf.name, canonicalName, cleaned)
        }

        for ((id, name) in riwayatMap) {
            val cleaned = cleanRiwayahName(name)
            if (moshaf.name.contains(name, true) || moshaf.name.contains(cleaned, true)) {
                return Riwayah(id, displayName(id, cleaned)) to extractStyle(moshaf.name, name, cleaned)
            }
        }

        return Riwayah(null, "Unspecified") to moshaf.name.trim().ifBlank { "Murattal" }
    }

    private fun Mp3QuranMoshafDto.toEdition(
        reciterId: Int,
        riwayatMap: Map<Int, String>,
        timedReads: List<Mp3QuranTimedReadDto>,
    ): RecitationEdition {
        val (riwayah, style) = deriveRiwayahAndStyle(this, riwayatMap)
        val baseUrl = server.withTrailingSlash()
        return RecitationEdition(
            id = id,
            reciterId = reciterId,
            riwayah = riwayah,
            style = style,
            serverBaseUrl = baseUrl,
            availableSurahs = availableSurahs(),
            hasTiming = riwayah.id in localTextSource.manifest.supportedRiwayahIds &&
                localTextSource.manifest.isVerified && matchesTiming(timedReads),
            isFeatured = id in FEATURED_EDITION_IDS,
            provider = PROVIDER,
            revision = defaultRecordingRevision(PROVIDER, id, baseUrl),
        )
    }

    private fun Mp3QuranMoshafDto.availableSurahs(): Set<Int> =
        surahList.split(',').mapNotNull { it.trim().toIntOrNull() }.filter { it in 1..114 }.toSet()

    private fun Mp3QuranMoshafDto.matchesTiming(reads: List<Mp3QuranTimedReadDto>): Boolean =
        id !in EXCLUDED_TIMED_EDITION_IDS &&
            reads.any { it.id == id && it.folderUrl?.trimEnd('/') == server.trimEnd('/') }

    /**
     * MP3Quran marks trailing closing/silence segments after the final verse with
     * `ayah > verseCount` and no Mushaf polygon/page, analogous to `ayah = 0` intros.
     */
    private fun Mp3QuranAyahTimingDto.toVerseTiming(verseCount: Int): VerseTiming {
        val normalizedVerse = if (ayah > verseCount && polygon.isNullOrBlank() && page.isNullOrBlank()) 0 else ayah
        return VerseTiming(normalizedVerse, startTime, endTime)
    }

    private fun String.withTrailingSlash() = if (endsWith('/')) this else "$this/"

    private fun displayName(id: Int, cleaned: String) = RIWAYAH_NAMES[id] ?: cleaned

    private fun cleanRiwayahName(rawName: String) =
        rawName.replace(Regex("^Rewayat\\s+", RegexOption.IGNORE_CASE), "").trim()

    private fun extractStyle(moshafName: String, canonicalName: String, cleanedName: String): String =
        moshafName
            .replace(canonicalName, "", ignoreCase = true)
            .replace(cleanedName, "", ignoreCase = true)
            .replace(Regex("^Rewayat\\s+", RegexOption.IGNORE_CASE), "")
            .trim().trim('-', '/', '–').trim()
            .ifBlank { "Murattal" }
            .let { PROVIDER_STYLES[it] ?: it }
}
