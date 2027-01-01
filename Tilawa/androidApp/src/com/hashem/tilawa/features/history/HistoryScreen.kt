package com.hashem.tilawa.features.history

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
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.SwipeToDismissBox
import androidx.compose.material3.SwipeToDismissBoxValue
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.rememberSwipeToDismissBoxState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.RelativeTimeFormatter
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayRecording
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.playback.NowPlaying
import kotlinx.coroutines.launch

private sealed interface HistoryListEntry {
    data class Header(val title: String) : HistoryListEntry
    data class SessionRow(val session: ListeningSession) : HistoryListEntry
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HistoryScreen(
    viewModel: HistoryViewModel,
    history: ListeningHistory,
    catalog: Catalog,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    onBack: () -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    showBackButton: Boolean = true,
    modifier: Modifier = Modifier,
) {
    val sessions by history.sessions.collectAsStateWithLifecycle()
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val nowPlayingState by nowPlaying.state.collectAsStateWithLifecycle()
    val search by viewModel.search.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val context = LocalContext.current
    val removeHistoryLabel = stringResource(R.string.action_remove_from_history)
    val scope = rememberCoroutineScope()

    var confirmingClear by remember { mutableStateOf(false) }
    val searchFocusRequester = remember { FocusRequester() }
    val bottomInset = LocalMiniPlayerInset.current

    LaunchedEffect(search.isSearchVisible) {
        if (search.isSearchVisible) {
            try {
                searchFocusRequester.requestFocus()
            } catch (_: Exception) {
            }
        }
    }

    val filteredSessions = remember(sessions, search.query, catalogState.isLoaded) {
        viewModel.filterSessions(sessions, search.query)
    }

    val groupedEntries = remember(filteredSessions, isArabic) {
        buildList {
            var currentHeader: String? = null
            for (session in filteredSessions) {
                val title = RelativeTimeFormatter.dayGroupTitle(context, session.lastPlayedAtMs)
                if (title != currentHeader) {
                    currentHeader = title
                    add(HistoryListEntry.Header(title))
                }
                add(HistoryListEntry.SessionRow(session))
            }
        }
    }

    val listState = rememberLazyListState()
    val isEmptyHistory = sessions.isEmpty()
    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = listState,
        canScroll = {
            !isEmptyHistory &&
                !search.isSearchVisible &&
                (listState.canScrollForward || listState.canScrollBackward)
        },
    )

    LaunchedEffect(isEmptyHistory, search.isSearchVisible) {
        if (isEmptyHistory || search.isSearchVisible) {
            scrollBehavior.state.heightOffset = 0f
            if (isEmptyHistory) {
                scrollBehavior.state.contentOffset = 0f
            }
        }
    }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            val barAlpha = if (search.isSearchVisible) 1f else 1f - scrollBehavior.state.collapsedFraction
            val searchHeaderBg = if (scrollBehavior.state.overlappedFraction > 0.01f) {
                MaterialTheme.colorScheme.surfaceContainer
            } else {
                MaterialTheme.colorScheme.background
            }
            Column(
                modifier = if (search.isSearchVisible) {
                    Modifier
                        .fillMaxWidth()
                        .background(searchHeaderBg)
                } else {
                    Modifier.fillMaxWidth()
                },
            ) {
                CenterAlignedTopAppBar(
                    title = { Text(stringResource(R.string.history_title)) },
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
                        IconButton(onClick = viewModel::toggleSearch) {
                            Icon(
                                imageVector = Icons.Rounded.Search,
                                contentDescription = stringResource(R.string.history_search_placeholder),
                            )
                        }
                        IconButton(
                            enabled = sessions.isNotEmpty(),
                            onClick = { confirmingClear = true },
                        ) {
                            Icon(Icons.Rounded.Delete, contentDescription = stringResource(R.string.action_clear))
                        }
                    },
                    scrollBehavior = scrollBehavior,
                )

