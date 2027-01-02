package com.hashem.tilawa.features.library

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import kotlinx.coroutines.launch

/**
 * History, Favorites, Downloads and the listener's collections. A tablet's rail already lists the first three and
 * Settings, so there this screen is Collections alone.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LibraryScreen(
    catalog: Catalog,
    history: ListeningHistory,
    userLibrary: UserLibrary,
    onOpenCollection: (String) -> Unit,
    onNewCollection: () -> Unit,
    onOpenHistory: () -> Unit = {},
    onOpenFavorites: () -> Unit = {},
    onOpenSettings: () -> Unit = {},
    onOpenDownloads: () -> Unit = {},
    collectionsOnly: Boolean = false,
    /** The collection open beside the list. */
    selectedCollectionId: String? = null,
    modifier: Modifier = Modifier,
) {
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val sessions by history.sessions.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val scope = rememberCoroutineScope()
    val downloadsState = LocalDownloads.current?.state?.collectAsStateWithLifecycle()?.value

    val favorites = collections.firstOrNull()
    val favoritesCount = (favorites?.items?.size ?: 0) + (favorites?.reciters?.size ?: 0)
    val userCollections = collections.drop(1)
    val bottomInset = LocalMiniPlayerInset.current
    val listState = rememberLazyListState()
    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = listState,
        canScroll = { listState.canScrollForward || listState.canScrollBackward },
    )

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            val barAlpha = 1f - scrollBehavior.state.collapsedFraction
            CenterAlignedTopAppBar(
                title = { Text(stringResource(if (collectionsOnly) R.string.library_collections else R.string.nav_library)) },
                navigationIcon = {
                    if (!collectionsOnly) {
                        IconButton(onClick = onOpenSettings) {
                            Icon(
                                imageVector = Icons.Rounded.Settings,
                                contentDescription = stringResource(R.string.settings_title),
                            )
                        }
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = MaterialTheme.colorScheme.background.copy(alpha = barAlpha),
                    scrolledContainerColor = MaterialTheme.colorScheme.surfaceContainer.copy(alpha = barAlpha),
                ),
                actions = {
                    IconButton(onClick = onNewCollection) {
                        Icon(
                            imageVector = Icons.Rounded.Add,
                            contentDescription = stringResource(R.string.library_new_collection),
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
            LazyColumn(
                state = listState,
                contentPadding = PaddingValues(
                    start = 8.dp,
                    end = 8.dp,
                    top = innerPadding.calculateTopPadding(),
                    bottom = 24.dp + bottomInset,
                ),
                modifier = Modifier.fillMaxSize(),
            ) {
                if (catalogState.hasFailure) {
                    item(key = "offline-banner") {
                        OfflineCatalogBanner(
                            onRetry = { scope.launch { catalog.load(forceRetry = true) } },
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp),
                        )
                    }
                }

                if (!collectionsOnly) {
                    item(key = "history") {
                        LibraryDestinationRow(
                            icon = TilawaIcons.History,
                            iconContainer = MaterialTheme.colorScheme.secondaryContainer,
                            iconTint = MaterialTheme.colorScheme.onSecondaryContainer,
                            title = stringResource(R.string.history_title),
                            count = formatNumber(sessions.size, isArabic),
                            onClick = onOpenHistory,
                        )
                    }

                    item(key = "favorites") {
                        LibraryDestinationRow(
                            icon = Icons.Rounded.Star,
                            iconContainer = MaterialTheme.colorScheme.secondaryContainer,
                            iconTint = MaterialTheme.colorScheme.onSecondaryContainer,
                            title = stringResource(R.string.home_favorites),
                            count = formatNumber(favoritesCount, isArabic),
                            onClick = onOpenFavorites,
                        )
                    }

                    if (downloadsState != null) {
                        item(key = "downloads") {
                            val saved = formatNumber(downloadsState.saved.size, isArabic)
                            LibraryDestinationRow(
                                icon = TilawaIcons.Download,
                                iconContainer = MaterialTheme.colorScheme.secondaryContainer,
                                iconTint = MaterialTheme.colorScheme.onSecondaryContainer,
                                title = stringResource(R.string.downloads_title),
                                count = if (downloadsState.transfers.isEmpty()) {
                                    saved
                                } else {
                                    stringResource(
                                        R.string.downloads_in_progress_count,
                                        formatNumber(downloadsState.transfers.size, isArabic),
                                    ) + " · " + saved
                                },
                                onClick = onOpenDownloads,
                            )
                        }
                    }

                    item(key = "collections-label") {
                        Text(
                            text = stringResource(R.string.library_collections),
                            style = MaterialTheme.typography.labelLarge,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary,
                            modifier = Modifier
                                .padding(horizontal = 10.dp, vertical = 12.dp)
                                .semantics { heading() },
                        )
                    }
                }

                itemsIndexed(
                    items = userCollections,
                    key = { _, it -> it.id },
                ) { index, collection ->
                    var showMenu by remember(collection.id) { mutableStateOf(false) }
                    LibraryDestinationRow(
                        icon = TilawaIcons.LibraryMusic,
                        iconContainer = MaterialTheme.colorScheme.secondaryContainer,
                        iconTint = MaterialTheme.colorScheme.onSecondaryContainer,
                        title = collection.name,
                        count = formatNumber(collection.items.size, isArabic),
                        isSelected = selectedCollectionId == collection.id,
                        onClick = { onOpenCollection(collection.id) },
                        trailingAction = if (userCollections.size > 1) {
                            {
                                Box {
                                    IconButton(onClick = { showMenu = true }) {
                                        Icon(
                                            imageVector = Icons.Rounded.MoreVert,
                                            contentDescription = stringResource(R.string.action_more),
                                            tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                        )
                                    }
                                    DropdownMenu(
                                        expanded = showMenu,
                                        onDismissRequest = { showMenu = false },
                                    ) {
                                        if (index > 0) {
                                            DropdownMenuItem(
                                                text = { Text(stringResource(R.string.action_move_up)) },
                                                leadingIcon = {
                                                    Icon(TilawaIcons.ArrowUpward, contentDescription = null)
                                                },
                                                onClick = {
                                                    showMenu = false
                                                    userLibrary.moveCollection(collection.id, index - 1)
                                                },
                                            )
                                        }
                                        if (index < userCollections.lastIndex) {
                                            DropdownMenuItem(
                                                text = { Text(stringResource(R.string.action_move_down)) },
                                                leadingIcon = {
                                                    Icon(TilawaIcons.ArrowDownward, contentDescription = null)
                                                },
                                                onClick = {
                                                    showMenu = false
                                                    userLibrary.moveCollection(collection.id, index + 1)
                                                },
                                            )
                                        }
                                    }
                                }
                            }
                        } else {
                            null
                        },
                    )
                }

                item(key = "new-collection") {
                    LibraryDestinationRow(
                        icon = Icons.Rounded.Add,
                        iconContainer = MaterialTheme.colorScheme.surfaceContainerHigh,
                        iconTint = MaterialTheme.colorScheme.primary,
                        title = stringResource(R.string.library_new_collection),
                        titleColor = MaterialTheme.colorScheme.primary,
                        count = null,
                        onClick = onNewCollection,
                    )
                }
            }

            StatusBarProtection(modifier = Modifier.align(Alignment.TopCenter))
        }
    }
}

@Composable
private fun LibraryDestinationRow(
    icon: ImageVector,
    iconContainer: Color,
    iconTint: Color,
    title: String,
    count: String?,
    onClick: () -> Unit,
    isSelected: Boolean = false,
    titleColor: Color = MaterialTheme.colorScheme.onSurface,
    trailingAction: (@Composable () -> Unit)? = null,
) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(16.dp),
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(
                if (isSelected) {
                    MaterialTheme.colorScheme.secondaryContainer.copy(alpha = 0.55f)
                } else {
                    Color.Transparent
                }
            )
            .semantics { selected = isSelected }
            .clickable(onClick = onClick)
            .padding(
                start = 10.dp,
                end = if (trailingAction != null) 4.dp else 10.dp,
                top = if (trailingAction != null) 6.dp else 10.dp,
                bottom = if (trailingAction != null) 6.dp else 10.dp,
            ),
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(40.dp)
                .clip(RoundedCornerShape(14.dp))
                .background(iconContainer),
        ) {
            Icon(
                imageVector = icon,
                contentDescription = null,
                tint = iconTint,
                modifier = Modifier.size(20.dp),
            )
        }
        Text(
            text = title,
            style = MaterialTheme.typography.bodyLarge,
            color = titleColor,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.weight(1f),
        )
        if (!count.isNullOrBlank()) {
            Text(
                text = count,
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        trailingAction?.invoke()
    }
}
