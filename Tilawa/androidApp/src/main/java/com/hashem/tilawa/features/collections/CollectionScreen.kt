package com.hashem.tilawa.features.collections

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Star
import com.hashem.tilawa.designsystem.TilawaIcons
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.OrnamentTile
import com.hashem.tilawa.designsystem.ReciterArtworkTile
import com.hashem.tilawa.designsystem.RelativeTimeFormatter
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.library.displayTitle
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CollectionScreen(
    collectionId: String,
    catalog: Catalog,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    surahLengths: SurahLengths,
    onBack: () -> Unit,
    onRenameCollection: (RecitationCollection) -> Unit,
    onDeletedCollection: (String) -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    showBackButton: Boolean = true,
    modifier: Modifier = Modifier,
) {
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val nowPlayingState by nowPlaying.state.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val context = LocalContext.current
    val resources = LocalResources.current
    val scope = rememberCoroutineScope()

    val collection = remember(collections, collectionId) {
        collections.firstOrNull { it.id == collectionId }
    }
    var searchVisible by remember { mutableStateOf(false) }
    var query by remember { mutableStateOf("") }
    var showOverflow by remember { mutableStateOf(false) }
    var confirmingDelete by remember { mutableStateOf(false) }
    val searchFocusRequester = remember { FocusRequester() }
    val bottomInset = LocalMiniPlayerInset.current

    LaunchedEffect(searchVisible) {
        if (searchVisible) {
            try {
                searchFocusRequester.requestFocus()
            } catch (_: Exception) {
            }
        }
    }

    Column(modifier = modifier.fillMaxSize()) {
        TopAppBar(
            title = {},
            navigationIcon = {
                if (showBackButton) {
                    IconButton(onClick = onBack) {
                        Icon(
                            imageVector = Icons.AutoMirrored.Rounded.ArrowBack,
                            contentDescription = stringResource(R.string.action_back),
                        )
                    }
                }
            },
            colors = TopAppBarDefaults.topAppBarColors(
                containerColor = MaterialTheme.colorScheme.background,
            ),
            actions = {
                if (collection != null) {
                    IconButton(onClick = {
                        searchVisible = !searchVisible
                        if (!searchVisible) query = ""
                    }) {
                        Icon(
                            imageVector = Icons.Rounded.Search,
                            contentDescription = stringResource(R.string.library_filter_placeholder),
                        )
                    }
                    if (!collection.isFavorites) {
                        Box {
                            IconButton(onClick = { showOverflow = true }) {
                                Icon(
                                    imageVector = Icons.Rounded.MoreVert,
                                    contentDescription = stringResource(R.string.action_more),
                                )
                            }
                            DropdownMenu(
                                expanded = showOverflow,
                                onDismissRequest = { showOverflow = false },
                            ) {
                                DropdownMenuItem(
                                    text = { Text(stringResource(R.string.library_rename_action)) },
                                    leadingIcon = { Icon(Icons.Rounded.Edit, contentDescription = null) },
                                    onClick = {
                                        showOverflow = false
                                        onRenameCollection(collection)
                                    },
                                )
                                DropdownMenuItem(
                                    text = {
                                        Text(
                                            text = stringResource(R.string.library_delete_action),
                                            color = MaterialTheme.colorScheme.error,
                                        )
                                    },
                                    leadingIcon = {
                                        Icon(
                                            Icons.Rounded.Delete,
                                            contentDescription = null,
                                            tint = MaterialTheme.colorScheme.error,
                                        )
                                    },
                                    onClick = {
                                        showOverflow = false
                                        confirmingDelete = true
                                    },
                                )
                            }
                        }
                    }
                }
            },
        )

        if (collection == null) {
            StateMessage(
                icon = TilawaIcons.FolderOff,
                title = stringResource(R.string.library_collection_missing),
                modifier = Modifier
                    .weight(1f)
                    .padding(bottom = bottomInset),
            )
            return@Column
        }

        if (searchVisible) {
            Surface(
                shape = RoundedCornerShape(24.dp),
                color = MaterialTheme.colorScheme.surfaceContainerHigh,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 4.dp)
                    .heightIn(min = 48.dp),
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 14.dp, vertical = 10.dp),
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Search,
                        contentDescription = null,
                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.size(18.dp),
                    )
                    Box(
                        contentAlignment = Alignment.CenterStart,
                        modifier = Modifier.weight(1f),
                    ) {
                        if (query.isEmpty()) {
                            Text(
                                text = stringResource(R.string.library_filter_placeholder),
                                style = MaterialTheme.typography.bodyMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                        }
                        BasicTextField(
                            value = query,
                            onValueChange = { query = it },
                            singleLine = true,
                            textStyle = MaterialTheme.typography.bodyMedium.copy(
                                color = MaterialTheme.colorScheme.onSurface,
                            ),
                            cursorBrush = SolidColor(MaterialTheme.colorScheme.primary),
                            modifier = Modifier
                                .fillMaxWidth()
                                .focusRequester(searchFocusRequester),
                        )
                    }
                    if (query.isNotEmpty()) {
                        IconButton(onClick = { query = "" }) {
                            Icon(
                                imageVector = Icons.Rounded.Close,
                                contentDescription = stringResource(R.string.action_clear),
                            )
                        }
                    }
                }
            }
        }

        val items = remember(collection) {
            if (collection.isFavorites) collection.items.reversed() else collection.items
        }
        val playable = remember(items, catalogState.isLoaded) {
            items.mapNotNull { catalog.item(it.recording) }
        }
        val queryKey = catalog.searchKey(query)
        val queryNumber = queryKey.toIntOrNull()
        val shownReciters = remember(collection.reciters, queryKey, catalogState.isLoaded) {
            collection.reciters.reversed().filter { catalog.matches(it, queryKey) }
        }
        val shownItems = remember(items, queryKey, queryNumber, catalogState.isLoaded) {
            items.withIndex().filter { catalog.matches(it.value.recording, queryKey, queryNumber) }
        }

        val currentRecording = nowPlayingState.current?.recording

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
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp),
                    )
                }
            }

            item(key = "hero") {
                val recitersCount = items.mapTo(HashSet()) { CatalogKey(it.recording.provider, it.recording.reciterId) }.size
                val metaParts = buildList {
                    add(
                        pluralStringResource(
                            R.plurals.recitation_count,
                            items.size,
                            formatNumber(items.size, isArabic),
                        )
                    )
                    if (collection.isFavorites) {
                        add(
                            pluralStringResource(
                                R.plurals.reciter_count,
                                collection.reciters.size,
                                formatNumber(collection.reciters.size, isArabic),
                            )
                        )
                    } else {
                        add(
                            pluralStringResource(
                                R.plurals.reciter_count,
                                recitersCount,
                                formatNumber(recitersCount, isArabic),
                            )
                        )
                        if (collection.updatedAtMs > 0L) {
                            add(RelativeTimeFormatter.collectionUpdatedLabel(context, collection.updatedAtMs))
                        }
                    }
                }.joinToString(" · ")

                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 24.dp, vertical = 8.dp),
                ) {
                    OrnamentTile(
                        size = 96.dp,
                        surfaceColor = MaterialTheme.colorScheme.primary.copy(alpha = 0.12f),
                        accentColor = MaterialTheme.colorScheme.primary,
                    ) {
                        Icon(
                            imageVector = if (collection.isFavorites) Icons.Rounded.Star else TilawaIcons.LibraryMusic,
                            contentDescription = null,
                            tint = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.size(40.dp),
                        )
                    }
                    Spacer(modifier = Modifier.height(12.dp))
                    Text(
                        text = stringResource(
                            if (collection.isFavorites) R.string.library_pinned_collection
                            else R.string.library_collection_kicker
                        ),
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    Text(
                        text = collection.displayTitle(context),
                        style = MaterialTheme.typography.headlineMedium,
                        fontWeight = FontWeight.Medium,
                        textAlign = TextAlign.Center,
                    )
                    Text(
                        text = metaParts,
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        textAlign = TextAlign.Center,
                    )
                    Spacer(modifier = Modifier.height(14.dp))
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                    ) {
                        Button(
                            onClick = {
                                if (playable.isNotEmpty()) {
                                    nowPlaying.play(playable, title = collection.displayTitle(context))
                                }
                            },
                            enabled = playable.isNotEmpty(),
                            shape = CircleShape,
                            contentPadding = PaddingValues(horizontal = 22.dp, vertical = 10.dp),
                            modifier = Modifier.heightIn(min = 48.dp),
                        ) {
                            Icon(Icons.Rounded.PlayArrow, contentDescription = null, modifier = Modifier.size(18.dp))
                            Spacer(modifier = Modifier.width(6.dp))
                            Text(stringResource(R.string.library_play_all))
                        }

                        OutlinedButton(
                            onClick = {},
                            enabled = false,
                            shape = CircleShape,
                            border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline.copy(alpha = 0.38f)),
                            contentPadding = PaddingValues(0.dp),
                            modifier = Modifier.size(48.dp),
                        ) {
                            Icon(
                                imageVector = TilawaIcons.Download,
                                contentDescription = stringResource(R.string.reciter_download),
                                modifier = Modifier.size(20.dp),
                            )
                        }
                    }
                }
            }

            if (items.isEmpty() && collection.reciters.isEmpty()) {
                item(key = "empty") {
                    StateMessage(
                        icon = if (collection.isFavorites) Icons.Rounded.Star else TilawaIcons.LibraryMusic,
                        title = stringResource(
                            if (collection.isFavorites) R.string.library_favorites_empty_title
                            else R.string.library_collection_empty_title
                        ),
                        message = stringResource(
                            if (collection.isFavorites) R.string.library_favorites_empty_message
                            else R.string.library_collection_empty_message
                        ),
                    )
                }
            } else if (shownItems.isEmpty() && shownReciters.isEmpty() && query.isNotEmpty()) {
                item(key = "no-match") {
                    StateMessage(
                        icon = Icons.Rounded.Search,
                        title = stringResource(
                            if (collection.isFavorites) R.string.library_no_favorite_match
                            else R.string.library_no_recitation_match,
                            query,
                        ),
                    )
                }
            } else {
                if (collection.isFavorites && shownReciters.isNotEmpty()) {
                    item(key = "reciters-label") {
                        Text(
                            text = stringResource(R.string.home_reciters),
                            style = MaterialTheme.typography.labelLarge,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.padding(horizontal = 20.dp, vertical = 8.dp),
                        )
                    }
                    item(key = "reciters-strip") {
                        LazyRow(
                            contentPadding = PaddingValues(horizontal = 16.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                        ) {
                            items(
                                items = shownReciters,
                                key = { "fav-rec-${it.provider}:${it.reciterId}" },
                            ) { favReciter ->
                                Column(
                                    horizontalAlignment = Alignment.CenterHorizontally,
                                    verticalArrangement = Arrangement.spacedBy(6.dp),
                                    modifier = Modifier
                                        .width(104.dp)
                                        .clip(RoundedCornerShape(18.dp))
                                        .clickable { onOpenReciter(favReciter.provider, favReciter.reciterId) },
                                ) {
                                    ReciterArtworkTile(
                                        artworkName = favReciter.artworkName,
                                        maxFontSize = 30.sp,
                                        compact = true,
                                        shape = RoundedCornerShape(18.dp),
                                        modifier = Modifier.size(104.dp),
                                    ) {
                                        IconButton(
                                            onClick = { userLibrary.removeFavoriteReciter(favReciter) },
                                            modifier = Modifier
                                                .align(Alignment.TopEnd)
                                                .size(48.dp),
                                        ) {
                                            Box(
                                                contentAlignment = Alignment.Center,
                                                modifier = Modifier
                                                    .size(28.dp)
                                                    .clip(CircleShape)
                                                    .background(Color.Black.copy(alpha = 0.50f)),
                                            ) {
                                                Icon(
                                                    imageVector = Icons.Rounded.Star,
                                                    contentDescription = stringResource(R.string.action_remove_from_favorites),
                                                    tint = TilawaTheme.stage.stageAccent,
                                                    modifier = Modifier.size(16.dp),
                                                )
                                            }
                                        }
                                    }
                                    Text(
                                        text = favReciter.displayName(isArabic),
                                        style = MaterialTheme.typography.bodySmall,
                                        fontWeight = FontWeight.Medium,
                                        textAlign = TextAlign.Center,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                    )
                                }
                            }
                        }
                    }
                }

                if (shownItems.isNotEmpty()) {
                    if (collection.isFavorites) {
                        item(key = "recitations-label") {
                            Text(
                                text = stringResource(R.string.home_surahs),
                                style = MaterialTheme.typography.labelLarge,
                                fontWeight = FontWeight.SemiBold,
                                color = MaterialTheme.colorScheme.primary,
                                modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 14.dp, bottom = 4.dp),
                            )
                        }
                    }

                    itemsIndexed(
                        items = shownItems,
                        key = { _, indexed ->
                            val rec = indexed.value.recording
                            "${rec.provider}:${rec.editionId}:${rec.chapterId}"
                        },
                    ) { _, indexed ->
                        val offset = indexed.index
                        val entry = indexed.value
                        val rec = entry.recording
                        val queueItem = catalog.item(rec)
                        val isAvailable = !catalogState.isLoaded || queueItem != null
                        val chapter = catalog.chapter(rec.chapterId)
                        val title = chapter?.displayName(isArabic)
                            ?: stringResource(R.string.surah_fallback_name, formatNumber(rec.chapterId, isArabic))
                        val reciterName = catalog.reciterName(rec, isArabic)
                        val subtitle = "$reciterName · ${rec.displayStyle(isArabic)}"
                        val isRowFav = !collection.isFavorites && remember(collections, rec) {
                            userLibrary.isFavorite(rec)
                        }

                        SurahRow(
                            chapterId = rec.chapterId,
                            title = title,
                            arabicSecondaryTitle = chapter?.secondaryName(isArabic),
                            subtitle = subtitle,
                            isCurrent = currentRecording?.sameTrack(rec) == true,
                            isAvailable = isAvailable,
                            isFavorite = isRowFav,
                            trailingBadge = if (catalogState.isLoaded && !isAvailable) {
                                stringResource(R.string.library_unavailable)
                            } else {
                                null
                            },
                            audioUrl = queueItem?.audioUrl,
                            surahLengths = surahLengths,
                            onClick = {
                                if (queueItem != null) {
                                    val start = playable.indexOf(queueItem).coerceAtLeast(0)
                                    nowPlaying.play(playable, startingAt = start, title = collection.displayTitle(context))
                                }
                            },
                            onMoreClick = {
                                val removeLabel = if (collection.isFavorites) {
                                    resources.getString(R.string.action_remove_from_favorites)
                                } else {
                                    resources.getString(R.string.action_remove_from_collection)
                                }
                                onOpenActions(
                                    SurahActionRequest(
                                        recording = rec,
                                        isAvailable = isAvailable,
                                        showsQueueInsertion = true,
                                        onPlayNext = queueItem?.let { q -> { nowPlaying.enqueue(q, next = true) } },
                                        onAddToQueue = queueItem?.let { q -> { nowPlaying.enqueue(q, next = false) } },
                                        onGoToReciter = { onOpenReciter(rec.provider, rec.reciterId) },
                                        onGoToRecording = {
                                            onOpenRecording(rec.provider, rec.reciterId, rec.editionId, rec.chapterId)
                                        },
                                        onMoveUp = if (query.isEmpty() && offset > 0) {
                                            {
                                                moveDisplayIndex(
                                                    collection = collection,
                                                    fromDisplay = offset,
                                                    toDisplay = offset - 1,
                                                    userLibrary = userLibrary,
                                                )
                                            }
                                        } else {
                                            null
                                        },
                                        onMoveDown = if (query.isEmpty() && offset < items.lastIndex) {
                                            {
                                                moveDisplayIndex(
                                                    collection = collection,
                                                    fromDisplay = offset,
                                                    toDisplay = offset + 1,
                                                    userLibrary = userLibrary,
                                                )
                                            }
                                        } else {
                                            null
                                        },
                                        removeLabel = if (!collection.isFavorites) removeLabel else null,
                                        onRemove = if (!collection.isFavorites) {
                                            { userLibrary.remove(rec, collection.id) }
                                        } else {
                                            null
                                        },
                                    )
                                )
                            },
                        )
                    }
                }
            }
        }
    }

    if (confirmingDelete && collection != null && !collection.isFavorites) {
        AlertDialog(
            onDismissRequest = { confirmingDelete = false },
            title = { Text(stringResource(R.string.library_delete_collection_title, collection.name)) },
            text = { Text(stringResource(R.string.library_delete_collection_message)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        confirmingDelete = false
                        val deletedId = collection.id
                        userLibrary.delete(deletedId)
                        onDeletedCollection(deletedId)
                    },
                ) {
                    Text(
                        text = stringResource(R.string.action_delete),
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { confirmingDelete = false }) {
                    Text(stringResource(R.string.action_cancel))
                }
            },
        )
    }
}

internal fun moveDisplayIndex(
    collection: RecitationCollection,
    fromDisplay: Int,
    toDisplay: Int,
    userLibrary: UserLibrary,
) {
    val count = collection.items.size
    if (fromDisplay !in 0 until count || toDisplay !in 0 until count) return
    val fromStored = if (collection.isFavorites) count - 1 - fromDisplay else fromDisplay
    val toStored = if (collection.isFavorites) count - 1 - toDisplay else toDisplay
    userLibrary.moveItem(collection.id, fromStored, toStored)
}