                if (search.isSearchVisible) {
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
                                if (search.query.isEmpty()) {
                                    Text(
                                        text = stringResource(R.string.history_search_placeholder),
                                        style = MaterialTheme.typography.bodyMedium,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    )
                                }
                                BasicTextField(
                                    value = search.query,
                                    onValueChange = viewModel::setQuery,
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
                            if (search.query.isNotEmpty()) {
                                IconButton(onClick = { viewModel.setQuery("") }) {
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
            if (isEmptyHistory) {
                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(top = innerPadding.calculateTopPadding()),
                ) {
                    if (catalogState.hasFailure) {
                        OfflineCatalogBanner(
                            onRetry = { scope.launch { catalog.load(forceRetry = true) } },
                            modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp),
                        )
                    }
                    StateMessage(
                        icon = TilawaIcons.History,
                        title = stringResource(R.string.history_empty_title),
                        message = stringResource(R.string.history_empty_message),
                        modifier = Modifier
                            .weight(1f)
                            .padding(bottom = bottomInset),
                    )
                }
            } else {
                LazyColumn(
                    state = listState,
                    contentPadding = PaddingValues(
                        top = innerPadding.calculateTopPadding(),
                        bottom = 24.dp + bottomInset,
                    ),
                    modifier = Modifier.fillMaxSize(),
                    ) {
                    item(key = "top-anchor") {
                        Spacer(modifier = Modifier.height(1.dp))
                    }

                    if (catalogState.hasFailure) {
                        item(key = "offline-banner") {
                            OfflineCatalogBanner(
                                onRetry = { scope.launch { catalog.load(forceRetry = true) } },
                                modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp),
                            )
                        }
                    }

                    if (filteredSessions.isEmpty() && search.query.isNotEmpty()) {
                        item(key = "no-match") {
                            StateMessage(
                                icon = Icons.Rounded.Search,
                                title = stringResource(R.string.history_no_match, search.query),
                            )
                        }
                    } else {
                        if (filteredSessions.isNotEmpty()) {
                            item(key = "session-count") {
                                Text(
                                    text = pluralStringResource(
                                        R.plurals.session_count,
                                        filteredSessions.size,
                                        formatNumber(filteredSessions.size, isArabic),
                                    ),
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    modifier = Modifier.padding(horizontal = 20.dp, vertical = 6.dp),
                                )
                            }
                        }

                        items(
                            items = groupedEntries,
                            key = { entry ->
                                when (entry) {
                                    is HistoryListEntry.Header -> "hdr-${entry.title}"
                                    is HistoryListEntry.SessionRow -> {
                                        val rec = entry.session.recording
                                        "row-${rec.provider}:${rec.editionId}:${rec.chapterId}"
                                    }
                                }
                            },
                        ) { entry ->
                            when (entry) {
                                is HistoryListEntry.Header -> {
                                    Text(
                                        text = entry.title,
                                        style = MaterialTheme.typography.labelLarge,
                                        fontWeight = FontWeight.SemiBold,
                                        color = MaterialTheme.colorScheme.primary,
                                        modifier = Modifier
                                            .padding(
                                                start = 20.dp,
                                                end = 20.dp,
                                                top = 14.dp,
                                                bottom = 4.dp,
                                            )
                                            .semantics { heading() },
                                    )
                                }

                                is HistoryListEntry.SessionRow -> {
                                    val session = entry.session
                                    val rec = session.recording
                                    val item = catalog.item(rec)
                                    val isAvailable = !catalogState.isLoaded || item != null
                                    val chapter = catalog.chapter(rec.chapterId)
                                    val title = chapter?.displayName(isArabic)
                                        ?: stringResource(R.string.surah_fallback_name, formatNumber(rec.chapterId, isArabic))
                                    val reciterName = catalog.reciterName(rec, isArabic)
                                    val posStr = formatClockTime(session.positionMs, isArabic)
                                    val durStr = formatClockTime(session.durationMs, isArabic)
                                    val timeRange = "\u2066$posStr / $durStr\u2069"
                                    val subtitle = "$reciterName · ${rec.displayStyle(isArabic)}"
                                    val fraction = if (session.durationMs > 0L) {
                                        (session.positionMs.toFloat() / session.durationMs.toFloat()).coerceIn(0f, 1f)
                                    } else {
                                        0f
                                    }
                                    val isFav = remember(collections, rec) { userLibrary.isFavorite(rec) }
                                    val dismissState = rememberSwipeToDismissBoxState()

                                    SwipeToDismissBox(
                                        state = dismissState,
                                        enableDismissFromStartToEnd = false,
                                        enableDismissFromEndToStart = true,
                                        onDismiss = { direction ->
                                            if (direction == SwipeToDismissBoxValue.EndToStart) {
                                                viewModel.removeSession(session)
                                            }
                                        },
                                        backgroundContent = {
                                            Box(
                                                contentAlignment = Alignment.CenterEnd,
                                                modifier = Modifier
                                                    .fillMaxSize()
                                                    .background(MaterialTheme.colorScheme.errorContainer)
                                                    .padding(horizontal = 20.dp),
                                            ) {
                                                Icon(
                                                    imageVector = Icons.Rounded.Delete,
                                                    contentDescription = removeHistoryLabel,
                                                    tint = MaterialTheme.colorScheme.onErrorContainer,
                                                )
                                            }
                                        },
                                    ) {
                                        Box(
                                            modifier = Modifier
                                                .fillMaxWidth()
                                                .background(MaterialTheme.colorScheme.background),
                                        ) {
                                            SurahRow(
                                                chapterId = rec.chapterId,
                                                downloadRecording = item?.recording ?: rec,
                                                title = title,
                                                arabicSecondaryTitle = chapter?.secondaryName(isArabic),
                                                subtitle = subtitle,
                                                moreSubject = "$title, $reciterName, ${rec.displayRecording(isArabic)}",
                                                isAvailable = isAvailable,
                                                isFavorite = isFav,
                                                isCurrent = nowPlayingState.current?.recording?.sameTrack(rec) == true,
                                                progressFraction = fraction,
                                                progressLabel = timeRange,
                                                trailingText = RelativeTimeFormatter.historyTimestamp(
                                                    context,
                                                    session.lastPlayedAtMs,
                                                ),
                                                trailingBadge = if (catalogState.isLoaded && !isAvailable) {
                                                    stringResource(R.string.library_unavailable)
                                                } else {
                                                    null
                                                },
                                                onClick = {
                                                    if (catalogState.isLoaded && isAvailable) {
                                                        nowPlaying.resume(session, catalog)
                                                    }
                                                },
                                                onMoreClick = {
                                                    onOpenActions(
                                                        SurahActionRequest(
                                                            recording = rec,
                                                            isAvailable = isAvailable,
                                                            showsQueueInsertion = true,
                                                            onPlayNext = item?.let { q -> { nowPlaying.enqueue(q, next = true) } },
                                                            onAddToQueue = item?.let { q -> { nowPlaying.enqueue(q, next = false) } },
                                                            onGoToReciter = { onOpenReciter(rec.provider, rec.reciterId) },
                                                            onGoToRecording = {
                                                                onOpenRecording(rec.provider, rec.reciterId, rec.editionId, rec.chapterId)
                                                            },
                                                            removeLabel = removeHistoryLabel,
                                                            onRemove = { viewModel.removeSession(session) },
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
                }
            }

            StatusBarProtection(modifier = Modifier.align(Alignment.TopCenter))
        }
    }

    if (confirmingClear) {
        AlertDialog(
            onDismissRequest = { confirmingClear = false },
            title = { Text(stringResource(R.string.history_clear_title)) },
            text = { Text(stringResource(R.string.history_clear_message)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        confirmingClear = false
                        viewModel.clearHistory()
                    },
                ) {
                    Text(
                        text = stringResource(R.string.history_clear_action),
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { confirmingClear = false }) {
                    Text(stringResource(R.string.action_cancel))
                }
            },
        )
    }
}
