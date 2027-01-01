package com.hashem.tilawa.features.reciters

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.SkeletonReciterGrid
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.localizedMessage
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.Riwayah
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.StyleOption
import com.hashem.tilawa.library.UserLibrary

private enum class FilterMenuPage { MAIN, MORE_RIWAYAT, MORE_STYLES }

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RecitersScreen(
    viewModel: RecitersViewModel,
    catalog: Catalog,
    userLibrary: UserLibrary,
    focusSearchToken: Int,
    onOpenReciter: (Reciter, RecitationEdition?) -> Unit,
    onPlayEdition: (RecitationEdition) -> Unit,
    selectedReciterKey: CatalogKey? = null,
    modifier: Modifier = Modifier,
) {
    val uiState by viewModel.uiState.collectAsStateWithLifecycle()
    val filters by viewModel.filters.collectAsStateWithLifecycle()
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val context = LocalContext.current

    var showFilterMenu by remember { mutableStateOf(false) }
    var filterMenuPage by remember { mutableStateOf(FilterMenuPage.MAIN) }
    val searchFocusRequester = remember { FocusRequester() }
    val bottomInset = LocalMiniPlayerInset.current

    LaunchedEffect(focusSearchToken) {
        if (focusSearchToken > 0) {
            try {
                searchFocusRequester.requestFocus()
            } catch (_: Exception) {
            }
        }
    }

    // Track favorites reactively via collections
    val favoriteReciterKeys = remember(collections) {
        userLibrary.favorites.reciters.mapTo(HashSet()) { CatalogKey(it.provider, it.reciterId) }
    }

    val gridState = rememberLazyGridState()
    val usesGrid = uiState is RecitersUiState.Content || uiState is RecitersUiState.NoResults
    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = gridState,
        canScroll = { usesGrid && (gridState.canScrollForward || gridState.canScrollBackward) },
    )

    LaunchedEffect(usesGrid) {
        if (!usesGrid) {
            scrollBehavior.state.heightOffset = 0f
            scrollBehavior.state.contentOffset = 0f
        }
    }

    val searchHint = if (catalogState.isLoaded && catalogState.reciters.isNotEmpty()) {
        stringResource(
            R.string.reciters_search_placeholder,
            formatNumber(catalogState.reciters.size, isArabic),
        )
    } else {
        stringResource(R.string.reciters_search_default)
    }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            val barAlpha = 1f - scrollBehavior.state.collapsedFraction
            CenterAlignedTopAppBar(
                title = { Text(stringResource(R.string.nav_reciters)) },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = MaterialTheme.colorScheme.background.copy(alpha = barAlpha),
                    scrolledContainerColor = MaterialTheme.colorScheme.surfaceContainer.copy(alpha = barAlpha),
                ),
                actions = {
                    Box {
                        IconButton(onClick = {
                            filterMenuPage = FilterMenuPage.MAIN
                            showFilterMenu = true
                        }) {
                            Box {
                                Icon(
                                    imageVector = TilawaIcons.FilterList,
                                    contentDescription = stringResource(R.string.action_filter),
                                )
                                if (filters.isFiltering) {
                                    Box(
                                        modifier = Modifier
                                            .align(Alignment.TopEnd)
                                            .size(8.dp)
                                            .clip(CircleShape)
                                            .background(MaterialTheme.colorScheme.onSurface),
                                    )
                                }
                            }
                        }

                        RecitersFilterMenu(
                            expanded = showFilterMenu,
                            page = filterMenuPage,
                            onChangePage = { filterMenuPage = it },
                            onDismiss = { showFilterMenu = false },
                            filters = filters,
                            filterRiwayat = catalogState.filterRiwayat,
                            moreRiwayat = catalogState.moreRiwayat,
                            filterStyles = catalogState.filterStyles,
                            moreStyles = catalogState.moreStyles,
                            onSelectRiwayah = viewModel::selectRiwayah,
                            onSelectStyle = viewModel::selectStyle,
                            onToggleSync = viewModel::toggleSyncOnly,
                            onClear = viewModel::clearFilters,
                        )
                    }
                },
                scrollBehavior = scrollBehavior,
            )
        },
        modifier = modifier
            .fillMaxSize()
            .nestedScroll(scrollBehavior.nestedScrollConnection),
    ) { innerPadding ->
        Box(modifier = Modifier.fillMaxSize()) {
            when (val state = uiState) {
                is RecitersUiState.Loading -> {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .padding(top = innerPadding.calculateTopPadding()),
                    ) {
                        RecitersSearchField(
                            query = filters.query,
                            placeholder = searchHint,
                            onQueryChange = viewModel::setQuery,
                            focusRequester = searchFocusRequester,
                            modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
                        )
                        Spacer(modifier = Modifier.height(8.dp))
                        SkeletonReciterGrid(
                            modifier = Modifier
                                .weight(1f)
                                .padding(bottom = bottomInset),
                        )
                    }
                }

                is RecitersUiState.Error -> {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .padding(top = innerPadding.calculateTopPadding()),
                    ) {
                        RecitersSearchField(
                            query = filters.query,
                            placeholder = searchHint,
                            onQueryChange = viewModel::setQuery,
                            focusRequester = searchFocusRequester,
                            modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
                        )
                        StateMessage(
                            icon = TilawaIcons.CloudOff,
                            title = stringResource(R.string.catalog_error_title),
                            message = state.failure?.localizedMessage(context)
                                ?: stringResource(R.string.catalog_error_message),
                            actionLabel = stringResource(R.string.action_try_again),
                            onAction = viewModel::retryLoad,
                            modifier = Modifier
                                .weight(1f)
                                .padding(bottom = bottomInset),
                        )
                    }
                }

                is RecitersUiState.Empty -> {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .padding(top = innerPadding.calculateTopPadding()),
                    ) {
                        RecitersSearchField(
                            query = filters.query,
                            placeholder = searchHint,
                            onQueryChange = viewModel::setQuery,
                            focusRequester = searchFocusRequester,
                            modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
                        )
                        StateMessage(
                            icon = TilawaIcons.PersonSearch,
                            title = stringResource(R.string.reciters_empty_title),
                            message = stringResource(R.string.reciters_empty_message),
                            modifier = Modifier
                                .weight(1f)
                                .padding(bottom = bottomInset),
                        )
                    }
                }

                is RecitersUiState.NoResults,
                is RecitersUiState.Content -> {
                    LazyVerticalGrid(
                        state = gridState,
                        columns = GridCells.Adaptive(minSize = 160.dp),
                        contentPadding = PaddingValues(
                            start = 16.dp,
                            end = 16.dp,
                            top = innerPadding.calculateTopPadding() + 4.dp,
                            bottom = 20.dp + bottomInset,
                        ),
                        horizontalArrangement = Arrangement.spacedBy(12.dp),
                        verticalArrangement = Arrangement.spacedBy(12.dp),
                        modifier = Modifier.fillMaxSize(),
                    ) {
                        item(
                            key = "search-field",
                            span = { GridItemSpan(maxLineSpan) },
                        ) {
                            RecitersSearchField(
                                query = filters.query,
                                placeholder = searchHint,
                                onQueryChange = viewModel::setQuery,
                                focusRequester = searchFocusRequester,
                            )
                        }

                        if (state is RecitersUiState.NoResults) {
                            item(
                                key = "no-results",
                                span = { GridItemSpan(maxLineSpan) },
                            ) {
                                val canClear = state.isFiltering || state.query.isNotEmpty()
                                StateMessage(
                                    icon = Icons.Rounded.Search,
                                    title = stringResource(R.string.reciters_no_match_title),
                                    message = stringResource(R.string.reciters_no_match_message),
                                    actionLabel = if (canClear) {
                                        stringResource(
                                            if (state.isFiltering) R.string.reciters_clear_filters else R.string.action_clear
                                        )
                                    } else {
                                        null
                                    },
                                    onAction = if (canClear) viewModel::clearAll else null,
                                )
                            }
                        } else if (state is RecitersUiState.Content) {
                            item(
                                key = "filter-summary",
                                span = { GridItemSpan(maxLineSpan) },
                            ) {
                                val summary = filterSummaryText(
                                    filters = filters,
                                    allRiwayat = catalogState.filterRiwayat + catalogState.moreRiwayat,
                                    allStyles = catalogState.filterStyles + catalogState.moreStyles,
                                    isArabic = isArabic,
                                )
                                val countText = if (state.reciters.size == state.totalCount) {
                                    pluralStringResource(
                                        R.plurals.reciter_count,
                                        state.totalCount,
                                        formatNumber(state.totalCount, isArabic),
                                    )
                                } else {
                                    stringResource(
                                        R.string.player_time_of,
                                        formatNumber(state.reciters.size, isArabic),
                                        formatNumber(state.totalCount, isArabic),
                                    )
                                }

                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .padding(start = 4.dp, top = 2.dp),
                                ) {
                                    Text(
                                        text = summary,
                                        style = MaterialTheme.typography.bodySmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.weight(1f),
                                    )
                                    if (filters.isFiltering || filters.query.isNotEmpty()) {
                                        TextButton(
                                            onClick = viewModel::clearAll,
                                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 0.dp),
                                        ) {
                                            Text(
                                                text = stringResource(R.string.action_clear),
                                                style = MaterialTheme.typography.labelMedium,
                                            )
                                        }
                                    }
                                    Spacer(modifier = Modifier.width(4.dp))
                                    Text(
                                        text = countText,
                                        style = MaterialTheme.typography.bodySmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        modifier = Modifier.padding(end = 4.dp),
                                    )
                                }
                            }

                            items(
                                items = state.reciters,
                                key = { "${it.provider}:${it.id}" },
                            ) { reciter ->
                                val resolved = if (state.isFiltering) {
                                    state.filteredEditions[CatalogKey(reciter.provider, reciter.id)]
                                } else {
                                    catalog.preferredEdition(reciter)
                                }
                                ReciterCard(
                                    reciter = reciter,
                                    catalog = catalog,
                                    stylesSummary = catalog.styles(reciter, isArabic),
                                    hasSync = catalog.hasSync(reciter),
                                    isFavorite = favoriteReciterKeys.contains(CatalogKey(reciter.provider, reciter.id)),
                                    resolvedEdition = resolved,
                                    isSelected = selectedReciterKey == CatalogKey(reciter.provider, reciter.id),
                                    onOpen = {
                                        val openEdition = if (state.isFiltering) {
                                            state.filteredEditions[CatalogKey(reciter.provider, reciter.id)]
                                        } else {
                                            null
                                        }
                                        onOpenReciter(reciter, openEdition)
                                    },
                                    onPlay = resolved?.let { edition -> { onPlayEdition(edition) } },
                                    onToggleFavorite = { userLibrary.toggleFavorite(reciter) },
                                )
                            }
                        }
                    }
                }
            }

            StatusBarProtection(modifier = Modifier.align(Alignment.TopCenter))
        }
    }
}

