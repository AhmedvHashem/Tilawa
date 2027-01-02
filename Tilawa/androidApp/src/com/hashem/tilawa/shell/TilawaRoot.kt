package com.hashem.tilawa.shell

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.VerticalDivider
import androidx.compose.material3.adaptive.currentWindowAdaptiveInfo
import androidx.compose.material3.adaptive.navigationsuite.NavigationSuiteScaffold
import androidx.compose.material3.adaptive.navigationsuite.NavigationSuiteScaffoldDefaults
import androidx.compose.material3.adaptive.navigationsuite.NavigationSuiteType
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelStore
import androidx.lifecycle.ViewModelStoreOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import com.hashem.tilawa.R
import com.hashem.tilawa.app.AppDependencies
import com.hashem.tilawa.library.newestUnfinished
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.components.SurahActionSheetsHost
import com.hashem.tilawa.features.downloads.DownloadsScreen
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.features.collections.CollectionScreen
import com.hashem.tilawa.features.history.HistoryScreen
import com.hashem.tilawa.features.history.HistoryViewModel
import com.hashem.tilawa.features.home.HomeScreen
import com.hashem.tilawa.features.library.LibraryScreen
import com.hashem.tilawa.features.player.MiniPlayerBar
import com.hashem.tilawa.features.player.NowPlayingScreen
import com.hashem.tilawa.features.reciterdetail.ReciterDetailScreen
import com.hashem.tilawa.features.reciterdetail.ReciterDetailViewModel
import com.hashem.tilawa.features.reciters.RecitersScreen
import com.hashem.tilawa.features.reciters.RecitersViewModel
import com.hashem.tilawa.features.settings.SettingsScreen
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.platform.AppearanceChoice
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.Diagnostics
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.launch

private val SheetSpec = spring<Float>(stiffness = Spring.StiffnessMediumLow)

@Composable
fun TilawaRoot(
    dependencies: AppDependencies,
    router: AppRouter,
    modifier: Modifier = Modifier,
) {
    // Progress, Pause and Cancel live in a notification, which Android 13 and later hide until
    // the listener agrees. Asked when a first transfer starts, and the system stops asking after
    // two refusals.
    val askToNotify = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    val downloading = dependencies.downloads.state.collectAsStateWithLifecycle().value.transfers.isNotEmpty()
    LaunchedEffect(downloading) {
        if (downloading && Build.VERSION.SDK_INT >= 33) askToNotify.launch(Manifest.permission.POST_NOTIFICATIONS)
    }
    CompositionLocalProvider(LocalDownloads provides dependencies.downloads) {
        TilawaRoot(
            catalog = dependencies.catalog,
            history = dependencies.history,
            userLibrary = dependencies.userLibrary,
            nowPlaying = dependencies.nowPlaying,
            surahLengths = dependencies.surahLengths,
            preferences = dependencies.preferences,
            router = router,
            modifier = modifier,
        )
    }
}

