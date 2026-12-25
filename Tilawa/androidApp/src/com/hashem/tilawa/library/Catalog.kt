package com.hashem.tilawa.library

import com.hashem.tilawa.api.ListeningRules
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.hasSurah
import com.hashem.tilawa.designsystem.riwayahShortName
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.EditionsResult
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.QuranErrorCode
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.RecitersResult
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.platform.Diagnostics
import com.hashem.tilawa.playback.QueueItem
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext

data class CatalogKey(
    val provider: String,
    val id: Int,
)

data class StyleOption(
    val canonicalStyle: String,
    val englishName: String,
    val arabicName: String,
) {
    fun displayName(isArabic: Boolean): String = if (isArabic) arabicName else englishName
}

sealed interface CatalogStatus {
    data object Idle : CatalogStatus
    data object Loading : CatalogStatus
    data object Loaded : CatalogStatus
    data class Error(val failure: QuranFailure?) : CatalogStatus
}

data class CatalogState(
    val status: CatalogStatus = CatalogStatus.Idle,
    val reciters: List<Reciter> = emptyList(),
    val featuredReciters: List<Reciter> = emptyList(),
    val chapters: List<Chapter> = emptyList(),
    val filterRiwayat: List<Riwayah> = emptyList(),
    val moreRiwayat: List<Riwayah> = emptyList(),
    val filterStyles: List<StyleOption> = emptyList(),
    val moreStyles: List<StyleOption> = emptyList(),
) {
    val isLoaded: Boolean get() = status is CatalogStatus.Loaded
    val isLoading: Boolean get() = status is CatalogStatus.Loading
    val failure: QuranFailure? get() = (status as? CatalogStatus.Error)?.failure
    val hasFailure: Boolean get() = status is CatalogStatus.Error
}

interface CatalogSource {
    suspend fun reciters(): RecitersResult
    suspend fun allEditions(): EditionsResult
    suspend fun chapters(): List<Chapter>
}

class QuranLibraryCatalogSource(private val library: QuranLibrary) : CatalogSource {
    override suspend fun reciters(): RecitersResult = library.reciters()
    override suspend fun allEditions(): EditionsResult = library.allEditions()
    override suspend fun chapters(): List<Chapter> = library.chapters()
}

/**
 * The reciter catalog, loaded once for the whole app.
 * Every screen and library destination resolves reciters, editions, and surahs through it.
 */
