package com.hashem.tilawa.features.home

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
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.ContinueCard
import com.hashem.tilawa.components.ContinueState
import com.hashem.tilawa.components.OfflineCatalogBanner
import com.hashem.tilawa.components.SkeletonReciterGrid
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.ReciterArtworkTile
import com.hashem.tilawa.designsystem.RelativeTimeFormatter
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.localizedMessage
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.features.reciters.ReciterCard
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.CatalogKey
import com.hashem.tilawa.library.ListeningHistory
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.launch

@Composable
fun HomeScreen(
    catalog: Catalog,
    history: ListeningHistory,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    surahLengths: SurahLengths,
    isExpandedWidth: Boolean,
    onSearchTap: () -> Unit,
    onOpenSettings: () -> Unit,
    onOpenHistory: () -> Unit,
    onOpenFavorites: () -> Unit,
    onSeeAllReciters: () -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    modifier: Modifier = Modifier,
) {
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val sessions by history.sessions.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val nowPlayingState by nowPlaying.state.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val context = LocalContext.current
    val resources = LocalResources.current
    val scope = rememberCoroutineScope()

    val currentRecording = if (nowPlayingState.hideFromContinue) null else nowPlayingState.current?.recording
    val continueState = remember(sessions, currentRecording, catalogState.isLoaded) {
        ContinueState.resolve(sessions = sessions, current = currentRecording, catalog = catalog)
    }

    val favorites = collections.firstOrNull()
    val favSurahs = remember(favorites) { favorites?.items?.reversed().orEmpty() }
    val favReciters = remember(favorites) { favorites?.reciters?.reversed().orEmpty() }
    val favReciterKeys = remember(favorites) {
        favorites?.reciters?.mapTo(HashSet()) { CatalogKey(it.provider, it.reciterId) }.orEmpty()
    }
    val favPlayableQueue = remember(favSurahs, catalogState.isLoaded) {
        favSurahs.mapNotNull { catalog.item(it.recording) }
    }

    val hasPersonalContent = continueState.continuing != null ||
        continueState.earlier.isNotEmpty() ||
        favSurahs.isNotEmpty() ||
        favReciters.isNotEmpty()
    val bottomInset = LocalMiniPlayerInset.current

    Column(
        modifier = modifier
            .fillMaxSize()
            .statusBarsPadding(),
    ) {
        HomeSearchBar(
            onSearchTap = onSearchTap,
            onSettingsTap = onOpenSettings,
            modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp),
        )

        if (catalogState.isLoading && !catalogState.isLoaded && !hasPersonalContent) {
            SkeletonReciterGrid(
                modifier = Modifier
                    .weight(1f)
                    .padding(bottom = bottomInset),
            )
            return@Column
        }

        if (!hasPersonalContent && catalogState.hasFailure) {
            StateMessage(
                icon = TilawaIcons.CloudOff,
                title = stringResource(R.string.catalog_error_title),
                message = catalogState.failure?.localizedMessage(context)
                    ?: stringResource(R.string.catalog_error_message),
                actionLabel = stringResource(R.string.action_try_again),
                onAction = { scope.launch { catalog.load(forceRetry = true) } },
                modifier = Modifier
                    .weight(1f)
                    .padding(bottom = bottomInset),
            )
            return@Column
        }

        val listState = rememberLazyListState()
        val hasContinuing = continueState.continuing != null
        LaunchedEffect(hasContinuing) {
            if (hasContinuing && listState.firstVisibleItemIndex <= 1 && listState.firstVisibleItemScrollOffset == 0) {
                listState.scrollToItem(0)
            }
        }

        LazyColumn(
            state = listState,
            contentPadding = PaddingValues(bottom = 20.dp + bottomInset),
            modifier = Modifier
                .fillMaxWidth()
                .weight(1f),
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

            continueState.continuing?.let { continuing ->
                item(key = "continue-card") {
                    val isCurrent = currentRecording?.sameTrack(continuing) == true
                    val isAvailable = isCurrent || !catalogState.isLoaded || catalog.item(continuing) != null
                    ContinueCard(
                        recording = continuing,
                        session = continueState.resumable,
                        chapter = catalog.chapter(continuing.chapterId),
                        reciterDisplayName = catalog.reciterName(continuing, isArabic),
                        riwayahShortName = catalog.riwayahShortName(continuing, isArabic),
                        isCurrent = isCurrent,
                        isAvailable = isAvailable,
                        showProgressBar = true,
                        playbackStateFlow = nowPlaying.playbackState,
                        playbackClockFlow = nowPlaying.playbackClock,
                        onResumeOrPlay = {
                            val session = continueState.resumable
                            if (!isCurrent && session != null) {
                                nowPlaying.resume(session, catalog)
                            } else {
                                nowPlaying.play()
                            }
                        },
                        onPause = nowPlaying::pause,
                        onOpenCard = {
                            onOpenRecording(
                                continuing.provider,
                                continuing.reciterId,
                                continuing.editionId,
                                continuing.chapterId,
                            )
                        },
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp),
                    )
                }
            }

            if (continueState.earlier.isNotEmpty()) {
                item(key = "recent-header") {
                    HomeSectionHeader(
                        title = stringResource(R.string.home_recently_played),
                        actionLabel = stringResource(R.string.action_show_history),
                        onAction = onOpenHistory,
                    )
                }
                items(
                    items = continueState.earlier.take(3),
                    key = { "recent-${it.recording.provider}:${it.recording.editionId}:${it.recording.chapterId}" },
                ) { session ->
                    val rec = session.recording
                    val item = catalog.item(rec)
                    val isAvailable = !catalogState.isLoaded || item != null
                    val chapter = catalog.chapter(rec.chapterId)
                    val title = chapter?.displayName(isArabic)
                        ?: stringResource(R.string.surah_fallback_name, formatNumber(rec.chapterId, isArabic))
                    val timeLabel = RelativeTimeFormatter.historyTimestamp(context, session.lastPlayedAtMs)

                    SurahRow(
                        chapterId = rec.chapterId,
                        title = title,
                        arabicSecondaryTitle = chapter?.secondaryName(isArabic),
                        subtitle = "${catalog.reciterName(rec, isArabic)} · ${rec.displayStyle(isArabic)}",
                        isAvailable = isAvailable,
                        isFavorite = userLibrary.isFavorite(rec),
                        trailingText = timeLabel,
                        onClick = { nowPlaying.resume(session, catalog) },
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
                                    removeLabel = resources.getString(R.string.action_remove_from_history),
                                    onRemove = { history.remove(session) },
                                )
                            )
                        },
                    )
                }
            }

            if (favSurahs.isNotEmpty() || favReciters.isNotEmpty()) {
                item(key = "favorites-header") {
                    HomeSectionHeader(
                        title = stringResource(R.string.home_favorites),
                        actionLabel = stringResource(R.string.action_see_all),
                        onAction = onOpenFavorites,
                    )
                }

                if (favSurahs.isNotEmpty()) {
                    item(key = "fav-surahs-sub") {
                        HomeSubLabel(
                            title = stringResource(R.string.home_surahs),
                            count = formatNumber(favSurahs.size, isArabic),
                        )
                    }
                    items(
                        items = favSurahs.take(3),
                        key = { "fav-surah-${it.recording.provider}:${it.recording.editionId}:${it.recording.chapterId}" },
                    ) { entry ->
                        val rec = entry.recording
                        val item = catalog.item(rec)
                        val isAvailable = !catalogState.isLoaded || item != null
                        val chapter = catalog.chapter(rec.chapterId)
                        val title = chapter?.displayName(isArabic)
                            ?: stringResource(R.string.surah_fallback_name, formatNumber(rec.chapterId, isArabic))
                        val isCurrent = currentRecording?.sameTrack(rec) == true

                        SurahRow(
                            chapterId = rec.chapterId,
                            title = title,
                            arabicSecondaryTitle = chapter?.secondaryName(isArabic),
                            subtitle = "${catalog.reciterName(rec, isArabic)} · ${rec.displayStyle(isArabic)}",
                            isCurrent = isCurrent,
                            isAvailable = isAvailable,
                            audioUrl = item?.audioUrl,
                            surahLengths = surahLengths,
                            onClick = {
                                if (item != null) {
                                    val idx = favPlayableQueue.indexOf(item).coerceAtLeast(0)
                                    nowPlaying.play(
                                        favPlayableQueue,
                                        startingAt = idx,
                                        title = resources.getString(R.string.home_favorites),
                                    )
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
                                    )
                                )
                            },
                        )
                    }
                }

                if (favReciters.isNotEmpty()) {
                    item(key = "fav-reciters-sub") {
                        HomeSubLabel(
                            title = stringResource(R.string.home_reciters),
                            count = formatNumber(favReciters.size, isArabic),
                        )
                    }
                    item(key = "fav-reciters-strip") {
                        LazyRow(
                            contentPadding = PaddingValues(horizontal = 16.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                        ) {
                            items(
                                items = favReciters.take(4),
                                key = { "fav-reciter-${it.provider}:${it.reciterId}" },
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
                                    )
                                    Text(
                                        text = favReciter.displayName(isArabic),
                                        style = MaterialTheme.typography.bodySmall,
                                        fontWeight = FontWeight.Medium,
                                        textAlign = TextAlign.Center,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.fillMaxWidth(),
                                    )
                                }
                            }
                        }
                    }
                }
            }

            if (catalogState.featuredReciters.isNotEmpty()) {
                item(key = "featured-header") {
                    HomeSectionHeader(
                        title = stringResource(R.string.home_featured_reciters),
                        count = formatNumber(catalogState.featuredReciters.size, isArabic),
                        actionLabel = stringResource(R.string.action_see_all),
                        onAction = onSeeAllReciters,
                    )
                }

                val featured = catalogState.featuredReciters
                if (hasPersonalContent && !isExpandedWidth) {
                    item(key = "featured-strip") {
                        LazyRow(
                            contentPadding = PaddingValues(horizontal = 16.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                        ) {
                            items(
                                items = featured,
                                key = { "featured-strip-${it.provider}:${it.id}" },
                            ) { reciter ->
                                FeaturedReciterCard(
                                    reciter = reciter,
                                    catalog = catalog,
                                    isFavorite = favReciterKeys.contains(CatalogKey(reciter.provider, reciter.id)),
                                    onOpen = { onOpenReciter(reciter.provider, reciter.id) },
                                    onPlay = { edition ->
                                        val q = catalog.queue(edition)
                                        if (q.isNotEmpty()) nowPlaying.play(q)
                                    },
                                    onToggleFavorite = { userLibrary.toggleFavorite(reciter) },
                                    modifier = Modifier.width(164.dp),
                                )
                            }
                        }
                    }
                } else {
                    val columns = if (isExpandedWidth) 3 else 2
                    val rows = featured.chunked(columns)
                    itemsIndexed(
                        items = rows,
                        key = { rowIdx, _ -> "featured-grid-row-$rowIdx" },
                    ) { _, rowReciters ->
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(horizontal = 16.dp, vertical = 6.dp),
                        ) {
                            rowReciters.forEach { reciter ->
                                FeaturedReciterCard(
                                    reciter = reciter,
                                    catalog = catalog,
                                    isFavorite = favReciterKeys.contains(CatalogKey(reciter.provider, reciter.id)),
                                    onOpen = { onOpenReciter(reciter.provider, reciter.id) },
                                    onPlay = { edition ->
                                        val q = catalog.queue(edition)
                                        if (q.isNotEmpty()) nowPlaying.play(q)
                                    },
                                    onToggleFavorite = { userLibrary.toggleFavorite(reciter) },
                                    modifier = Modifier.weight(1f),
                                )
                            }
                            repeat(columns - rowReciters.size) {
                                Spacer(modifier = Modifier.weight(1f))
                            }
                        }
                    }
                }
            } else if (catalogState.isLoaded) {
                item(key = "no-featured") {
                    Text(
                        text = stringResource(R.string.home_no_featured),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.padding(horizontal = 20.dp, vertical = 16.dp),
                    )
                }
            }
        }
    }
}