@Composable
fun TilawaRoot(
    catalog: Catalog,
    history: ListeningHistory,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    surahLengths: SurahLengths,
    preferences: AppPreferences,
    router: AppRouter,
    modifier: Modifier = Modifier,
) {
    val appearance by preferences.appearance.collectAsStateWithLifecycle()
    val accent by preferences.accent.collectAsStateWithLifecycle()
    val shareDiagnostics by preferences.shareDiagnostics.collectAsStateWithLifecycle()
    val tabletPanel by preferences.tabletPanel.collectAsStateWithLifecycle()
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val routerState by router.state.collectAsStateWithLifecycle()
    val scope = rememberCoroutineScope()
    val activeLocaleTag = LocalConfiguration.current.locales[0]?.toLanguageTag().orEmpty()

    var activeActionRequest by remember { mutableStateOf<SurahActionRequest?>(null) }
    var attemptedRestore by remember { mutableStateOf(false) }

    LaunchedEffect(activeLocaleTag) {
        nowPlaying.refreshPresentation()
    }

    LaunchedEffect(catalog) {
        catalog.load()
    }

    LaunchedEffect(catalogState.isLoaded) {
        if (catalogState.isLoaded && !attemptedRestore) {
            attemptedRestore = true
            if (nowPlaying.state.value.current == null) {
                history.sessions.value.newestUnfinished(catalog)?.let { session ->
                    nowPlaying.restore(session, catalog)
                }
            }
        }
    }

    val recitersViewModel: RecitersViewModel = viewModel(
        key = "reciters-vm",
        factory = RecitersViewModel.factory(catalog),
    )
    val historyViewModel: HistoryViewModel = viewModel(
        key = "history-vm",
        factory = HistoryViewModel.factory(history, catalog),
    )
    val routeStores: RouteViewModelStores = viewModel(key = "route-stores")

    LaunchedEffect(routerState.stacks) {
        val activeEntryIds = routerState.stacks.values
            .asSequence()
            .flatten()
            .filterIsInstance<AppRoute.ReciterDetail>()
            .map { it.entryId }
            .toSet()
        routeStores.retainOnly(activeEntryIds)
    }

    TilawaTheme(appearance = appearance, accent = accent) {
        Surface(
            color = MaterialTheme.colorScheme.background,
            modifier = modifier.fillMaxSize(),
        ) {
            BoxWithConstraints(modifier = Modifier.fillMaxSize()) {
                val isExpandedWidth = maxWidth >= 600.dp
                // A phone in landscape is as wide, but has no height for the tablet's rail and player.
                val isTablet = isExpandedWidth && maxHeight >= 540.dp
                val isTwoPaneTablet = isTablet && maxWidth >= 840.dp
                // A panel open over the phone's player moves beside the controls when a foldable or a window widens.
                LaunchedEffect(isTablet) {
                    val panel = router.state.value.panel
                    if (isTablet && panel != null) {
                        preferences.setTabletPanel(panel)
                        router.setPanel(null)
                    }
                }
                val canPopBack = if (isTablet) {
                    routerState.isNowPlayingExpanded || !routerState.isRailRoot
                } else {
                    routerState.canPopBack
                }
                BackHandler(enabled = activeActionRequest != null || canPopBack) {
                    if (activeActionRequest != null) {
                        activeActionRequest = null
                    } else {
                        router.popBack()
                    }
                }
                val layoutType = if (isExpandedWidth) {
                    NavigationSuiteType.NavigationRail
                } else {
                    NavigationSuiteScaffoldDefaults.calculateFromAdaptiveInfo(currentWindowAdaptiveInfo())
                }
                val isNavigationBar = layoutType == NavigationSuiteType.NavigationBar
                val isDarkTheme = when (appearance) {
                    AppearanceChoice.SYSTEM -> isSystemInDarkTheme()
                    AppearanceChoice.LIGHT -> false
                    AppearanceChoice.DARK -> true
                }
                val showsTwoPaneReciters = isTwoPaneTablet &&
                    routerState.currentTab == AppTab.RECITERS &&
                    (routerState.currentRoute == null || routerState.currentRoute is AppRoute.ReciterDetail)
                val isDarkStage = routerState.isNowPlayingExpanded ||
                    (!showsTwoPaneReciters && routerState.currentRoute is AppRoute.ReciterDetail)
                val view = LocalView.current
                if (!view.isInEditMode) {
                    SideEffect {
                        val activity = view.context.findActivity() ?: return@SideEffect
                        val controller = WindowInsetsControllerCompat(activity.window, view)
                        controller.isAppearanceLightStatusBars = !(isDarkTheme || isDarkStage)
                        controller.isAppearanceLightNavigationBars = !(isDarkTheme || routerState.isNowPlayingExpanded)
                    }
                }

                // Now Playing slides up as a sheet from the mini player: 0 rests on the mini player, 1 shows
                // the player. Taps and Back animate it; drags on either move it with the finger.
                val expansion = remember { Animatable(if (routerState.isNowPlayingExpanded) 1f else 0f) }
                LaunchedEffect(routerState.isNowPlayingExpanded) {
                    expansion.animateTo(if (routerState.isNowPlayingExpanded) 1f else 0f, SheetSpec)
                }
                val isSheetShown by remember { derivedStateOf { expansion.value > 0f } }
                var miniBar by remember { mutableStateOf(Rect.Zero) }
                val sheetTop = WindowInsets.statusBars.union(WindowInsets.displayCutout).getTop(LocalDensity.current)
                val sheetTravel = if (miniBar.height > 0f) miniBar.top - sheetTop else constraints.maxHeight * 0.8f
                val onSheetSwipe: (Float) -> Unit = { delta ->
                    scope.launch { expansion.snapTo((expansion.value - delta / sheetTravel).coerceIn(0f, 1f)) }
                }
                val onSheetSwipeEnd: suspend (Float) -> Unit = { velocity ->
                    val opens = expansion.value > 0.3f || velocity < -1000f
                    if (opens) router.expandNowPlaying() else router.collapseNowPlaying()
                    expansion.animateTo(if (opens) 1f else 0f, SheetSpec)
                }

                Box(modifier = Modifier.fillMaxSize()) {
                    NavigationSuiteScaffold(
                        layoutType = layoutType,
                        containerColor = MaterialTheme.colorScheme.background,
                        navigationSuiteItems = {
                            if (isTablet) {
                                RailPage.entries.forEach { page ->
                                    val (icon, label) = when (page) {
                                        RailPage.HOME -> Icons.Rounded.Home to R.string.nav_home
                                        RailPage.RECITERS -> TilawaIcons.People to R.string.nav_reciters
                                        RailPage.HISTORY -> TilawaIcons.History to R.string.history_title
                                        RailPage.FAVORITES -> Icons.Rounded.Star to R.string.home_favorites
                                        RailPage.DOWNLOADS -> TilawaIcons.Download to R.string.downloads_title
                                        RailPage.COLLECTIONS -> TilawaIcons.LibraryMusic to R.string.library_collections
                                        RailPage.SETTINGS -> Icons.Rounded.Settings to R.string.settings_title
                                    }
                                    item(
                                        selected = routerState.railPage == page,
                                        onClick = { router.openRailPage(page) },
                                        icon = { Icon(icon, contentDescription = null) },
                                        label = { Text(stringResource(label), maxLines = 1) },
                                    )
                                }
                                return@NavigationSuiteScaffold
                            }
                            AppTab.entries.forEach { tab ->
                                val selected = routerState.currentTab == tab
                                val (icon, label) = when (tab) {
                                    AppTab.HOME -> Icons.Rounded.Home to R.string.nav_home
                                    AppTab.RECITERS -> TilawaIcons.People to R.string.nav_reciters
                                    AppTab.LIBRARY -> TilawaIcons.LibraryMusic to R.string.nav_library
                                }
                                item(
                                    selected = selected,
                                    onClick = { router.selectTab(tab) },
                                    icon = { Icon(icon, contentDescription = null) },
                                    label = { Text(stringResource(label)) },
                                )
                            }
                        },
                    ) {
                        val density = LocalDensity.current
                        var miniPlayerHeight by remember { mutableStateOf(78.dp) }
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .let { base ->
                                    if (isNavigationBar) base else base.navigationBarsPadding()
                                },
                        ) {
                            CompositionLocalProvider(LocalMiniPlayerInset provides miniPlayerHeight) {
                                ActiveDestinationContent(
                                    routerState = routerState,
                                    router = router,
                                    catalog = catalog,
                                    history = history,
                                    userLibrary = userLibrary,
                                    nowPlaying = nowPlaying,
                                    surahLengths = surahLengths,
                                    preferences = preferences,
                                    recitersViewModel = recitersViewModel,
                                    historyViewModel = historyViewModel,
                                    routeStores = routeStores,
                                    isExpandedWidth = isExpandedWidth,
                                    isTablet = isTablet,
                                    isTwoPaneTablet = isTwoPaneTablet,
                                    onOpenActions = { activeActionRequest = it },
                                )
                            }

                            Box(
                                contentAlignment = Alignment.BottomCenter,
                                modifier = Modifier
                                    .align(Alignment.BottomCenter)
                                    .fillMaxWidth()
                                    .background(
                                        Brush.verticalGradient(
                                            colors = listOf(
                                                Color.Transparent,
                                                MaterialTheme.colorScheme.background.copy(alpha = 0.88f),
                                            ),
                                        ),
                                    )
                                    .onSizeChanged { size ->
                                        val measured = with(density) { size.height.toDp() }
                                        if (measured > 0.dp) miniPlayerHeight = measured
                                    },
                            ) {
                                // The sheet's copy takes over as soon as Now Playing leaves its resting place.
                                if (!routerState.isNowPlayingExpanded) {
                                    MiniPlayerBar(
                                        nowPlaying = nowPlaying,
                                        onExpand = router::expandNowPlaying,
                                        onSwipe = onSheetSwipe,
                                        onSwipeEnd = onSheetSwipeEnd,
                                        onOpenPanel = if (isTablet) {
                                            { panel ->
                                                preferences.setTabletPanel(panel)
                                                router.expandNowPlaying()
                                            }
                                        } else {
                                            null
                                        },
                                        modifier = Modifier
                                            .onGloballyPositioned { miniBar = it.boundsInRoot() }
                                            .graphicsLayer { alpha = if (expansion.value > 0f) 0f else 1f },
                                    )
                                } else {
                                    // Its place is still measured, for a window that changes size or turns meanwhile.
                                    Spacer(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .height(miniPlayerHeight)
                                            .onGloballyPositioned { miniBar = it.boundsInRoot() },
                                    )
                                }
                            }
                        }
                    }

                    if (isSheetShown || routerState.isNowPlayingExpanded) {
                        NowPlayingScreen(
                            nowPlaying = nowPlaying,
                            userLibrary = userLibrary,
                            surahLengths = surahLengths,
                            preferences = preferences,
                            expansion = expansion,
                            miniBar = miniBar,
                            sheetTravel = sheetTravel,
                            isTablet = isTablet,
                            panel = if (isTablet) tabletPanel else routerState.panel,
                            onPanelChange = if (isTablet) preferences::setTabletPanel else router::setPanel,
                            onExpand = router::expandNowPlaying,
                            onCollapse = router::collapseNowPlaying,
                            onBarSwipe = onSheetSwipe,
                            onBarSwipeEnd = onSheetSwipeEnd,
                            onOpenReciter = router::openReciter,
                            onOpenRecording = router::openRecording,
                            onOpenActions = { activeActionRequest = it },
                        )
                    }

                    SurahActionSheetsHost(
                        request = activeActionRequest,
                        catalog = catalog,
                        userLibrary = userLibrary,
                        onDismiss = { activeActionRequest = null },
                        onNewCollection = { recording -> router.showNewCollection(addingRecording = recording) },
                        onOpenStorage = { router.openSettings(asRoot = isTablet) },
                    )

                    routerState.namingDialog?.let { naming ->
                        CollectionNamingDialog(
                            naming = naming,
                            onDismiss = router::dismissNamingDialog,
                            onConfirm = { enteredName ->
                                router.dismissNamingDialog()
                                if (naming.collectionId != null) {
                                    userLibrary.rename(naming.collectionId, enteredName)
                                } else {
                                    scope.launch {
                                        val created = userLibrary.create(
                                            named = enteredName,
                                            addingRecording = naming.addingRecording,
                                        ) ?: return@launch
                                        if (naming.addingRecording == null) {
                                            router.openCollection(created.id, asRoot = isTablet)
                                        }
                                    }
                                }
                            },
                        )
                    }

                    if (Diagnostics.isAvailable && shareDiagnostics == null) {
                        AlertDialog(
                            onDismissRequest = { preferences.setShareDiagnostics(false) },
                            title = { Text(stringResource(R.string.settings_consent_title)) },
                            text = { Text(stringResource(R.string.settings_consent_message)) },
                            confirmButton = {
                                TextButton(onClick = { preferences.setShareDiagnostics(true) }) {
                                    Text(stringResource(R.string.settings_consent_share))
                                }
                            },
                            dismissButton = {
                                TextButton(onClick = { preferences.setShareDiagnostics(false) }) {
                                    Text(stringResource(R.string.settings_consent_dont_share))
                                }
                            },
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun ActiveDestinationContent(
    routerState: RouterState,
    router: AppRouter,
    catalog: Catalog,
    history: ListeningHistory,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    surahLengths: SurahLengths,
    preferences: AppPreferences,
    recitersViewModel: RecitersViewModel,
    historyViewModel: HistoryViewModel,
    routeStores: RouteViewModelStores,
    isExpandedWidth: Boolean,
    isTablet: Boolean,
    isTwoPaneTablet: Boolean,
    onOpenActions: (SurahActionRequest) -> Unit,
) {
    val route = routerState.currentRoute

    // Two panes on a wide tablet. The list has the whole width until a reciter is chosen.
    if (isTwoPaneTablet &&
        routerState.currentTab == AppTab.RECITERS &&
        (route == null || route is AppRoute.ReciterDetail)
    ) {
        val activeDetail: AppRoute.ReciterDetail? = route
        Row(modifier = Modifier.fillMaxSize()) {
            RecitersScreen(
                viewModel = recitersViewModel,
                catalog = catalog,
                userLibrary = userLibrary,
                focusSearchToken = routerState.focusRecitersSearchToken,
                selectedReciterKey = activeDetail?.let { CatalogKey(it.provider, it.reciterId) },
                onOpenReciter = { reciter, edition ->
                    if (edition != null) {
                        router.openRecording(reciter.provider, reciter.id, edition.id, replaceDetail = true)
                    } else {
                        router.openReciter(reciter.provider, reciter.id, replaceDetail = true)
                    }
                },
                onPlayEdition = { edition ->
                    val queue = catalog.queue(edition)
                    if (queue.isNotEmpty()) nowPlaying.play(queue)
                },
                modifier = Modifier.weight(0.42f),
            )
            if (activeDetail != null) {
                VerticalDivider(color = MaterialTheme.colorScheme.outlineVariant.copy(alpha = 0.5f))
                Box(modifier = Modifier.weight(0.58f)) {
                    key(activeDetail.entryId) {
                        val entryOwner = routeStores.ownerFor(activeDetail.entryId)
                        val detailVm: ReciterDetailViewModel = viewModel(
                            viewModelStoreOwner = entryOwner,
                            key = "reciter-${activeDetail.entryId}",
                            factory = ReciterDetailViewModel.factory(
                                provider = activeDetail.provider,
                                reciterId = activeDetail.reciterId,
                                catalog = catalog,
                                initialEditionId = activeDetail.initialEditionId,
                                initialChapterId = activeDetail.initialChapterId,
                            ),
                        )
                        ReciterDetailScreen(
                            viewModel = detailVm,
                            catalog = catalog,
                            userLibrary = userLibrary,
                            nowPlaying = nowPlaying,
                            surahLengths = surahLengths,
                            onBack = { router.popBack() },
                            onOpenActions = onOpenActions,
                            showBackButton = false,
                        )
                    }
                }
            }
        }
        return
    }

    // Two panes on a wide tablet: the collections and the chosen one, or the first.
    if (isTwoPaneTablet && routerState.isCollectionsPage) {
        val collections by userLibrary.collections.collectAsStateWithLifecycle()
        val collectionId = (route as? AppRoute.Collection)?.collectionId ?: collections.getOrNull(1)?.id
        Row(modifier = Modifier.fillMaxSize()) {
            LibraryScreen(
                catalog = catalog,
                history = history,
                userLibrary = userLibrary,
                collectionsOnly = true,
                selectedCollectionId = collectionId,
                onOpenCollection = { router.openCollection(it, asRoot = true) },
                onNewCollection = { router.showNewCollection() },
                modifier = Modifier.weight(0.36f),
            )
            VerticalDivider(color = MaterialTheme.colorScheme.outlineVariant.copy(alpha = 0.5f))
            Box(modifier = Modifier.weight(0.64f)) {
                if (collectionId != null) {
                    key(collectionId) {
                        CollectionScreen(
                            collectionId = collectionId,
                            catalog = catalog,
                            userLibrary = userLibrary,
                            nowPlaying = nowPlaying,
                            surahLengths = surahLengths,
                            onBack = { router.popBack() },
                            onRenameCollection = router::showRenameCollection,
                            onDeletedCollection = { deletedId ->
                                router.removeCollectionRoutes(deletedId)
                            },
                            onOpenReciter = router::openReciter,
                            onOpenRecording = router::openRecording,
                            onOpenActions = onOpenActions,
                            showBackButton = false,
                        )
                    }
                } else {
                    StateMessage(
                        icon = TilawaIcons.LibraryMusic,
                        title = stringResource(R.string.library_no_collections_title),
                        message = stringResource(R.string.library_no_collections_message),
                        modifier = Modifier.fillMaxSize(),
                    )
                }
            }
        }
        return
    }

    val showsBackButton = !isTablet || !routerState.isRailRoot
    when (route) {
        null -> {
            when (routerState.currentTab) {
                AppTab.HOME -> HomeScreen(
                    catalog = catalog,
                    history = history,
                    userLibrary = userLibrary,
                    nowPlaying = nowPlaying,
                    surahLengths = surahLengths,
                    isExpandedWidth = isExpandedWidth,
                    onOpenHistory = { router.openHistory(asRoot = isTablet) },
                    onOpenFavorites = { router.openFavorites(asRoot = isTablet) },
                    onSeeAllReciters = { router.openRecitersCatalog(focusSearch = false) },
                    onOpenReciter = router::openReciter,
                    onOpenRecording = router::openRecording,
                    onOpenActions = onOpenActions,
                )

                AppTab.RECITERS -> RecitersScreen(
                    viewModel = recitersViewModel,
                    catalog = catalog,
                    userLibrary = userLibrary,
                    focusSearchToken = routerState.focusRecitersSearchToken,
                    onOpenReciter = { reciter, edition ->
                        if (edition != null) {
                            router.openRecording(reciter.provider, reciter.id, edition.id)
                        } else {
                            router.openReciter(reciter.provider, reciter.id)
                        }
                    },
                    onPlayEdition = { edition ->
                        val queue = catalog.queue(edition)
                        if (queue.isNotEmpty()) nowPlaying.play(queue)
                    },
                )

                AppTab.LIBRARY -> LibraryScreen(
                    catalog = catalog,
                    history = history,
                    userLibrary = userLibrary,
                    collectionsOnly = isTablet,
                    onOpenHistory = { router.openHistory() },
                    onOpenFavorites = { router.openFavorites() },
                    onOpenCollection = { router.openCollection(it) },
                    onNewCollection = { router.showNewCollection() },
                    onOpenSettings = { router.openSettings() },
                    onOpenDownloads = { router.openDownloads() },
                )
            }
        }

        is AppRoute.ReciterDetail -> {
            key(route.entryId) {
                val entryOwner = routeStores.ownerFor(route.entryId)
                val detailVm: ReciterDetailViewModel = viewModel(
                    viewModelStoreOwner = entryOwner,
                    key = "reciter-${route.entryId}",
                    factory = ReciterDetailViewModel.factory(
                        provider = route.provider,
                        reciterId = route.reciterId,
                        catalog = catalog,
                        initialEditionId = route.initialEditionId,
                        initialChapterId = route.initialChapterId,
                    ),
                )
                ReciterDetailScreen(
                    viewModel = detailVm,
                    catalog = catalog,
                    userLibrary = userLibrary,
                    nowPlaying = nowPlaying,
                    surahLengths = surahLengths,
                    onBack = { router.popBack() },
                    onOpenActions = onOpenActions,
                )
            }
        }

        is AppRoute.History -> HistoryScreen(
            viewModel = historyViewModel,
            history = history,
            catalog = catalog,
            userLibrary = userLibrary,
            nowPlaying = nowPlaying,
            onBack = { router.popBack() },
            onOpenReciter = router::openReciter,
            onOpenRecording = router::openRecording,
            onOpenActions = onOpenActions,
            showBackButton = showsBackButton,
        )

        is AppRoute.Collection -> key(route.collectionId) {
            CollectionScreen(
                collectionId = route.collectionId,
                catalog = catalog,
                userLibrary = userLibrary,
                nowPlaying = nowPlaying,
                surahLengths = surahLengths,
                onBack = { router.popBack() },
                onRenameCollection = router::showRenameCollection,
                onDeletedCollection = { deletedId ->
                    router.removeCollectionRoutes(deletedId)
                },
                onOpenReciter = router::openReciter,
                onOpenRecording = router::openRecording,
                onOpenActions = onOpenActions,
                showBackButton = showsBackButton,
            )
        }

        is AppRoute.Settings -> SettingsScreen(
            preferences = preferences,
            onBack = { router.popBack() },
            onAccentChanged = nowPlaying::refreshPresentation,
            onOpenDownloads = { router.openDownloads(asRoot = isTablet) },
            showBackButton = showsBackButton,
        )

        is AppRoute.Downloads -> DownloadsScreen(
            catalog = catalog,
            nowPlaying = nowPlaying,
            onBack = { router.popBack() },
            onOpenSettings = { router.openSettings(asRoot = isTablet) },
            onBrowse = { router.openRecitersCatalog() },
            onOpenActions = onOpenActions,
            showBackButton = showsBackButton,
        )
    }
}

@Composable
private fun CollectionNamingDialog(
    naming: CollectionNamingState,
    onDismiss: () -> Unit,
    onConfirm: (String) -> Unit,
) {
    var name by remember(naming) { mutableStateOf(naming.initialName) }
    val isCreating = naming.collectionId == null
    AlertDialog(
        onDismissRequest = onDismiss,
        title = {
            Text(
                stringResource(
                    if (isCreating) R.string.library_new_collection else R.string.library_rename_collection
                )
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                if (isCreating) {
                    Text(
                        text = stringResource(R.string.library_new_collection_message),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
                OutlinedTextField(
                    value = name,
                    onValueChange = { name = it },
                    singleLine = true,
                    label = { Text(stringResource(R.string.library_collection_name)) },
                )
            }
        },
        confirmButton = {
            TextButton(
                enabled = name.trim().isNotEmpty(),
                onClick = { onConfirm(name) },
            ) {
                Text(stringResource(if (isCreating) R.string.action_create else R.string.action_rename))
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.action_cancel))
            }
        },
    )
}

internal class RouteViewModelStores : ViewModel() {
    private val owners = LinkedHashMap<Long, EntryViewModelStoreOwner>()

    fun ownerFor(entryId: Long): ViewModelStoreOwner =
        owners.getOrPut(entryId) { EntryViewModelStoreOwner() }

    fun retainOnly(activeIds: Set<Long>) {
        val iterator = owners.entries.iterator()
        while (iterator.hasNext()) {
            val (id, owner) = iterator.next()
            if (id !in activeIds) {
                owner.clear()
                iterator.remove()
            }
        }
    }

    override fun onCleared() {
        owners.values.forEach { it.clear() }
        owners.clear()
    }

    private class EntryViewModelStoreOwner : ViewModelStoreOwner {
        override val viewModelStore: ViewModelStore = ViewModelStore()
        fun clear() = viewModelStore.clear()
    }
}

private tailrec fun Context.findActivity(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.findActivity()
    else -> null
}