class Catalog(
    private val source: CatalogSource,
    private val rules: ListeningRules = ListeningRules(),
    private val workDispatcher: CoroutineDispatcher = Dispatchers.Default,
    private val appScope: CoroutineScope? = null,
) {
    constructor(library: QuranLibrary, appScope: CoroutineScope? = null) :
        this(QuranLibraryCatalogSource(library), appScope = appScope)

    private val loadMutex = Mutex()
    private val cacheLock = Any()
    private var inFlightAppLoad: Deferred<Unit>? = null

    private val _state = MutableStateFlow(CatalogState())
    val state: StateFlow<CatalogState> = _state.asStateFlow()

    private var editionsResult: EditionsResult? = null
    private var allEditions: List<RecitationEdition> = emptyList()
    private var editionsByReciter: Map<CatalogKey, List<RecitationEdition>> = emptyMap()
    private var editionsById: Map<CatalogKey, RecitationEdition> = emptyMap()
    private var recitersById: Map<CatalogKey, Reciter> = emptyMap()
    private var stylesByReciter: Map<CatalogKey, Pair<String, String>> = emptyMap()
    private var hasSyncByReciter: Map<CatalogKey, Boolean> = emptyMap()
    private var queueByEdition: MutableMap<CatalogKey, List<QueueItem>> = HashMap()
    private var reciterSearchKeys: Map<CatalogKey, Pair<String, String>> = emptyMap()
    private var chapterSearchKeys: Map<Int, Triple<String, String, String>> = emptyMap()
    private var editionSearchKeys: Map<CatalogKey, Pair<String, String>> = emptyMap()
    private val snapshotKeyCache = LinkedHashMap<String, String>()

    /** Starts loading on [appScope] (if provided) so Activity recreation cannot cancel startup. */
    fun ensureLoading() {
        val scope = appScope ?: return
        if (_state.value.isLoaded) return
        synchronized(cacheLock) {
            val active = inFlightAppLoad
            if (active != null && active.isActive) return
            inFlightAppLoad = scope.async {
                performLoad()
            }
        }
    }

    suspend fun load(forceRetry: Boolean = false) {
        if (_state.value.isLoaded) return
        val scope = appScope
        if (scope != null) {
            val job = synchronized(cacheLock) {
                val active = inFlightAppLoad
                if (active != null && active.isActive && !forceRetry) {
                    active
                } else {
                    scope.async { performLoad() }.also { inFlightAppLoad = it }
                }
            }
            job.await()
            return
        }
        performLoad()
    }

    private suspend fun performLoad() {
        loadMutex.withLock {
            if (_state.value.isLoaded) return
            _state.value = _state.value.copy(status = CatalogStatus.Loading)

            try {
                // Bundled chapters are local; publish them immediately so History & Favorites
                // never fall back to "Surah N" while network requests are in flight or offline.
                val resolvedChapters = if (_state.value.chapters.isEmpty()) {
                    withContext(workDispatcher) { source.chapters() }
                } else {
                    _state.value.chapters
                }
                val chSearchKeys = withContext(workDispatcher) {
                    if (chapterSearchKeys.isNotEmpty()) chapterSearchKeys
                    else resolvedChapters.associate { chapter ->
                        chapter.id to Triple(
                            rules.searchKey(chapter.name),
                            rules.searchKey(chapter.translatedName),
                            rules.searchKey(chapter.arabicName),
                        )
                    }
                }
                synchronized(cacheLock) { chapterSearchKeys = chSearchKeys }
                if (_state.value.chapters.isEmpty() && resolvedChapters.isNotEmpty()) {
                    _state.value = _state.value.copy(chapters = resolvedChapters)
                }

                val (recitersResult, editionsRes) = withContext(workDispatcher) {
                    coroutineScope {
                        val recDeferred = async { source.reciters() }
                        val edDeferred = async { source.allEditions() }
                        recDeferred.await() to edDeferred.await()
                    }
                }

                recitersResult.failure?.let { failure ->
                    Diagnostics.logQuranFailure("Catalog.reciters", failure.code)
                    _state.value = _state.value.copy(
                        status = CatalogStatus.Error(failure),
                        chapters = resolvedChapters,
                    )
                    return
                }
                editionsRes.failure?.let { failure ->
                    Diagnostics.logQuranFailure("Catalog.allEditions", failure.code)
                    _state.value = _state.value.copy(
                        status = CatalogStatus.Error(failure),
                        chapters = resolvedChapters,
                    )
                    return
                }

                val computed = withContext(workDispatcher) {
                    buildSnapshot(recitersResult.reciters, editionsRes)
                }

                synchronized(cacheLock) {
                    editionsResult = editionsRes
                    allEditions = editionsRes.editions
                    editionsByReciter = computed.editionsByReciter
                    editionsById = computed.editionsById
                    recitersById = computed.recitersById
                    stylesByReciter = computed.stylesByReciter
                    hasSyncByReciter = computed.hasSyncByReciter
                    queueByEdition.clear()
                    reciterSearchKeys = computed.reciterSearchKeys
                    chapterSearchKeys = chSearchKeys
                    editionSearchKeys = computed.editionSearchKeys
                }

                _state.value = CatalogState(
                    status = CatalogStatus.Loaded,
                    reciters = recitersResult.reciters,
                    featuredReciters = computed.featuredReciters,
                    chapters = resolvedChapters,
                    filterRiwayat = editionsRes.filterRiwayat,
                    moreRiwayat = editionsRes.moreRiwayat,
                    filterStyles = computed.filterStyles,
                    moreStyles = computed.moreStyles,
                )
            } catch (cancelled: CancellationException) {
                if (_state.value.status is CatalogStatus.Loading) {
                    _state.value = _state.value.copy(status = CatalogStatus.Idle)
                }
                throw cancelled
            } catch (error: Exception) {
                Diagnostics.logError("Catalog.load", error::class.simpleName ?: "Exception")
                _state.value = _state.value.copy(
                    status = CatalogStatus.Error(
                        QuranFailure(
                            code = QuranErrorCode.NETWORK,
                            retryable = true,
                            message = "Network request failed",
                        )
                    )
                )
            }
        }
    }

    private fun buildSnapshot(
        reciters: List<Reciter>,
        editionsRes: EditionsResult,
    ): ComputedCatalog {
        val editionList = editionsRes.editions
        val grouped = editionList.groupBy { CatalogKey(it.provider, it.reciterId) }
        val byEditionId = HashMap<CatalogKey, RecitationEdition>(editionList.size)
        val edSearchKeys = HashMap<CatalogKey, Pair<String, String>>(editionList.size)
        for (edition in editionList) {
            val key = CatalogKey(edition.provider, edition.id)
            byEditionId.putIfAbsent(key, edition)
            edSearchKeys[key] = rules.searchKey(edition.arabicStyle) to rules.searchKey(edition.riwayah.arabicName)
        }

        val byReciterId = HashMap<CatalogKey, Reciter>(reciters.size)
        val recSearchKeys = HashMap<CatalogKey, Pair<String, String>>(reciters.size)
        for (reciter in reciters) {
            val key = CatalogKey(reciter.provider, reciter.id)
            byReciterId.putIfAbsent(key, reciter)
            recSearchKeys[key] = rules.searchKey(reciter.name) to rules.searchKey(reciter.arabicName)
        }

        val styleMap = HashMap<CatalogKey, Pair<String, String>>(grouped.size)
        val syncMap = HashMap<CatalogKey, Boolean>(grouped.size)
        for ((key, list) in grouped) {
            val enStyles = list.map { it.displayStyle(false) }.distinct()
                .sortedBy { STYLE_ORDER_EN.indexOf(it).let { idx -> if (idx < 0) Int.MAX_VALUE else idx } }
                .take(3)
                .joinToString(" · ")
            val arStyles = list.map { it.displayStyle(true) }.distinct()
                .sortedBy { STYLE_ORDER_AR.indexOf(it).let { idx -> if (idx < 0) Int.MAX_VALUE else idx } }
                .take(3)
                .joinToString(" · ")
            styleMap[key] = enStyles to arStyles
            syncMap[key] = list.any { it.hasTiming }
        }

        fun styleOption(canonical: String): StyleOption {
            val match = editionList.firstOrNull { it.style == canonical }
            return StyleOption(
                canonicalStyle = canonical,
                englishName = match?.style ?: canonical,
                arabicName = match?.arabicStyle ?: canonical,
            )
        }

        val featured = reciters.filter { reciter ->
            grouped[CatalogKey(reciter.provider, reciter.id)]?.any { it.isFeatured } == true
        }

        return ComputedCatalog(
            editionsByReciter = grouped,
            editionsById = byEditionId,
            recitersById = byReciterId,
            stylesByReciter = styleMap,
            hasSyncByReciter = syncMap,
            reciterSearchKeys = recSearchKeys,
            editionSearchKeys = edSearchKeys,
            featuredReciters = featured,
            filterStyles = editionsRes.filterStyles.map(::styleOption),
            moreStyles = editionsRes.moreStyles.map(::styleOption),
        )
    }

    fun editions(of: Reciter): List<RecitationEdition> = synchronized(cacheLock) {
        editionsByReciter[CatalogKey(of.provider, of.id)].orEmpty()
    }

    fun editions(provider: String, reciterId: Int): List<RecitationEdition> = synchronized(cacheLock) {
        editionsByReciter[CatalogKey(provider, reciterId)].orEmpty()
    }

    /**
     * Resolves every reciter's matching recording in one core call per filter change,
     * keyed by (provider, reciterId).
     */
    fun matchingEditions(
        riwayahId: Int?,
        style: String?,
        syncOnly: Boolean,
    ): Map<CatalogKey, RecitationEdition> = synchronized(cacheLock) {
        val result = editionsResult ?: return emptyMap()
        val indices = result.matchingEditionIndices(
            selectedRiwayah = riwayahId?.toString(),
            selectedStyle = style,
            syncOnly = syncOnly,
        )
        val out = HashMap<CatalogKey, RecitationEdition>(indices.size)
        for (index in indices) {
            val edition = allEditions.getOrNull(index) ?: continue
            out[CatalogKey(edition.provider, edition.reciterId)] = edition
        }
        out
    }

    fun styles(of: Reciter, isArabic: Boolean): String = synchronized(cacheLock) {
        val pair = stylesByReciter[CatalogKey(of.provider, of.id)] ?: return ""
        if (isArabic) pair.second else pair.first
    }

    fun hasSync(of: Reciter): Boolean = synchronized(cacheLock) {
        hasSyncByReciter[CatalogKey(of.provider, of.id)] ?: false
    }

    fun reciter(provider: String, id: Int): Reciter? = synchronized(cacheLock) {
        recitersById[CatalogKey(provider, id)]
    }

    fun reciter(of: SurahRecording): Reciter? = reciter(of.provider, of.reciterId)

    fun reciter(of: RecitationEdition): Reciter? = reciter(of.provider, of.reciterId)

    fun reciter(of: FavoriteReciter): Reciter? = reciter(of.provider, of.reciterId)

    fun edition(provider: String, id: Int): RecitationEdition? = synchronized(cacheLock) {
        editionsById[CatalogKey(provider, id)]
    }

    fun edition(of: SurahRecording): RecitationEdition? = edition(of.provider, of.editionId)

    fun chapter(id: Int): Chapter? = _state.value.chapters.getOrNull(id - 1)

    fun reciterName(of: SurahRecording, isArabic: Boolean): String {
        val live = reciter(of)
        return live?.let { if (isArabic) it.arabicName.ifBlank { it.name } else it.name }
            ?: if (isArabic) of.reciterArabicName?.takeIf { it.isNotBlank() } ?: of.reciterName else of.reciterName
    }

    fun riwayahShortName(of: SurahRecording, isArabic: Boolean): String {
        val live = edition(of)
        if (live != null) {
            val full = if (isArabic) live.riwayah.arabicName else live.riwayah.name
            return com.hashem.tilawa.designsystem.shortRiwayahName(full)
        }
        return of.riwayahShortName(isArabic)
    }

    /** The edition a reciter's shortcuts play when unfiltered: null if all recordings have zero surahs. */
    fun preferredEdition(of: Reciter): RecitationEdition? {
        val first = editions(of).firstOrNull() ?: return null
        return first.takeIf { it.availableSurahCount > 0 }
    }

    fun chapters(inEdition: RecitationEdition): List<Chapter> =
        _state.value.chapters.filter { inEdition.hasSurah(it.id) }

    fun queue(edition: RecitationEdition): List<QueueItem> {
        val key = CatalogKey(edition.provider, edition.id)
        synchronized(cacheLock) {
            queueByEdition[key]?.let { return it }
        }
        val owner = reciter(of = edition) ?: return emptyList()
        val items = chapters(edition).map { QueueItem(owner, edition, it) }
        synchronized(cacheLock) {
            queueByEdition[key] = items
        }
        return items
    }

    fun item(forRecording: SurahRecording): QueueItem? {
        val edition = edition(forRecording) ?: return null
        if (!edition.hasSurah(forRecording.chapterId)) return null
        val reciter = reciter(of = edition) ?: return null
        val chapter = chapter(forRecording.chapterId) ?: return null
        return QueueItem(reciter, edition, chapter)
    }

    fun searchKey(query: String): String = rules.searchKey(query)

    private fun cachedSearchKey(value: String): String = synchronized(cacheLock) {
        snapshotKeyCache[value]?.let { return it }
        val key = rules.searchKey(value)
        if (snapshotKeyCache.size < 1024) {
            snapshotKeyCache[value] = key
        }
        key
    }

    fun matches(reciter: Reciter, queryKey: String): Boolean {
        if (queryKey.isEmpty()) return true
        val keys = synchronized(cacheLock) { reciterSearchKeys[CatalogKey(reciter.provider, reciter.id)] }
        if (keys != null) {
            return keys.first.contains(queryKey) || keys.second.contains(queryKey)
        }
        return cachedSearchKey(reciter.name).contains(queryKey) ||
            cachedSearchKey(reciter.arabicName).contains(queryKey)
    }

    fun matches(favorite: FavoriteReciter, queryKey: String): Boolean {
        if (queryKey.isEmpty()) return true
        reciter(favorite)?.let { return matches(it, queryKey) }
        return cachedSearchKey(favorite.name).contains(queryKey) ||
            (favorite.arabicName?.let { cachedSearchKey(it).contains(queryKey) } == true)
    }

    fun matches(chapter: Chapter, queryKey: String, queryNumber: Int?): Boolean {
        if (queryKey.isEmpty()) return true
        if (queryNumber != null && queryNumber == chapter.id) return true
        val keys = synchronized(cacheLock) { chapterSearchKeys[chapter.id] }
        if (keys != null) {
            return keys.first.contains(queryKey) || keys.second.contains(queryKey) || keys.third.contains(queryKey)
        }
        return cachedSearchKey(chapter.name).contains(queryKey) ||
            cachedSearchKey(chapter.translatedName).contains(queryKey) ||
            cachedSearchKey(chapter.arabicName).contains(queryKey)
    }

    fun matches(recording: SurahRecording, queryKey: String, queryNumber: Int?): Boolean {
        if (queryKey.isEmpty()) return true
        chapter(recording.chapterId)?.let {
            if (matches(it, queryKey, queryNumber)) return true
        }
        val liveReciter = reciter(recording)
        if (liveReciter != null && matches(liveReciter, queryKey)) return true

        val liveEdition = edition(recording)
        if (liveEdition != null) {
            val edKeys = synchronized(cacheLock) { editionSearchKeys[CatalogKey(liveEdition.provider, liveEdition.id)] }
            if (edKeys != null && (edKeys.first.contains(queryKey) || edKeys.second.contains(queryKey))) {
                return true
            }
        }
        if (liveReciter?.name != recording.reciterName && cachedSearchKey(recording.reciterName).contains(queryKey)) {
            return true
        }
        val recAr = recording.reciterArabicName
        if (recAr != null && liveReciter?.arabicName != recAr && cachedSearchKey(recAr).contains(queryKey)) {
            return true
        }
        if (cachedSearchKey(recording.style).contains(queryKey)) return true
        val arStyle = recording.arabicStyle
        if (arStyle != null && liveEdition?.arabicStyle != arStyle && cachedSearchKey(arStyle).contains(queryKey)) {
            return true
        }
        if (cachedSearchKey(recording.riwayah).contains(queryKey)) return true
        val arRiwayah = recording.arabicRiwayah
        if (arRiwayah != null && liveEdition?.riwayah?.arabicName != arRiwayah && cachedSearchKey(arRiwayah).contains(queryKey)) {
            return true
        }
        return false
    }

    private class ComputedCatalog(
        val editionsByReciter: Map<CatalogKey, List<RecitationEdition>>,
        val editionsById: Map<CatalogKey, RecitationEdition>,
        val recitersById: Map<CatalogKey, Reciter>,
        val stylesByReciter: Map<CatalogKey, Pair<String, String>>,
        val hasSyncByReciter: Map<CatalogKey, Boolean>,
        val reciterSearchKeys: Map<CatalogKey, Pair<String, String>>,
        val editionSearchKeys: Map<CatalogKey, Pair<String, String>>,
        val featuredReciters: List<Reciter>,
        val filterStyles: List<StyleOption>,
        val moreStyles: List<StyleOption>,
    )

    companion object {
        private val STYLE_ORDER_EN = listOf("Murattal", "Mujawwad", "Muʿallim")
        private val STYLE_ORDER_AR = listOf("مرتل", "مجود", "معلم")
    }
}