@Composable
private fun FeaturedReciterCard(
    reciter: Reciter,
    catalog: Catalog,
    isFavorite: Boolean,
    onOpen: () -> Unit,
    onPlay: (RecitationEdition) -> Unit,
    onToggleFavorite: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val isArabic = isArabicUi()
    val preferred = catalog.preferredEdition(reciter)
    ReciterCard(
        reciter = reciter,
        stylesSummary = catalog.styles(reciter, isArabic),
        hasSync = catalog.hasSync(reciter),
        isFavorite = isFavorite,
        resolvedEdition = preferred,
        onOpen = onOpen,
        onPlay = preferred?.let { edition -> { onPlay(edition) } },
        onToggleFavorite = onToggleFavorite,
        modifier = modifier,
    )
}

@Composable
private fun HomeSearchBar(
    onSearchTap: () -> Unit,
    onSettingsTap: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Surface(
        shape = RoundedCornerShape(28.dp),
        color = MaterialTheme.colorScheme.surfaceContainerHigh,
        modifier = modifier
            .fillMaxWidth()
            .heightIn(min = 54.dp),
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .padding(start = 18.dp, end = 6.dp),
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier
                    .weight(1f)
                    .heightIn(min = 54.dp)
                    .clickable(onClick = onSearchTap)
                    .padding(vertical = 8.dp),
            ) {
                Icon(
                    imageVector = Icons.Rounded.Search,
                    contentDescription = null,
                    tint = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.size(20.dp),
                )
                Text(
                    text = stringResource(R.string.home_search_placeholder),
                    style = MaterialTheme.typography.bodyLarge,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
            IconButton(onClick = onSettingsTap) {
                Icon(
                    imageVector = Icons.Rounded.Settings,
                    contentDescription = stringResource(R.string.settings_title),
                    tint = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }
    }
}

@Composable
private fun HomeSectionHeader(
    title: String,
    count: String? = null,
    actionLabel: String? = null,
    onAction: (() -> Unit)? = null,
) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .padding(start = 20.dp, end = 10.dp, top = 20.dp, bottom = 6.dp),
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.titleLarge,
            fontWeight = FontWeight.Medium,
            modifier = Modifier.semantics { heading() },
        )
        if (!count.isNullOrBlank()) {
            Spacer(modifier = Modifier.width(8.dp))
            Text(
                text = count,
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        Spacer(modifier = Modifier.weight(1f))
        if (!actionLabel.isNullOrBlank() && onAction != null) {
            TextButton(onClick = onAction) {
                Text(text = actionLabel, fontWeight = FontWeight.Medium)
            }
        }
    }
}

@Composable
private fun HomeSubLabel(
    title: String,
    count: String? = null,
) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp),
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = 20.dp, vertical = 6.dp),
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.labelLarge,
            fontWeight = FontWeight.SemiBold,
            color = MaterialTheme.colorScheme.primary,
        )
        if (!count.isNullOrBlank()) {
            Text(
                text = count,
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}
