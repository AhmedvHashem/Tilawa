package com.hashem.tilawa.shell

import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.platform.NowPlayingPanel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

enum class AppTab { HOME, RECITERS, LIBRARY }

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
    data object Downloads : AppRoute
}

/** The pages a tablet's rail opens. The phone's Library tab lists the last five. */
enum class RailPage { HOME, RECITERS, HISTORY, FAVORITES, DOWNLOADS, COLLECTIONS, SETTINGS }

data class CollectionNamingState(
    val collectionId: String? = null,
    val addingRecording: SurahRecording? = null,
    val initialName: String = "",
)

data class RouterState(
    val currentTab: AppTab = AppTab.HOME,
    val stacks: Map<AppTab, List<AppRoute>> = AppTab.entries.associateWith { emptyList() },
    val isNowPlayingExpanded: Boolean = false,
    /** The queue or the reader, open over the phone's player. One at a time. */
    val panel: NowPlayingPanel? = null,
    val namingDialog: CollectionNamingState? = null,
    val focusRecitersSearchToken: Int = 0,
) {
    val currentStack: List<AppRoute>
        get() = stacks[currentTab].orEmpty()

    val currentRoute: AppRoute?
        get() = currentStack.lastOrNull()

    val canPopBack: Boolean
        get() = panel != null || isNowPlayingExpanded || currentStack.isNotEmpty()

    /** The rail page this state belongs to: the page itself, or the one that led to it. */
    val railPage: RailPage
        get() = when (currentTab) {
            AppTab.HOME -> RailPage.HOME
            AppTab.RECITERS -> RailPage.RECITERS
            AppTab.LIBRARY -> when (val root = currentStack.firstOrNull()) {
                is AppRoute.History -> RailPage.HISTORY
                is AppRoute.Downloads -> RailPage.DOWNLOADS
                is AppRoute.Settings -> RailPage.SETTINGS
                is AppRoute.Collection ->
                    if (root.collectionId == RecitationCollection.FAVORITES_ID) RailPage.FAVORITES else RailPage.COLLECTIONS
                else -> RailPage.COLLECTIONS
            }
        }

    /** Whether the page on screen is one the rail opened, so a tablet has nothing to go back to. */
    val isRailRoot: Boolean
        get() = currentStack.isEmpty() ||
            (currentTab == AppTab.LIBRARY && currentStack.size == 1 && railPage != RailPage.COLLECTIONS)

    /** Whether the collections are on screen, and not a page opened from one of them. */
    val isCollectionsPage: Boolean
        get() = railPage == RailPage.COLLECTIONS &&
            (currentStack.isEmpty() || currentStack.singleOrNull() is AppRoute.Collection)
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
                    panel = null,
                )
            } else {
                current.copy(
                    currentTab = tab,
                    isNowPlayingExpanded = false,
                    panel = null,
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
                panel = null,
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

    fun openRailPage(page: RailPage) {
        when (page) {
            RailPage.HOME -> selectTab(AppTab.HOME)
            RailPage.RECITERS -> selectTab(AppTab.RECITERS)
            RailPage.HISTORY -> openHistory(asRoot = true)
            RailPage.FAVORITES -> openFavorites(asRoot = true)
            RailPage.DOWNLOADS -> openDownloads(asRoot = true)
            RailPage.COLLECTIONS -> showLibrary(emptyList())
            RailPage.SETTINGS -> openSettings(asRoot = true)
        }
    }

    // On a tablet these pages are their own roots in the rail; on a phone they open over the current page.

    fun openHistory(asRoot: Boolean = false) = open(AppRoute.History, asRoot)

    fun openFavorites(asRoot: Boolean = false) = openCollection(RecitationCollection.FAVORITES_ID, asRoot)

    fun openCollection(collectionId: String, asRoot: Boolean = false) = open(AppRoute.Collection(collectionId), asRoot)

    fun openDownloads(asRoot: Boolean = false) = open(AppRoute.Downloads, asRoot)

    fun openSettings(asRoot: Boolean = false) = open(AppRoute.Settings, asRoot)

    private fun open(route: AppRoute, asRoot: Boolean) {
        if (asRoot) showLibrary(listOf(route)) else push(route)
    }

    private fun showLibrary(stack: List<AppRoute>) {
        _state.update { current ->
            current.copy(
                currentTab = AppTab.LIBRARY,
                stacks = current.stacks + (AppTab.LIBRARY to stack),
                isNowPlayingExpanded = false,
                panel = null,
            )
        }
    }

    fun expandNowPlaying() {
        _state.update { it.copy(isNowPlayingExpanded = true) }
    }

    fun collapseNowPlaying() {
        _state.update { it.copy(isNowPlayingExpanded = false, panel = null) }
    }

    fun setPanel(panel: NowPlayingPanel?) {
        _state.update { it.copy(panel = panel) }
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
                current.panel != null -> {
                    handled = true
                    current.copy(panel = null)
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
    ) {
        _state.update { current ->
            val stack = current.currentStack
            val nextStack = when {
                replaceMatchingDetail && route is AppRoute.ReciterDetail && stack.lastOrNull() is AppRoute.ReciterDetail ->
                    stack.dropLast(1) + route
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
                panel = null,
            )
        }
    }
}
