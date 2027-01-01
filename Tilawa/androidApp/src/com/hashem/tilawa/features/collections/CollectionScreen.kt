package com.hashem.tilawa.features.collections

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
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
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
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxValue
import androidx.compose.material3.rememberSwipeToDismissBoxState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.DownloadButton
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahReorderState
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.OrnamentTile
import com.hashem.tilawa.designsystem.RelativeTimeFormatter
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayRecording
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.features.reciters.FavoriteReciterCard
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

    val listState = rememberLazyListState()
    val canEdit = query.isEmpty() && (collection?.items?.size ?: 0) > 1
    var editing by remember(collectionId, canEdit) { mutableStateOf(false) }
    val reorder = remember(collectionId, editing) { SurahReorderState(listState) }
    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = listState,
        canScroll = {
            collection != null &&
                !searchVisible &&
                (listState.canScrollForward || listState.canScrollBackward)
        },
    )
    val showBarTitle by remember {
        derivedStateOf { listState.firstVisibleItemIndex > 0 }
    }

    LaunchedEffect(collection == null, searchVisible) {
        if (collection == null || searchVisible) {
            scrollBehavior.state.heightOffset = 0f
            if (collection == null) {
                scrollBehavior.state.contentOffset = 0f
            }
        }
    }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            val barAlpha = if (searchVisible) 1f else 1f - scrollBehavior.state.collapsedFraction
            val searchHeaderBg = if (scrollBehavior.state.overlappedFraction > 0.01f) {
                MaterialTheme.colorScheme.surfaceContainer
            } else {
                MaterialTheme.colorScheme.background
            }
            Column(
                modifier = if (searchVisible) {
                    Modifier
                        .fillMaxWidth()
                        .background(searchHeaderBg)
                } else {
                    Modifier.fillMaxWidth()
                },
            ) {
                CenterAlignedTopAppBar(
                    title = {
                        if (showBarTitle && collection != null) {
                            Text(
                                text = collection.displayTitle(context),
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                        }
                    },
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
                        containerColor = MaterialTheme.colorScheme.background.copy(alpha = barAlpha),
                        scrolledContainerColor = MaterialTheme.colorScheme.surfaceContainer.copy(alpha = barAlpha),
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
                            // Only surahs the catalog still lists can be saved.
                            val listed = remember(collection, catalogState.isLoaded) {
                                collection.items.mapNotNull { catalog.item(it.recording) }
                            }
                            if (collection.items.isNotEmpty()) {
                                DownloadButton(
                                    title = stringResource(R.string.download_sheet_collection),
                                    detail = collection.displayTitle(context),
                                    items = listed,
                                    unavailable = collection.items.size - listed.size,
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
                    scrollBehavior = scrollBehavior,
                )

                if (collection != null && searchVisible) {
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
                                .padding(horizontal = 14.dp),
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
            }
        },
        modifier = modifier
            .fillMaxSize()
            .nestedScroll(scrollBehavior.nestedScrollConnection),
    ) { innerPadding ->
        Box(modifier = Modifier.fillMaxSize()) {
            if (collection == null) {
                StateMessage(
                    icon = TilawaIcons.FolderOff,
                    title = stringResource(R.string.library_collection_missing),
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(top = innerPadding.calculateTopPadding(), bottom = bottomInset),
                )
            } else {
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
                    state = listState,
                    userScrollEnabled = !reorder.dragging,
                    contentPadding = PaddingValues(
                        top = innerPadding.calculateTopPadding(),
                        bottom = 24.dp + bottomInset,
                    ),
                    modifier = Modifier.fillMaxSize(),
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
                        if (!collection.isFavorites) {
                            Text(
                                text = stringResource(R.string.library_collection_kicker),
                                style = MaterialTheme.typography.labelSmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                        }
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
                                    FavoriteReciterCard(
                                        favorite = favReciter,
                                        onOpen = { onOpenReciter(favReciter.provider, favReciter.reciterId) },
                                        onRemove = { userLibrary.removeFavoriteReciter(favReciter) },
                                    )
                                }
                            }
                        }
                    }

                    if (shownItems.isNotEmpty()) {
                        if (collection.isFavorites || canEdit) {
                            item(key = "recitations-label") {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    modifier = Modifier.fillMaxWidth().padding(start = 20.dp, end = 12.dp),
                                ) {
                                    if (collection.isFavorites) {
                                        Text(
                                            text = stringResource(R.string.home_surahs),
                                            style = MaterialTheme.typography.labelLarge,
                                            fontWeight = FontWeight.SemiBold,
                                            color = MaterialTheme.colorScheme.primary,
                                            modifier = Modifier.padding(vertical = 8.dp),
                                        )
                                    }
                                    Spacer(Modifier.weight(1f))
                                    if (canEdit) {
                                        TextButton(onClick = { editing = !editing }) {
                                            Text(stringResource(if (editing) R.string.action_done else R.string.action_edit))
                                        }
                                    }
                                }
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

                            val key = "${rec.provider}:${rec.editionId}:${rec.chapterId}"
                            val removeLabel = stringResource(
                                if (collection.isFavorites) R.string.action_remove_from_favorites
                                else R.string.action_remove_from_collection
                            )
                            RemovableSurah(
                                removeLabel = removeLabel,
                                onRemove = { userLibrary.remove(rec, collection.id) },
                                editing = editing,
                            ) {
                                SurahRow(
                                    chapterId = rec.chapterId,
                                    title = title,
                                    arabicSecondaryTitle = chapter?.secondaryName(isArabic),
                                    subtitle = subtitle,
                                    moreSubject = "$title, $reciterName, ${rec.displayRecording(isArabic)}",
                                    isCurrent = currentRecording?.sameTrack(rec) == true,
                                    dragModifier = reorder.dragModifier(key),
                                    isAvailable = isAvailable,
                                    isFavorite = isRowFav,
                                    trailingBadge = if (catalogState.isLoaded && !isAvailable) {
                                        stringResource(R.string.library_unavailable)
                                    } else {
                                        null
                                    },
                                    audioUrl = queueItem?.audioUrl,
                                    surahLengths = surahLengths,
                                    downloadRecording = queueItem?.recording ?: rec,
                                    reorderHandle = if (editing) {
                                        {
                                            reorder.Handle(key) { step ->
                                                val latest = userLibrary.collections.value.firstOrNull { it.id == collectionId }
                                                    ?: return@Handle false
                                                val stored = latest.items.indexOfFirst { it.recording.sameTrack(rec) }
                                                if (stored < 0) return@Handle false
                                                val from = if (latest.isFavorites) latest.items.lastIndex - stored else stored
                                                if (from + step !in latest.items.indices) return@Handle false
                                                moveDisplayIndex(latest, from, from + step, userLibrary)
                                                true
                                            }
                                        }
                                    } else null,
                                    onClick = {
                                        if (queueItem != null) {
                                            val start = playable.indexOf(queueItem).coerceAtLeast(0)
                                            nowPlaying.play(playable, startingAt = start, title = collection.displayTitle(context))
                                        }
                                    },
                                    onMoreClick = {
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
            }

            StatusBarProtection(modifier = Modifier.align(Alignment.TopCenter))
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

@Composable
private fun RemovableSurah(
    removeLabel: String,
    editing: Boolean,
    onRemove: () -> Unit,
    content: @Composable () -> Unit,
) {
    if (editing) {
        content()
        return
    }
    SwipeToDismissBox(
        state = rememberSwipeToDismissBoxState(),
        enableDismissFromStartToEnd = false,
        onDismiss = { if (it == SwipeToDismissBoxValue.EndToStart) onRemove() },
        backgroundContent = {
            Box(
                contentAlignment = Alignment.CenterEnd,
                modifier = Modifier.fillMaxSize()
                    .background(MaterialTheme.colorScheme.errorContainer)
                    .padding(horizontal = 20.dp),
            ) {
                Icon(Icons.Rounded.Delete, removeLabel, tint = MaterialTheme.colorScheme.onErrorContainer)
            }
        },
    ) {
        Box(Modifier.fillMaxWidth().background(MaterialTheme.colorScheme.background)) {
            content()
        }
    }
}
