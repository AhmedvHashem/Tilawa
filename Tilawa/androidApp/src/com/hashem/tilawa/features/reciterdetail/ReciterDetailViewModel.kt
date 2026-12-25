package com.hashem.tilawa.features.reciterdetail

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.localizeDigits
import com.hashem.tilawa.designsystem.readerSubtitle
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.designsystem.shortName
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.CatalogState
import com.hashem.tilawa.playback.QueueItem
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class RecordingTab(
    val editions: List<RecitationEdition>,
    val title: String,
    val subtitle: String,
) {
    val id: Int get() = editions.first().id
}

data class ReciterDetailInputs(
    val selection: CatalogKey? = null,
    val surahQuery: String = "",
    val highlightedChapterId: Int? = null,
    val isSearchVisible: Boolean = false,
)

data class ReciterDetailSnapshot(
    val reciter: Reciter?,
    val editions: List<RecitationEdition>,
    val preferredEditionId: Int?,
    val requestedSelection: CatalogKey?,
    val openEdition: RecitationEdition?,
    val tabs: List<RecordingTab>,
    val activeTabIndex: Int,
    val chipNames: List<String>,
    val fullQueue: List<QueueItem>,
    val shownIndices: List<Int>,
    val isUnavailableLink: Boolean,
    val isEmptyCatalog: Boolean,
)

class ReciterDetailViewModel(
    private val provider: String,
    private val reciterId: Int,
    private val catalog: Catalog,
    initialEditionId: Int? = null,
    initialChapterId: Int? = null,
) : ViewModel() {

    private val _inputs = MutableStateFlow(
        ReciterDetailInputs(
            selection = initialEditionId?.let { CatalogKey(provider, it) },
            highlightedChapterId = initialChapterId,
        )
    )
    val inputs: StateFlow<ReciterDetailInputs> = _inputs.asStateFlow()

    fun selectEdition(edition: RecitationEdition) {
        _inputs.update {
            it.copy(
                selection = CatalogKey(edition.provider, edition.id),
                highlightedChapterId = null,
            )
        }
    }

    fun selectTab(tab: RecordingTab) {
        val first = tab.editions.firstOrNull() ?: return
        selectEdition(first)
    }

    fun setSurahQuery(query: String) {
        _inputs.update { it.copy(surahQuery = query) }
    }

    fun toggleSearch() {
        _inputs.update { current ->
            val nextVisible = !current.isSearchVisible
            current.copy(
                isSearchVisible = nextVisible,
                surahQuery = if (nextVisible) current.surahQuery else "",
            )
        }
    }

    fun applyLink(editionId: Int?, chapterId: Int?) {
        _inputs.update { current ->
            val selection = editionId?.let { CatalogKey(provider, it) } ?: current.selection
            current.copy(
                selection = selection,
                highlightedChapterId = chapterId,
            )
        }
    }

    fun buildSnapshot(
        @Suppress("UNUSED_PARAMETER") catalogState: CatalogState,
        inputs: ReciterDetailInputs,
        isArabic: Boolean,
    ): ReciterDetailSnapshot {
        val reciter = catalog.reciter(provider, reciterId)
        val editions = catalog.editions(provider, reciterId)
        val preferredEditionId = reciter?.let { catalog.preferredEdition(it)?.id }
        val openEdition = selectedEdition(editions = editions, selection = inputs.selection)
        val tabs = buildTabs(editions = editions, isArabic = isArabic)
        val activeTabIndex = if (openEdition != null) {
            tabs.indexOfFirst { tab -> tab.editions.any { it.id == openEdition.id && it.provider == openEdition.provider } }
                .coerceAtLeast(0)
        } else {
            0
        }
        val activeTab = tabs.getOrNull(activeTabIndex)
        val chipNames = if (activeTab != null && activeTab.editions.size > 1) {
            numberedChipNames(activeTab.editions, isArabic)
        } else {
            emptyList()
        }

        val fullQueue = openEdition?.let { catalog.queue(it) }.orEmpty()
        val queryKey = catalog.searchKey(inputs.surahQuery)
        val queryNumber = queryKey.toIntOrNull()
        val shownIndices = if (queryKey.isEmpty()) {
            fullQueue.indices.toList()
        } else {
            fullQueue.indices.filter { idx ->
                catalog.matches(fullQueue[idx].chapter, queryKey, queryNumber)
            }
        }

        return ReciterDetailSnapshot(
            reciter = reciter,
            editions = editions,
            preferredEditionId = preferredEditionId,
            requestedSelection = inputs.selection,
            openEdition = openEdition,
            tabs = tabs,
            activeTabIndex = activeTabIndex,
            chipNames = chipNames,
            fullQueue = fullQueue,
            shownIndices = shownIndices,
            isUnavailableLink = inputs.selection != null && openEdition == null,
            isEmptyCatalog = editions.isEmpty(),
        )
    }

    companion object {
        /**
         * Resolves the requested recording strictly by (provider, editionId).
         * Never silently substitutes the default edition or another provider.
         */
        fun selectedEdition(
            editions: List<RecitationEdition>,
            selection: CatalogKey?,
        ): RecitationEdition? {
            if (selection == null) return editions.firstOrNull()
            return editions.firstOrNull {
                it.provider == selection.provider && it.id == selection.id
            }
        }

        fun buildTabs(
            editions: List<RecitationEdition>,
            isArabic: Boolean,
        ): List<RecordingTab> {
            val groups = ArrayList<MutableList<RecitationEdition>>()
            for (edition in editions) {
                val existing = groups.firstOrNull { it.first().riwayah.name == edition.riwayah.name }
                if (existing != null) {
                    existing.add(edition)
                } else {
                    groups.add(mutableListOf(edition))
                }
            }
            return groups.map { group ->
                val riwayah = group.first().riwayah
                RecordingTab(
                    editions = group,
                    title = riwayah.shortName(isArabic),
                    subtitle = riwayah.readerSubtitle(isArabic),
                )
            }
        }

        fun numberedChipNames(
            editions: List<RecitationEdition>,
            isArabic: Boolean,
        ): List<String> {
            val seen = HashMap<String, Int>()
            return editions.map { edition ->
                val base = edition.recordingName(isArabic)
                val count = (seen[base] ?: 0) + 1
                seen[base] = count
                if (count > 1) {
                    "$base ${count.toString().localizeDigits(isArabic)}"
                } else {
                    base
                }
            }
        }

        fun factory(
            provider: String,
            reciterId: Int,
            catalog: Catalog,
            initialEditionId: Int?,
            initialChapterId: Int?,
        ): ViewModelProvider.Factory = object : ViewModelProvider.Factory {
            @Suppress("UNCHECKED_CAST")
            override fun <T : ViewModel> create(modelClass: Class<T>): T =
                ReciterDetailViewModel(provider, reciterId, catalog, initialEditionId, initialChapterId) as T
        }
    }
}
