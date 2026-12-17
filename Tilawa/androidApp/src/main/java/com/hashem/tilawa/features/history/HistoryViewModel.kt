package com.hashem.tilawa.features.history

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class HistorySearchState(
    val query: String = "",
    val isSearchVisible: Boolean = false,
)

class HistoryViewModel(
    private val history: ListeningHistory,
    private val catalog: Catalog,
) : ViewModel() {

    private val _search = MutableStateFlow(HistorySearchState())
    val search: StateFlow<HistorySearchState> = _search.asStateFlow()

    fun setQuery(query: String) {
        _search.update { it.copy(query = query) }
    }

    fun toggleSearch() {
        _search.update { current ->
            val next = !current.isSearchVisible
            current.copy(isSearchVisible = next, query = if (next) current.query else "")
        }
    }

    fun removeSession(session: ListeningSession) {
        history.remove(session)
    }

    fun clearHistory() {
        history.clearHistory()
    }

    fun filterSessions(sessions: List<ListeningSession>, query: String): List<ListeningSession> {
        val queryKey = catalog.searchKey(query)
        if (queryKey.isEmpty()) return sessions
        val queryNumber = queryKey.toIntOrNull()
        return sessions.filter { catalog.matches(it.recording, queryKey, queryNumber) }
    }

    companion object {
        fun factory(history: ListeningHistory, catalog: Catalog): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T =
                    HistoryViewModel(history, catalog) as T
            }
    }
}
