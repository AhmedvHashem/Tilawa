package com.hashem.tilawa.features.library

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import kotlinx.coroutines.launch

sealed interface LibrarySelection {
    data object History : LibrarySelection
    data class Collection(val collectionId: String) : LibrarySelection
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LibraryScreen(
    catalog: Catalog,
    history: ListeningHistory,
    userLibrary: UserLibrary,
    onOpenHistory: () -> Unit,
    onOpenFavorites: () -> Unit,
    onOpenCollection: (String) -> Unit,
    onNewCollection: () -> Unit,
    selectedDestination: LibrarySelection? = null,
    modifier: Modifier = Modifier,
) {
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val sessions by history.sessions.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val scope = rememberCoroutineScope()

    val favorites = collections.firstOrNull()
    val favoritesCount = (favorites?.items?.size ?: 0) + (favorites?.reciters?.size ?: 0)
    val userCollections = collections.drop(1)
    val bottomInset = LocalMiniPlayerInset.current

    Column(modifier = modifier.fillMaxSize()) {
        TopAppBar(
            title = { Text(stringResource(R.string.nav_library)) },
            colors = TopAppBarDefaults.topAppBarColors(
                containerColor = MaterialTheme.colorScheme.background,
            ),
            actions = {
                IconButton(onClick = onNewCollection) {
                    Icon(
                        imageVector = Icons.Rounded.Add,
                        contentDescription = stringResource(R.string.library_new_collection),
                    )
                }
            },
        )

        LazyColumn(
            contentPadding = PaddingValues(bottom = 24.dp + bottomInset),
            modifier = Modifier
                .fillMaxWidth()
                .weight(1f),
        ) {
            if (catalogState.hasFailure) {
                item(key = "offline-banner") {
                    OfflineCatalogBanner(
                        onRetry = { scope.launch { catalog.load(forceRetry = true) } },
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
                    )
                }
            }

            item(key = "history") {
                LibraryDestinationRow(
                    icon = TilawaIcons.History,
                    iconContainer = MaterialTheme.colorScheme.secondaryContainer,
                    iconTint = MaterialTheme.colorScheme.onSecondaryContainer,
                    title = stringResource(R.string.history_title),
                    count = formatNumber(sessions.size, isArabic),
                    isSelected = selectedDestination == LibrarySelection.History,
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
                    isSelected = favorites != null && selectedDestination == LibrarySelection.Collection(favorites.id),
                    onClick = onOpenFavorites,
                )
            }

            item(key = "collections-label") {
                Text(
                    text = stringResource(R.string.library_collections),
                    style = MaterialTheme.typography.labelLarge,
                    fontWeight = FontWeight.SemiBold,
                    color = MaterialTheme.colorScheme.primary,
                    modifier = Modifier
                        .padding(horizontal = 20.dp, vertical = 12.dp)
                        .semantics { heading() },
                )
            }

            itemsIndexed(
                items = userCollections,
                key = { _, it -> it.id },
            ) { index, collection ->
                var showMenu by remember(collection.id) { mutableStateOf(false) }
                LibraryDestinationRow(
                    icon = TilawaIcons.LibraryMusic,
                    iconContainer = TilawaTheme.brand.ornamentSurface,
                    iconTint = TilawaTheme.brand.ornamentBorder,
                    title = collection.name,
                    count = formatNumber(collection.items.size, isArabic),
                    isSelected = selectedDestination == LibrarySelection.Collection(collection.id),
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
            .padding(horizontal = if (isSelected) 8.dp else 0.dp)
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
                start = if (isSelected) 8.dp else 16.dp,
                end = if (trailingAction != null) 4.dp else if (isSelected) 8.dp else 16.dp,
                top = 10.dp,
                bottom = 10.dp,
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
