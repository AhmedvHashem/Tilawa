package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.LocalQuranTextSource
import com.hashem.tilawa.data.remote.Mp3QuranApi
import com.hashem.tilawa.data.remote.Mp3QuranAyahTimingDto
import com.hashem.tilawa.data.remote.Mp3QuranMoshafDto
import com.hashem.tilawa.data.remote.Mp3QuranReciterDto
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
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.domain.model.Verse
import com.hashem.tilawa.domain.model.VerseTiming
import com.hashem.tilawa.domain.model.validatedTiming
import com.hashem.tilawa.domain.policy.inRecordingOrder
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlin.concurrent.Volatile

internal class QuranRepositoryImpl(
    private val api: Mp3QuranApi,
    private val localTextSource: LocalQuranTextSource = LocalQuranTextSource(),
    private val downloadStore: DownloadStore,
) : QuranRepository {
    private class CatalogSnapshot(
        val english: List<Mp3QuranReciterDto>,
        val arabic: List<Mp3QuranReciterDto>,
        val editionById: Map<Int, Pair<Int, Mp3QuranMoshafDto>>,
        val availableSurahsByEdition: Map<Int, Set<Int>>,
        val arabicMoshafNames: Map<Int, String>,
    )

    /** Provider riwayah names by id, in English and Arabic. */
    internal class RiwayahNames(val english: Map<Int, String>, val arabic: Map<Int, String> = emptyMap()) {
        val cleanedEnglish: Map<Int, String> = english.mapValues { (_, name) -> cleanRiwayahName(name) }
        val resolvedRiwayat: Map<Int, Riwayah> = cleanedEnglish.mapValues { (id, cleaned) ->
            val englishName = RIWAYAH_NAMES[id] ?: cleaned
            val arabicName = ARABIC_RIWAYAH_FIXES[id]
                ?: arabic[id]?.replace(WHITESPACE, " ")?.trim()
                ?: englishName
            Riwayah(id, englishName, arabicName)
        }
    }

    private val recitersMutex = Mutex()
    private val riwayatMutex = Mutex()
    private val timedReadsMutex = Mutex()
    private val timingMutex = Mutex()
    @Volatile
    private var cachedReciters: CatalogSnapshot? = null
    @Volatile
    private var cachedRiwayat: RiwayahNames? = null
    @Volatile
    private var cachedTimedReads: Map<Int, Set<String>>? = null
    @Volatile
    private var cachedTimings: Map<Long, RevisionTiming> = emptyMap()

    /** Timing belongs to one version of the audio: a saved earlier copy and the listed recording each keep their own. */
    private class RevisionTiming(val revision: String, val timing: List<VerseTiming>)

    companion object {
        private const val PROVIDER = DEFAULT_PROVIDER
        private val FEATURED_RECITER_ORDER = listOf(123, 54, 31, 118, 112, 51, 30, 74, 102, 92)
        private val FEATURED_RANK = FEATURED_RECITER_ORDER.withIndex().associate { (index, id) -> id to index }
        private val FEATURED_EDITION_IDS = setOf(123, 54, 31, 118, 112, 53, 30, 74, 102, 92)
        private val REWAYAT_PREFIX_REGEX = Regex("^Rewayat\\s+", RegexOption.IGNORE_CASE)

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
            "المصحف المجود" to "مجود",
            "المصحف المعلم" to "معلم",
        )

        /**
         * Formal transliterations of the variant notes MP3Quran puts in a muṣḥaf
         * name, such as `حفص عن عاصم - بالتوسط - Almusshaf Al Mojawwad`; an
         * unknown note keeps its Arabic.
         */
        private val VARIANTS = mapOf(
            "القصر" to "Qaṣr",
            "بالتوسط" to "Tawassuṭ",
            "التوسط" to "Tawassuṭ",
            "بالجمع" to "Jamʿ",
            "بالقصر مع السكون" to "Qaṣr, sukūn mīm al-jamʿ",
            "بقصر المنفصل مع صلة ميم الجمع" to "Qaṣr al-munfaṣil, ṣilat mīm al-jamʿ",
        )

        /** Arabic for the canonical styles, whatever the Arabic catalog spells. */
        private val ARABIC_STYLES = mapOf("Murattal" to "مرتل", "Mujawwad" to "مجود", "Muʿallim" to "معلم")

        /** MP3Quran's Arabic riwayah names, corrected where the provider misspells one. */
        private val ARABIC_RIWAYAH_FIXES = mapOf(19 to "هشام عن ابن عامر")
        private val UNSPECIFIED_RIWAYAH = Riwayah(null, "Unspecified", "غير محددة")
        private val WHITESPACE = Regex("\\s+")
        private val ARABIC_LETTER = Regex("[\\u0600-\\u06FF]")

        private fun cleanRiwayahName(rawName: String) =
            rawName.replace(REWAYAT_PREFIX_REGEX, "").trim()
    }

    override suspend fun reciters(): List<Reciter> {
        val snapshot = loadRecitersData()
        val arabicNames = snapshot.arabic.associate { it.id to it.name }
        return snapshot.english.sortedWith(compareBy {
            FEATURED_RANK[it.id] ?: Int.MAX_VALUE
        }).map {
            Reciter(it.id, FEATURED_NAMES[it.id] ?: it.name, arabicNames[it.id] ?: it.name, PROVIDER)
        }
    }

    override suspend fun editions(reciterId: Int): List<RecitationEdition> {
        val (snapshot, riwayat, timedReads) = loadEditionDependencies()
        val reciter = snapshot.english.find { it.id == reciterId } ?: return emptyList()
        return inRecordingOrder(reciter.moshaf.map { it.toEdition(reciterId, riwayat, timedReads, snapshot) })
    }

    override suspend fun allEditions(): List<RecitationEdition> {
        val (snapshot, riwayat, timedReads) = loadEditionDependencies()
        return inRecordingOrder(buildList(snapshot.editionById.size) {
            for (reciter in snapshot.english) {
                for (moshaf in reciter.moshaf) {
                    add(moshaf.toEdition(reciter.id, riwayat, timedReads, snapshot))
                }
            }
        })
    }

    private suspend fun loadEditionDependencies(): Triple<CatalogSnapshot, RiwayahNames, Map<Int, Set<String>>> {
        val snapshot = cachedReciters
        val riwayat = cachedRiwayat
        val timedReads = cachedTimedReads
        if (snapshot != null && riwayat != null && timedReads != null) {
            return Triple(snapshot, riwayat, timedReads)
        }
        return coroutineScope {
            val snapshotDeferred = async { loadRecitersData() }
            val riwayatDeferred = async { loadRiwayat() }
            val timedReadsDeferred = async { loadTimedReads() }
            Triple(snapshotDeferred.await(), riwayatDeferred.await(), timedReadsDeferred.await())
        }
    }

    override suspend fun chapters(): List<Chapter> = localTextSource.chapters()

    override suspend fun verses(chapterId: Int): List<Verse> = localTextSource.verses(chapterId)

    override fun readerText(track: PlaybackTrack): ReaderText? {
        if (track.textAvailability != TextAvailability.VERIFIED) return null
        // The basmalah row is ayah 1:1 without its marker: the trailing no-break space and one code point.
        val basmalah = if (track.chapterId == 1 || track.chapterId == 9) null
        else localTextSource.verses(1).first().text.dropLast(2)
        // The publisher binds each āyah marker to its last word with a no-break space, in all but 2:286, which
        // has a plain one. Bound here, so no marker wraps onto a line of its own and the pinned text stays verbatim.
        val verses = localTextSource.verses(track.chapterId).map { verse ->
            if (verse.text.dropLast(1).endsWith(' ')) verse.copy(text = verse.text.dropLast(2) + '\u00A0' + verse.text.last())
            else verse
        }
        return ReaderText(basmalah, verses)
    }

    override suspend fun playbackStream(chapterId: Int, editionId: Int): PlaybackTrack {
        validateChapterId(chapterId)
        downloadedTrack(chapterId, editionId, includeVerses = false)?.let { track ->
            cacheTimingIfPresent(track)
            return track
        }
        return resolveEditionTrack(chapterId, editionId, includeVerses = false).second
    }

    override suspend fun savedTrack(chapterId: Int, editionId: Int): PlaybackTrack? {
        validateChapterId(chapterId)
        return downloadedTrack(chapterId, editionId, includeVerses = false, anyRevision = true)?.also {
            cacheTimingIfPresent(it)
        }
    }

    override suspend fun remoteTrack(chapterId: Int, editionId: Int): PlaybackTrack {
        validateChapterId(chapterId)
        val (moshaf, stream) = resolveEditionTrack(chapterId, editionId, includeVerses = true)
        if (stream.timing != null || stream.textAvailability != TextAvailability.VERIFIED) return stream
        return stream.copy(timing = remoteTiming(moshaf, stream))
    }

    override suspend fun timing(chapterId: Int, editionId: Int): List<VerseTiming>? {
        validateChapterId(chapterId)
        val saved = downloadedTrack(chapterId, editionId, includeVerses = false)
        saved?.timing?.let {
            cacheTimingIfPresent(saved)
            return it
        }
        // A copy saved while its timing couldn't be reached asks again, as a streamed surah does.
        // ponytail: asked on each play, not kept with the copy, so offline it stays untimed.
        val (moshaf, track) = resolveEditionTrack(chapterId, editionId, includeVerses = false)
        if (saved != null && saved.identity.revision != track.identity.revision) return null
        if (track.textAvailability != TextAvailability.VERIFIED) return null
        track.timing?.let { return it }
        return remoteTiming(moshaf, track).also { cacheTimingIfPresent(track.copy(timing = it)) }
    }

    /** Not cached here: a download asks for the listed version's timing while an earlier one may be playing. */
    private suspend fun remoteTiming(moshaf: Mp3QuranMoshafDto, track: PlaybackTrack): List<VerseTiming>? {
        val chapterId = track.chapterId
        val editionId = track.identity.editionId
        if (!moshaf.matchesTiming(loadTimedReads())) return null

        return try {
            val verseCount = localTextSource.chapters().getOrNull(chapterId - 1)?.versesCount
                ?: localTextSource.verses(chapterId).size
            remote { api.timing(chapterId, editionId) }
                .map { it.toVerseTiming(verseCount) }
                .validatedTiming(verseCount)
        } catch (_: QuranException) {
            null
        }
    }

    override fun cachedTiming(editionId: Int, chapterId: Int): List<VerseTiming>? =
        cachedTimings[timingKey(editionId, chapterId)]?.timing

    override suspend fun playbackTrack(chapterId: Int, editionId: Int): PlaybackTrack {
        validateChapterId(chapterId)
        downloadedTrack(chapterId, editionId, includeVerses = true)?.let { track ->
            cacheTimingIfPresent(track)
            return track
        }
        val stream = resolveEditionTrack(chapterId, editionId, includeVerses = true).second
        if (stream.timing != null || stream.textAvailability != TextAvailability.VERIFIED) return stream
        return stream.copy(timing = timing(chapterId, editionId))
    }

    /** Keeps the track's timing for the āyah lookups, which follow whichever version of the surah was resolved last. */
    private suspend fun cacheTimingIfPresent(track: PlaybackTrack) {
        val timing = track.timing ?: return
        val key = timingKey(track.identity.editionId, track.chapterId)
        fun isCached() = cachedTimings[key]?.let { it.revision == track.identity.revision && it.timing == timing } == true
        if (isCached()) return
        timingMutex.withLock {
            if (!isCached()) cachedTimings = cachedTimings + (key to RevisionTiming(track.identity.revision, timing))
        }
    }

    private fun timingKey(editionId: Int, chapterId: Int): Long =
        (editionId.toLong() shl 32) or (chapterId.toLong() and 0xFFFF_FFFFL)

    private fun validateChapterId(chapterId: Int) {
        if (chapterId !in 1..114) {
            throw QuranException(QuranErrorCode.SURAH_UNAVAILABLE, false, "Invalid surah $chapterId")
        }
    }

    /**
     * The saved copy, when it is the version the catalog lists or the catalog isn't loaded to say. An
     * earlier version stays playable from Downloads ([anyRevision]) and never stands in for the listed one.
     */
    private fun downloadedTrack(
        chapterId: Int,
        editionId: Int,
        includeVerses: Boolean,
        anyRevision: Boolean = false,
    ): PlaybackTrack? {
        val downloaded = downloadStore.record(editionId = editionId, chapterId = chapterId, provider = PROVIDER)
        if (!downloaded.hasCompleteMetadata()) return null
        val identity = checkNotNull(downloaded.identity)
        if (!anyRevision) {
            val listed = cachedReciters?.editionById?.get(editionId)?.second
            if (listed != null &&
                defaultRecordingRevision(PROVIDER, editionId, listed.server.withTrailingSlash()) != identity.revision
            ) return null
        }
        val compatible = downloaded.textEditionId == localTextSource.manifest.textEditionId &&
            isTextCompatible(identity)
        val verses = if (compatible && includeVerses) localTextSource.verses(chapterId) else emptyList()
        val verseCount = if (compatible) {
            localTextSource.chapters().getOrNull(chapterId - 1)?.versesCount ?: verses.size
        } else 0
        return PlaybackTrack(
            identity = identity,
            chapterId = chapterId,
            trackUrl = checkNotNull(downloaded.localPath),
            verses = verses,
            timing = if (compatible) downloadStore.timing(downloaded).validatedTiming(verseCount) else null,
            textAvailability = if (compatible) TextAvailability.VERIFIED else TextAvailability.AUDIO_ONLY,
        )
    }

    private suspend fun resolveEditionTrack(
        chapterId: Int,
        editionId: Int,
        includeVerses: Boolean,
    ): Pair<Mp3QuranMoshafDto, PlaybackTrack> {
        val snapshot = loadRecitersData()
        val (reciterId, moshaf) = snapshot.editionById[editionId]
            ?: throw QuranException(QuranErrorCode.EDITION_NOT_FOUND, false, "Recording edition $editionId was not found")
        val availableSurahs = snapshot.availableSurahsByEdition[editionId] ?: moshaf.availableSurahs()
        if (chapterId !in availableSurahs) {
            throw QuranException(
                QuranErrorCode.SURAH_UNAVAILABLE,
                false,
                "Surah $chapterId is unavailable in recording edition $editionId",
            )
        }

        val (riwayah, providerStyle) = deriveRiwayahAndStyle(moshaf, loadRiwayat())
        val style = splitVariant(providerStyle, riwayah).first
        val baseUrl = moshaf.server.withTrailingSlash()
        val identity = RecordingIdentity(
            provider = PROVIDER,
            editionId = editionId,
            reciterId = reciterId,
            riwayahId = riwayah.id,
            style = style,
            revision = defaultRecordingRevision(PROVIDER, editionId, baseUrl),
        )
        // Only the provider's own riwayah id vouches for the text. A riwayah guessed from the recording's name
        // is good enough to show, and not to put another riwayah's words under a recitation.
        val compatible = moshaf.rewayaId == riwayah.id && isTextCompatible(identity)
        val verses = if (compatible && includeVerses) localTextSource.verses(chapterId) else emptyList()
        val cachedTiming = cachedTimings[timingKey(editionId, chapterId)]
            ?.takeIf { compatible && it.revision == identity.revision }?.timing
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

    private suspend fun loadRecitersData(): CatalogSnapshot {
        cachedReciters?.let { return it }
        return recitersMutex.withLock {
            cachedReciters?.let { return@withLock it }
            val (english, arabic) = remote {
                coroutineScope {
                    val englishReq = async { api.reciters("eng") }
                    val arabicReq = async { api.reciters("ar") }
                    englishReq.await() to arabicReq.await()
                }
            }
            val editionById = HashMap<Int, Pair<Int, Mp3QuranMoshafDto>>()
            val availableSurahsByEdition = HashMap<Int, Set<Int>>()
            for (reciter in english) {
                for (moshaf in reciter.moshaf) {
                    editionById.putIfAbsentCompat(moshaf.id, reciter.id to moshaf)
                    availableSurahsByEdition.putIfAbsentCompat(moshaf.id, moshaf.availableSurahs())
                }
            }
            val arabicMoshafNames = arabic.flatMap { it.moshaf }.associate { it.id to it.name }
            val snapshot = CatalogSnapshot(english, arabic, editionById, availableSurahsByEdition, arabicMoshafNames)
            cachedReciters = snapshot
            snapshot
        }
    }

    private fun <K, V> MutableMap<K, V>.putIfAbsentCompat(key: K, value: V) {
        if (!containsKey(key)) put(key, value)
    }

    private suspend fun loadRiwayat(): RiwayahNames {
        cachedRiwayat?.let { return it }
        return riwayatMutex.withLock {
            cachedRiwayat?.let { return@withLock it }
            remote {
                coroutineScope {
                    val english = async { api.riwayat("eng") }
                    val arabic = async { api.riwayat("ar") }
                    RiwayahNames(english.await().associate { it.id to it.name }, arabic.await().associate { it.id to it.name })
                }
            }.also { cachedRiwayat = it }
        }
    }

    private suspend fun loadTimedReads(): Map<Int, Set<String>> {
        cachedTimedReads?.let { return it }
        return try {
            timedReadsMutex.withLock {
                cachedTimedReads?.let { return@withLock it }
                val reads = remote { api.timedReads() }
                val index = HashMap<Int, MutableSet<String>>(reads.size)
                for (read in reads) {
                    val folder = read.folderUrl?.trimEnd('/') ?: continue
                    index.getOrPut(read.id) { HashSet() }.add(folder)
                }
                index.also { cachedTimedReads = it }
            }
        } catch (_: QuranException) {
            // Timing is optional; do not cache an outage as a successful empty response.
            emptyMap()
        }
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
        riwayat: RiwayahNames,
    ): Pair<Riwayah, String> {
        val rewayaId = moshaf.rewayaId
        if (rewayaId != null) {
            val canonicalName = riwayat.english[rewayaId]
            if (canonicalName != null) {
                val cleaned = riwayat.cleanedEnglish.getValue(rewayaId)
                return riwayat.resolvedRiwayat.getValue(rewayaId) to extractStyle(moshaf.name, canonicalName, cleaned)
            }
        }

        for ((id, name) in riwayat.english) {
            val cleaned = riwayat.cleanedEnglish.getValue(id)
            if (moshaf.name.contains(name, true) || moshaf.name.contains(cleaned, true)) {
                return riwayat.resolvedRiwayat.getValue(id) to extractStyle(moshaf.name, name, cleaned)
            }
        }

        return UNSPECIFIED_RIWAYAH to moshaf.name.trim().ifBlank { "Murattal" }
    }

    /** The style as the Arabic catalog names it: the Arabic muṣḥaf name without its riwayah. */
    private fun arabicStyle(style: String, arabicMoshafName: String?, riwayah: Riwayah): String {
        ARABIC_STYLES[style]?.let { return it }
        val derived = arabicMoshafName?.replace(WHITESPACE, " ")
            ?.replace(riwayah.arabicName, "")
            ?.split('-', '–', '/')?.map { it.trim() }?.filter { it.isNotEmpty() }
            ?.joinToString(" - ")
        return derived?.ifBlank { null }?.let { PROVIDER_STYLES[it] ?: it } ?: style
    }

    private fun Mp3QuranMoshafDto.toEdition(
        reciterId: Int,
        riwayat: RiwayahNames,
        timedReads: Map<Int, Set<String>>,
        snapshot: CatalogSnapshot,
    ): RecitationEdition {
        val (riwayah, providerStyle) = deriveRiwayahAndStyle(this, riwayat)
        val (style, variant) = splitVariant(providerStyle, riwayah)
        val baseUrl = server.withTrailingSlash()
        return RecitationEdition(
            id = id,
            reciterId = reciterId,
            riwayah = riwayah,
            style = style,
            serverBaseUrl = baseUrl,
            availableSurahs = snapshot.availableSurahsByEdition[id] ?: availableSurahs(),
            hasTiming = riwayah.id in localTextSource.manifest.supportedRiwayahIds &&
                localTextSource.manifest.isVerified && matchesTiming(timedReads),
            isFeatured = id in FEATURED_EDITION_IDS,
            provider = PROVIDER,
            revision = defaultRecordingRevision(PROVIDER, id, baseUrl),
            arabicStyle = arabicStyle(style, snapshot.arabicMoshafNames[id], riwayah),
            variant = variant?.joinToString(" · ") { VARIANTS[it] ?: it },
            arabicVariant = variant?.joinToString(" · "),
        )
    }

    /**
     * A canonical style and the notes beside it, from a muṣḥaf name that holds
     * both, with any Arabic riwayah name dropped. Other names stay whole, except
     * one the English catalog writes in Arabic up to its style
     * ("حفص عن عاصم - بالتوسط - Almusshaf Al Mojawwad"), which keeps the part after the last dash.
     */
    internal fun splitVariant(style: String, riwayah: Riwayah): Pair<String, List<String>?> {
        if (style in ARABIC_STYLES) return style to null
        val parts = style.split('-', '–').map { it.replace(WHITESPACE, " ").trim() }.filter { it.isNotEmpty() }
        val canonical = parts.map { PROVIDER_STYLES[it] ?: it }.firstOrNull { it in ARABIC_STYLES }
            ?: return (if (ARABIC_LETTER.containsMatchIn(style)) style.substringAfterLast(" - ").trim() else style)
                .let { PROVIDER_STYLES[it] ?: it } to null
        val notes = parts.filter { (PROVIDER_STYLES[it] ?: it) != canonical && !it.contains(riwayah.arabicName) }
        return canonical to notes.ifEmpty { null }
    }

    private fun Mp3QuranMoshafDto.availableSurahs(): Set<Int> {
        if (surahList.isBlank()) return emptySet()
        val result = LinkedHashSet<Int>(114)
        var start = 0
        val length = surahList.length
        while (start < length) {
            var end = surahList.indexOf(',', start)
            if (end < 0) end = length
            val value = surahList.substring(start, end).trim().toIntOrNull()
            if (value != null && value in 1..114) result.add(value)
            start = end + 1
        }
        return result
    }

    private fun Mp3QuranMoshafDto.matchesTiming(reads: Map<Int, Set<String>>): Boolean =
        id !in EXCLUDED_TIMED_EDITION_IDS &&
            reads[id]?.contains(server.trimEnd('/')) == true

    /**
     * MP3Quran marks trailing closing/silence segments after the final verse with
     * `ayah > verseCount` and no Mushaf polygon/page, analogous to `ayah = 0` intros.
     */
    private fun Mp3QuranAyahTimingDto.toVerseTiming(verseCount: Int): VerseTiming {
        val normalizedVerse = if (ayah > verseCount && polygon.isNullOrBlank() && page.isNullOrBlank()) 0 else ayah
        return VerseTiming(normalizedVerse, startTime, endTime)
    }

    private fun String.withTrailingSlash() = if (endsWith('/')) this else "$this/"

    private fun extractStyle(moshafName: String, canonicalName: String, cleanedName: String): String =
        moshafName
            .replace(canonicalName, "", ignoreCase = true)
            .replace(cleanedName, "", ignoreCase = true)
            .replace(REWAYAT_PREFIX_REGEX, "")
            .trim().trim('-', '/', '–').trim()
            .ifBlank { "Murattal" }
            .let { PROVIDER_STYLES[it] ?: it }
}
