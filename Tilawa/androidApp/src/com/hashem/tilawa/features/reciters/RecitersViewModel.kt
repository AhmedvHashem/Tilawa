package com.hashem.tilawa.features.reciters

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import com.hashem.tilawa.domain.model.QuranFailure
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.CatalogState
import com.hashem.tilawa.library.CatalogStatus
import com.hashem.tilawa.library.StyleOption
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

data class RecitersFilterState(
    val query: String = "",
    val selectedRiwayahId: Int? = null,
    val selectedStyle: String? = null,
    val syncOnly: Boolean = false,
) {
    val isFiltering: Boolean
        get() = selectedRiwayahId != null || selectedStyle != null || syncOnly
}

sealed interface RecitersUiState {
    data object Loading : RecitersUiState
    data class Error(val failure: QuranFailure?) : RecitersUiState
    data object Empty : RecitersUiState
    data class NoResults(val query: String, val isFiltering: Boolean) : RecitersUiState
    data class Content(
        val reciters: List<Reciter>,
        val totalCount: Int,
        val filteredEditions: Map<CatalogKey, RecitationEdition>,
        val isFiltering: Boolean,
        val filterRiwayat: List<Riwayah>,
        val moreRiwayat: List<Riwayah>,
        val filterStyles: List<StyleOption>,
        val moreStyles: List<StyleOption>,
    ) : RecitersUiState
}

class RecitersViewModel(
    private val catalog: Catalog,
) : ViewModel() {

    private data class FilterSnapshotKey(
        val isLoaded: Boolean,
        val riwayahId: Int?,
        val style: String?,
        val syncOnly: Boolean,
    )

    private val _filters = MutableStateFlow(RecitersFilterState())
    val filters: StateFlow<RecitersFilterState> = _filters.asStateFlow()

    private var cachedFilterKey: FilterSnapshotKey? = null
    private var cachedMatchingEditions: Map<CatalogKey, RecitationEdition> = emptyMap()

    val uiState: StateFlow<RecitersUiState> = combine(
        catalog.state,
        _filters,
    ) { catalogState, filterState ->
        computeUiState(catalogState, filterState)
    }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.Eagerly,
        initialValue = computeUiState(catalog.state.value, _filters.value),
    )

    private fun computeUiState(
        catalogState: CatalogState,
        filterState: RecitersFilterState,
    ): RecitersUiState {
        return when (val status = catalogState.status) {
            is CatalogStatus.Idle,
            is CatalogStatus.Loading,
            -> RecitersUiState.Loading

            is CatalogStatus.Error -> RecitersUiState.Error(status.failure)

            is CatalogStatus.Loaded -> {
                if (catalogState.reciters.isEmpty()) {
                    return RecitersUiState.Empty
                }
                val key = FilterSnapshotKey(
                    isLoaded = true,
                    riwayahId = filterState.selectedRiwayahId,
                    style = filterState.selectedStyle,
                    syncOnly = filterState.syncOnly,
                )
                if (cachedFilterKey != key) {
                    cachedMatchingEditions = if (filterState.isFiltering) {
                        catalog.matchingEditions(
                            riwayahId = filterState.selectedRiwayahId,
                            style = filterState.selectedStyle,
                            syncOnly = filterState.syncOnly,
                        )
                    } else {
                        emptyMap()
                    }
                    cachedFilterKey = key
                }

                val queryKey = catalog.searchKey(filterState.query)
                val matching = cachedMatchingEditions
                val filteredReciters = catalogState.reciters.filter { reciter ->
                    catalog.matches(reciter, queryKey) &&
                        (!filterState.isFiltering || matching.containsKey(CatalogKey(reciter.provider, reciter.id)))
                }

                if (filteredReciters.isEmpty()) {
                    RecitersUiState.NoResults(
                        query = filterState.query,
                        isFiltering = filterState.isFiltering,
                    )
                } else {
                    RecitersUiState.Content(
                        reciters = filteredReciters,
                        totalCount = catalogState.reciters.size,
                        filteredEditions = matching,
                        isFiltering = filterState.isFiltering,
                        filterRiwayat = catalogState.filterRiwayat,
                        moreRiwayat = catalogState.moreRiwayat,
                        filterStyles = catalogState.filterStyles,
                        moreStyles = catalogState.moreStyles,
                    )
                }
            }
        }
    }

    fun setQuery(query: String) {
        _filters.update { it.copy(query = query) }
    }

    fun selectRiwayah(riwayahId: Int?) {
        _filters.update { it.copy(selectedRiwayahId = riwayahId) }
    }

    fun selectStyle(style: String?) {
        _filters.update { it.copy(selectedStyle = style) }
    }

    fun toggleSyncOnly() {
        _filters.update { it.copy(syncOnly = !it.syncOnly) }
    }

    fun clearFilters() {
        _filters.update { it.copy(selectedRiwayahId = null, selectedStyle = null, syncOnly = false) }
    }

    fun clearAll() {
        _filters.value = RecitersFilterState()
    }

    fun retryLoad() {
        viewModelScope.launch {
            catalog.load(forceRetry = true)
        }
    }

    fun filteredEditionOf(reciter: Reciter): RecitationEdition? {
        if (!_filters.value.isFiltering) return null
        return cachedMatchingEditions[CatalogKey(reciter.provider, reciter.id)]
    }

    companion object {
        fun factory(catalog: Catalog): ViewModelProvider.Factory = object : ViewModelProvider.Factory {
            @Suppress("UNCHECKED_CAST")
            override fun <T : ViewModel> create(modelClass: Class<T>): T = RecitersViewModel(catalog) as T
        }
    }
}
