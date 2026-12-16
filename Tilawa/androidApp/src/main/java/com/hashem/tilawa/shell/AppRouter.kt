package com.hashem.tilawa.shell

import androidx.annotation.StringRes
import com.hashem.tilawa.R
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.SurahRecording
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

enum class AppTab(@param:StringRes val labelRes: Int) {
    HOME(R.string.nav_home),
    RECITERS(R.string.nav_reciters),
    LIBRARY(R.string.nav_library),
}

sealed interface AppRoute {
    data class ReciterDetail(
        val provider: String,
        val reciterId: Int,
        val initialEditionId: Int? = null,
        val initialChapterId: Int? = null,
        val entryId: Long = 0L,
    ) : AppRoute

    data object History : AppRoute
    data class Collection(val collectionId: String) : AppRoute
    data object Settings : AppRoute
}

data class CollectionNamingState(
    val collectionId: String? = null,
    val addingRecording: SurahRecording? = null,
    val initialName: String = "",
)

data class RouterState(
    val currentTab: AppTab = AppTab.HOME,
    val stacks: Map<AppTab, List<AppRoute>> = AppTab.entries.associateWith { emptyList() },
    val isNowPlayingExpanded: Boolean = false,
    val isQueueOpen: Boolean = false,
    val namingDialog: CollectionNamingState? = null,
    val focusRecitersSearchToken: Int = 0,
) {
    val currentStack: List<AppRoute>
        get() = stacks[currentTab].orEmpty()

    val currentRoute: AppRoute?
        get() = currentStack.lastOrNull()

    val canPopBack: Boolean
        get() = isQueueOpen || isNowPlayingExpanded || currentStack.isNotEmpty()
}

class AppRouter {
    private val _state = MutableStateFlow(RouterState())
    val state: StateFlow<RouterState> = _state.asStateFlow()
    private var nextEntryId = 1L

    private fun allocateEntryId(): Long = nextEntryId++

    fun selectTab(tab: AppTab) {
        _state.update { current ->
            if (current.currentTab == tab) {
                current.copy(
                    stacks = current.stacks + (tab to emptyList()),
                    isNowPlayingExpanded = false,
                    isQueueOpen = false,
                )
            } else {
                current.copy(
                    currentTab = tab,
                    isNowPlayingExpanded = false,
                    isQueueOpen = false,
                )
            }
        }
    }

    fun openRecitersCatalog(focusSearch: Boolean = false) {
        _state.update { current ->
            current.copy(
                currentTab = AppTab.RECITERS,
                stacks = current.stacks + (AppTab.RECITERS to emptyList()),
                isNowPlayingExpanded = false,
                isQueueOpen = false,
                focusRecitersSearchToken = if (focusSearch) {
                    current.focusRecitersSearchToken + 1
                } else {
                    current.focusRecitersSearchToken
                },
            )
        }
    }

    fun openReciter(provider: String, reciterId: Int, replaceDetail: Boolean = false) {
        push(
            route = AppRoute.ReciterDetail(
                provider = provider,
                reciterId = reciterId,
                entryId = allocateEntryId(),
            ),
            replaceMatchingDetail = replaceDetail,
        )
    }

    fun openRecording(
        provider: String,
        reciterId: Int,
        editionId: Int,
        chapterId: Int? = null,
        replaceDetail: Boolean = false,
    ) {
        push(
            route = AppRoute.ReciterDetail(
                provider = provider,
                reciterId = reciterId,
                initialEditionId = editionId,
                initialChapterId = chapterId,
                entryId = allocateEntryId(),
            ),
            replaceMatchingDetail = replaceDetail,
        )
    }

    fun openHistory(replaceLibrary: Boolean = false) {
        push(AppRoute.History, replaceLibraryRoot = replaceLibrary)
    }

    fun openFavorites(replaceLibrary: Boolean = false) {
        push(AppRoute.Collection(RecitationCollection.FAVORITES_ID), replaceLibraryRoot = replaceLibrary)
    }

    fun openCollection(collectionId: String, replaceLibrary: Boolean = false) {
        push(AppRoute.Collection(collectionId), replaceLibraryRoot = replaceLibrary)
    }

    fun openSettings() {
        push(AppRoute.Settings)
    }

    fun expandNowPlaying() {
        _state.update { it.copy(isNowPlayingExpanded = true) }
    }

    fun collapseNowPlaying() {
        _state.update { it.copy(isNowPlayingExpanded = false, isQueueOpen = false) }
    }

    fun openQueue() {
        _state.update { it.copy(isQueueOpen = true) }
    }

    fun closeQueue() {
        _state.update { it.copy(isQueueOpen = false) }
    }

    fun showNewCollection(addingRecording: SurahRecording? = null) {
        _state.update {
            it.copy(
                namingDialog = CollectionNamingState(
                    collectionId = null,
                    addingRecording = addingRecording,
                    initialName = "",
                )
            )
        }
    }

    fun showRenameCollection(collection: RecitationCollection) {
        if (collection.isFavorites) return
        _state.update {
            it.copy(
                namingDialog = CollectionNamingState(
                    collectionId = collection.id,
                    addingRecording = null,
                    initialName = collection.name,
                )
            )
        }
    }

    fun dismissNamingDialog() {
        _state.update { it.copy(namingDialog = null) }
    }

    fun removeCollectionRoutes(collectionId: String) {
        _state.update { current ->
            val cleaned = current.stacks.mapValues { (_, stack) ->
                stack.filterNot { it is AppRoute.Collection && it.collectionId == collectionId }
            }
            current.copy(stacks = cleaned)
        }
    }

    fun popBack(): Boolean {
        var handled = false
        _state.update { current ->
            when {
                current.isQueueOpen -> {
                    handled = true
                    current.copy(isQueueOpen = false)
                }
                current.isNowPlayingExpanded -> {
                    handled = true
                    current.copy(isNowPlayingExpanded = false)
                }
                current.currentStack.isNotEmpty() -> {
                    handled = true
                    val popped = current.currentStack.dropLast(1)
                    current.copy(stacks = current.stacks + (current.currentTab to popped))
                }
                else -> current
            }
        }
        return handled
    }

    private fun push(
        route: AppRoute,
        replaceMatchingDetail: Boolean = false,
        replaceLibraryRoot: Boolean = false,
    ) {
        _state.update { current ->
            val stack = current.currentStack
            val nextStack = when {
                replaceMatchingDetail && route is AppRoute.ReciterDetail && stack.lastOrNull() is AppRoute.ReciterDetail ->
                    stack.dropLast(1) + route
                replaceLibraryRoot && (route is AppRoute.History || route is AppRoute.Collection) ->
                    listOf(route)
                route is AppRoute.ReciterDetail &&
                    stack.lastOrNull().let {
                        it is AppRoute.ReciterDetail &&
                            it.provider == route.provider &&
                            it.reciterId == route.reciterId
                    } -> stack.dropLast(1) + route
                stack.lastOrNull() == route -> stack
                else -> stack + route
            }
            current.copy(
                stacks = current.stacks + (current.currentTab to nextStack),
                isNowPlayingExpanded = false,
                isQueueOpen = false,
            )
        }
    }
}