@Composable
private fun RecitersSearchField(
    query: String,
    placeholder: String,
    onQueryChange: (String) -> Unit,
    focusRequester: FocusRequester,
    modifier: Modifier = Modifier,
) {
    Surface(
        shape = RoundedCornerShape(28.dp),
        color = MaterialTheme.colorScheme.surfaceContainerHigh,
        modifier = modifier
            .fillMaxWidth()
            .heightIn(min = 52.dp),
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp),
        ) {
            Icon(
                imageVector = Icons.Rounded.Search,
                contentDescription = null,
                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(20.dp),
            )
            Box(
                contentAlignment = Alignment.CenterStart,
                modifier = Modifier.weight(1f),
            ) {
                if (query.isEmpty()) {
                    Text(
                        text = placeholder,
                        style = MaterialTheme.typography.bodyLarge,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                }
                BasicTextField(
                    value = query,
                    onValueChange = onQueryChange,
                    singleLine = true,
                    textStyle = MaterialTheme.typography.bodyLarge.copy(
                        color = MaterialTheme.colorScheme.onSurface,
                    ),
                    cursorBrush = SolidColor(MaterialTheme.colorScheme.primary),
                    modifier = Modifier
                        .fillMaxWidth()
                        .focusRequester(focusRequester),
                )
            }
            if (query.isNotEmpty()) {
                IconButton(onClick = { onQueryChange("") }) {
                    Icon(
                        imageVector = Icons.Rounded.Close,
                        contentDescription = stringResource(R.string.action_clear),
                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }
    }
}

@Composable
private fun RecitersFilterMenu(
    expanded: Boolean,
    page: FilterMenuPage,
    onChangePage: (FilterMenuPage) -> Unit,
    onDismiss: () -> Unit,
    filters: RecitersFilterState,
    filterRiwayat: List<Riwayah>,
    moreRiwayat: List<Riwayah>,
    filterStyles: List<StyleOption>,
    moreStyles: List<StyleOption>,
    onSelectRiwayah: (Int?) -> Unit,
    onSelectStyle: (String?) -> Unit,
    onToggleSync: () -> Unit,
    onClear: () -> Unit,
) {
    val isArabic = isArabicUi()
    DropdownMenu(
        expanded = expanded,
        onDismissRequest = onDismiss,
    ) {
        when (page) {
            FilterMenuPage.MAIN -> {
                DropdownMenuItem(
                    text = { Text(stringResource(R.string.reciters_all_riwayat)) },
                    leadingIcon = {
                        if (filters.selectedRiwayahId == null) {
                            Icon(Icons.Rounded.Check, contentDescription = null)
                        }
                    },
                    onClick = {
                        onSelectRiwayah(null)
                        onDismiss()
                    },
                )
                filterRiwayat.forEach { riwayah ->
                    val id = riwayah.id
                    DropdownMenuItem(
                        text = { Text(riwayah.displayName(isArabic)) },
                        leadingIcon = {
                            if (id != null && filters.selectedRiwayahId == id) {
                                Icon(Icons.Rounded.Check, contentDescription = null)
                            }
                        },
                        onClick = {
                            onSelectRiwayah(id)
                            onDismiss()
                        },
                    )
                }
                if (moreRiwayat.isNotEmpty()) {
                    DropdownMenuItem(
                        text = { Text(stringResource(R.string.reciters_more_riwayat)) },
                        trailingIcon = {
                            Icon(Icons.AutoMirrored.Rounded.KeyboardArrowRight, contentDescription = null)
                        },
                        onClick = { onChangePage(FilterMenuPage.MORE_RIWAYAT) },
                    )
                }

                HorizontalDivider()

                DropdownMenuItem(
                    text = { Text(stringResource(R.string.reciters_all_recordings)) },
                    leadingIcon = {
                        if (filters.selectedStyle == null) {
                            Icon(Icons.Rounded.Check, contentDescription = null)
                        }
                    },
                    onClick = {
                        onSelectStyle(null)
                        onDismiss()
                    },
                )
                filterStyles.forEach { style ->
                    DropdownMenuItem(
                        text = { Text(style.displayName(isArabic)) },
                        leadingIcon = {
                            if (filters.selectedStyle == style.canonicalStyle) {
                                Icon(Icons.Rounded.Check, contentDescription = null)
                            }
                        },
                        onClick = {
                            onSelectStyle(style.canonicalStyle)
                            onDismiss()
                        },
                    )
                }
                if (moreStyles.isNotEmpty()) {
                    DropdownMenuItem(
                        text = { Text(stringResource(R.string.reciters_more_recordings)) },
                        trailingIcon = {
                            Icon(Icons.AutoMirrored.Rounded.KeyboardArrowRight, contentDescription = null)
                        },
                        onClick = { onChangePage(FilterMenuPage.MORE_STYLES) },
                    )
                }

                HorizontalDivider()

                DropdownMenuItem(
                    text = { Text(stringResource(R.string.reciters_verse_sync_only)) },
                    leadingIcon = {
                        Icon(
                            if (filters.syncOnly) Icons.Rounded.Check else TilawaIcons.GraphicEq,
                            contentDescription = null,
                        )
                    },
                    onClick = {
                        onToggleSync()
                        onDismiss()
                    },
                )

                if (filters.isFiltering) {
                    HorizontalDivider()
                    DropdownMenuItem(
                        text = {
                            Text(
                                text = stringResource(R.string.reciters_clear_filters),
                                color = MaterialTheme.colorScheme.primary,
                                fontWeight = FontWeight.Medium,
                            )
                        },
                        onClick = {
                            onClear()
                            onDismiss()
                        },
                    )
                }
            }

            FilterMenuPage.MORE_RIWAYAT -> {
                DropdownMenuItem(
                    text = { Text(stringResource(R.string.reciters_more_riwayat), fontWeight = FontWeight.SemiBold) },
                    leadingIcon = { Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = null) },
                    onClick = { onChangePage(FilterMenuPage.MAIN) },
                )
                HorizontalDivider()
                moreRiwayat.forEach { riwayah ->
                    val id = riwayah.id
                    DropdownMenuItem(
                        text = { Text(riwayah.displayName(isArabic)) },
                        leadingIcon = {
                            if (id != null && filters.selectedRiwayahId == id) {
                                Icon(Icons.Rounded.Check, contentDescription = null)
                            }
                        },
                        onClick = {
                            onSelectRiwayah(id)
                            onDismiss()
                        },
                    )
                }
            }

            FilterMenuPage.MORE_STYLES -> {
                DropdownMenuItem(
                    text = { Text(stringResource(R.string.reciters_more_recordings), fontWeight = FontWeight.SemiBold) },
                    leadingIcon = { Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = null) },
                    onClick = { onChangePage(FilterMenuPage.MAIN) },
                )
                HorizontalDivider()
                moreStyles.forEach { style ->
                    DropdownMenuItem(
                        text = { Text(style.displayName(isArabic)) },
                        leadingIcon = {
                            if (filters.selectedStyle == style.canonicalStyle) {
                                Icon(Icons.Rounded.Check, contentDescription = null)
                            }
                        },
                        onClick = {
                            onSelectStyle(style.canonicalStyle)
                            onDismiss()
                        },
                    )
                }
            }
        }
    }
}

@Composable
private fun filterSummaryText(
    filters: RecitersFilterState,
    allRiwayat: List<Riwayah>,
    allStyles: List<StyleOption>,
    isArabic: Boolean,
): String {
    val riwayahLabel = filters.selectedRiwayahId?.let { id ->
        allRiwayat.firstOrNull { it.id == id }?.displayName(isArabic)
    } ?: stringResource(R.string.reciters_all_riwayat)

    val styleLabel = filters.selectedStyle?.let { canonical ->
        allStyles.firstOrNull { it.canonicalStyle == canonical }?.displayName(isArabic) ?: canonical
    } ?: stringResource(R.string.reciters_all_recordings)

    val parts = mutableListOf(riwayahLabel, styleLabel)
    if (filters.syncOnly) {
        parts += stringResource(R.string.reciter_verse_sync)
    }
    return parts.joinToString(" · ")
}
