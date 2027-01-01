package com.hashem.tilawa.features.reciterdetail

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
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
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CenterAlignedTopAppBar
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.PrimaryScrollableTabRow
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Tab
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.PlatformTextStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.DownloadButton
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.StatusBarProtection
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.CapabilityTag
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.ObsidianGlowBackdrop
import com.hashem.tilawa.designsystem.ReciterArtworkFont
import com.hashem.tilawa.designsystem.TilawaDarkStageTheme
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.localizedMessage
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ReciterDetailScreen(
    viewModel: ReciterDetailViewModel,
    catalog: Catalog,
    userLibrary: UserLibrary,
    nowPlaying: NowPlaying,
    surahLengths: SurahLengths,
    onBack: () -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    showBackButton: Boolean = true,
    modifier: Modifier = Modifier,
) {
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val inputs by viewModel.inputs.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val nowPlayingState by nowPlaying.state.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()

    val snapshot = remember(catalogState, inputs, isArabic) {
        viewModel.buildSnapshot(catalogState, inputs, isArabic)
    }

    val listState = rememberLazyListState()
    LaunchedEffect(inputs.highlightedChapterId, snapshot.fullQueue) {
        val targetChapterId = inputs.highlightedChapterId ?: return@LaunchedEffect
        val indexInShown = snapshot.shownIndices.indexOfFirst {
            snapshot.fullQueue[it].chapter.id == targetChapterId
        }
        if (indexInShown >= 3) {
            listState.animateScrollToItem(index = indexInShown + 1)
        }
    }

    val reciter = snapshot.reciter
    val isFavorite = remember(collections, reciter) {
        reciter != null && userLibrary.isFavorite(reciter)
    }
    val searchFocusRequester = remember { FocusRequester() }
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val bottomInset = LocalMiniPlayerInset.current

    LaunchedEffect(inputs.isSearchVisible) {
        if (inputs.isSearchVisible) {
            try {
                searchFocusRequester.requestFocus()
            } catch (_: Exception) {
            }
        }
    }

    val scrollBehavior = TopAppBarDefaults.enterAlwaysScrollBehavior(
        scrollableState = listState,
        canScroll = {
            catalogState.isLoaded &&
                !inputs.isSearchVisible &&
                (listState.canScrollForward || listState.canScrollBackward)
        },
    )
    val density = LocalDensity.current
    val heroNameThresholdPx = with(density) { 180.dp.toPx() }
    val showBarTitle by remember(heroNameThresholdPx) {
        derivedStateOf {
            listState.firstVisibleItemIndex > 0 || listState.firstVisibleItemScrollOffset > heroNameThresholdPx
        }
    }

    LaunchedEffect(catalogState.isLoaded, inputs.isSearchVisible) {
        if (!catalogState.isLoaded || inputs.isSearchVisible) {
            scrollBehavior.state.heightOffset = 0f
            if (!catalogState.isLoaded) {
                scrollBehavior.state.contentOffset = 0f
            }
        }
    }

    TilawaDarkStageTheme {
        val stageTopColor = TilawaTheme.stage.obsidianTop
        Box(modifier = modifier.fillMaxSize()) {
            ObsidianGlowBackdrop(
                modifier = Modifier.fillMaxSize(),
                isHeroStage = true,
            )

            Scaffold(
                containerColor = Color.Transparent,
                contentWindowInsets = WindowInsets(0),
                topBar = {
                    val barAlpha = if (inputs.isSearchVisible) 1f else 1f - scrollBehavior.state.collapsedFraction
                    val searchHeaderBg = if (scrollBehavior.state.overlappedFraction > 0.01f) {
                        stageTopColor
                    } else {
                        Color.Transparent
                    }
                    Column(
                        modifier = if (inputs.isSearchVisible) {
                            Modifier
                                .fillMaxWidth()
                                .background(searchHeaderBg)
                        } else {
                            Modifier.fillMaxWidth()
                        },
                    ) {
                        CenterAlignedTopAppBar(
                            title = {
                                if (showBarTitle && reciter != null) {
                                    Text(
                                        text = reciter.displayName(isArabic),
                                        color = Color.White,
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
                                            tint = Color.White,
                                        )
                                    }
                                }
                            },
                            colors = TopAppBarDefaults.topAppBarColors(
                                containerColor = Color.Transparent,
                                scrolledContainerColor = stageTopColor.copy(alpha = barAlpha),
                            ),
                            actions = {
                                IconButton(
                                    enabled = catalogState.isLoaded,
                                    onClick = viewModel::toggleSearch,
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.Search,
                                        contentDescription = stringResource(R.string.reciter_find_surah),
                                        tint = Color.White,
                                    )
                                }

                            },
                            scrollBehavior = scrollBehavior,
                        )

                        if (inputs.isSearchVisible) {
                            SurahSearchField(
                                query = inputs.surahQuery,
                                onQueryChange = viewModel::setSurahQuery,
                                focusRequester = searchFocusRequester,
                                modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp),
                            )
                        }
                    }
                },
                modifier = Modifier
                    .fillMaxSize()
                    .nestedScroll(scrollBehavior.nestedScrollConnection),
            ) { innerPadding ->
                Box(modifier = Modifier.fillMaxSize()) {
                    when {
                        !catalogState.isLoaded && catalogState.hasFailure -> {
                            StateMessage(
                                icon = TilawaIcons.CloudOff,
                                title = stringResource(R.string.catalog_error_title),
                                message = catalogState.failure?.localizedMessage(context)
                                    ?: stringResource(R.string.catalog_error_message),
                                actionLabel = stringResource(R.string.action_try_again),
                                onAction = { scope.launch { catalog.load(forceRetry = true) } },
                                modifier = Modifier
                                    .fillMaxSize()
                                    .padding(top = innerPadding.calculateTopPadding(), bottom = bottomInset),
                            )
                        }

                        !catalogState.isLoaded -> {
                            Box(
                                contentAlignment = Alignment.Center,
                                modifier = Modifier
                                    .fillMaxSize()
                                    .padding(top = innerPadding.calculateTopPadding(), bottom = bottomInset),
                            ) {
                                CircularProgressIndicator()
                            }
                        }

                        else -> {
                            LazyColumn(
                                state = listState,
                                contentPadding = PaddingValues(
                                    top = innerPadding.calculateTopPadding(),
                                    bottom = 24.dp + bottomInset,
                                ),
                                modifier = Modifier.fillMaxSize(),
                                ) {
                                item(key = "hero-and-controls") {
                                    Column(modifier = Modifier.fillMaxWidth()) {
                                        if (reciter != null) {
                                            ReciterHeroSection(
                                                artworkName = reciter.artworkName,
                                                displayName = reciter.displayName(isArabic),
                                                isFavorite = isFavorite,
                                                canStart = snapshot.openEdition != null && snapshot.fullQueue.isNotEmpty(),
                                                onToggleFavorite = { userLibrary.toggleFavorite(reciter) },
                                                onStart = {
                                                    if (snapshot.fullQueue.isNotEmpty()) {
                                                        nowPlaying.play(snapshot.fullQueue, startingAt = 0)
                                                    }
                                                },
                                                download = {
                                                    DownloadButton(
                                                        title = stringResource(R.string.download_sheet_recording),
                                                        detail = snapshot.openEdition?.let {
                                                            "${reciter.displayName(isArabic)} · ${it.riwayah.displayName(isArabic)} · ${it.recordingName(isArabic)}"
                                                        },
                                                        items = snapshot.fullQueue,
                                                    )
                                                },
                                            )
                                        }

                                        if (snapshot.tabs.isNotEmpty()) {
                                            RiwayahTabsBar(
                                                tabs = snapshot.tabs,
                                                selectedIndex = snapshot.activeTabIndex,
                                                onSelectTab = viewModel::selectTab,
                                            )
                                        }

                                        val activeTab = snapshot.tabs.getOrNull(snapshot.activeTabIndex)
                                        if (activeTab != null && activeTab.editions.size > 1) {
                                            Row(
                                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                                                modifier = Modifier
                                                    .fillMaxWidth()
                                                    .horizontalScroll(rememberScrollState())
                                                    .padding(horizontal = 16.dp, vertical = 10.dp),
                                            ) {
                                                activeTab.editions.forEachIndexed { idx, edition ->
                                                    val selected = snapshot.openEdition?.id == edition.id &&
                                                        snapshot.openEdition.provider == edition.provider
                                                    FilterChip(
                                                        selected = selected,
                                                        onClick = { viewModel.selectEdition(edition) },
                                                        label = { Text(snapshot.chipNames.getOrElse(idx) { edition.recordingName(isArabic) }) },
                                                        leadingIcon = if (selected) {
                                                            {
                                                                Icon(
                                                                    imageVector = Icons.Rounded.Check,
                                                                    contentDescription = null,
                                                                    modifier = Modifier.size(16.dp),
                                                                )
                                                            }
                                                        } else {
                                                            null
                                                        },
                                                    )
                                                }
                                            }
                                        }

                                        snapshot.openEdition?.let { open ->
                                            EditionSummaryRow(
                                                edition = open,
                                                isDefault = open.id == snapshot.preferredEditionId,
                                                hasSurahs = snapshot.fullQueue.isNotEmpty(),
                                                isArabic = isArabic,
                                            )
                                        }
                                    }
                                }

                                when {
                                    snapshot.isUnavailableLink -> {
                                        item(key = "unavailable-link") {
                                            StateMessage(
                                                icon = TilawaIcons.GraphicEq,
                                                title = stringResource(R.string.reciter_recording_unavailable),
                                            )
                                        }
                                    }

                                    snapshot.isEmptyCatalog -> {
                                        item(key = "empty-editions") {
                                            StateMessage(
                                                icon = TilawaIcons.GraphicEq,
                                                title = stringResource(R.string.reciter_no_recordings),
                                            )
                                        }
                                    }

                                    snapshot.shownIndices.isEmpty() -> {
                                        item(key = "no-surahs") {
                                            if (snapshot.fullQueue.isEmpty()) {
                                                StateMessage(
                                                    icon = TilawaIcons.GraphicEq,
                                                    title = stringResource(R.string.reciter_no_surahs_in_edition),
                                                )
                                            } else {
                                                StateMessage(
                                                    icon = Icons.Rounded.Search,
                                                    title = stringResource(R.string.reciter_no_surah_match, inputs.surahQuery),
                                                    message = stringResource(R.string.reciter_no_surah_match_hint),
                                                )
                                            }
                                        }
                                    }

                                    else -> {
                                        itemsIndexed(
                                            items = snapshot.shownIndices,
                                            key = { _, queueIdx ->
                                                val item = snapshot.fullQueue[queueIdx]
                                                "${item.edition.provider}:${item.edition.id}:${item.chapter.id}"
                                            },
                                        ) { _, queueIdx ->
                                            val item = snapshot.fullQueue[queueIdx]
                                            val recording = item.recording
                                            val isCurrent = nowPlayingState.current?.recording?.sameTrack(recording) == true
                                            val isRowFav = userLibrary.isFavorite(recording)
                                            val ayahCountText = pluralStringResource(
                                                R.plurals.ayah_count,
                                                item.chapter.versesCount,
                                                formatNumber(item.chapter.versesCount, isArabic),
                                            )

                                            SurahRow(
                                                chapterId = item.chapter.id,
                                                title = item.chapter.displayName(isArabic),
                                                arabicSecondaryTitle = item.chapter.secondaryName(isArabic),
                                                subtitle = ayahCountText,
                                                isCurrent = isCurrent,
                                                isFavorite = isRowFav,
                                                audioUrl = item.audioUrl,
                                                surahLengths = surahLengths,
                                                downloadRecording = recording,
                                                onClick = {
                                                    nowPlaying.play(snapshot.fullQueue, startingAt = queueIdx)
                                                },
                                                onMoreClick = {
                                                    onOpenActions(
                                                        SurahActionRequest(
                                                            recording = recording,
                                                            isAvailable = true,
                                                            showsQueueInsertion = true,
                                                            onPlayNext = { nowPlaying.enqueue(item, next = true) },
                                                            onAddToQueue = { nowPlaying.enqueue(item, next = false) },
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

                    StatusBarProtection(
                        color = stageTopColor.copy(alpha = 0.90f),
                        modifier = Modifier.align(Alignment.TopCenter),
                    )
                }
            }
        }
    }
}

@Composable
private fun ReciterHeroSection(
    artworkName: String,
    displayName: String,
    isFavorite: Boolean,
    canStart: Boolean,
    onToggleFavorite: () -> Unit,
    onStart: () -> Unit,
    download: @Composable () -> Unit,
) {
    val wraps = artworkName.length > 12 && artworkName.contains(' ')
    val isArabicArtwork = artworkName.firstOrNull()?.code in 0x0600..0x06FF

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = 24.dp)
            .padding(bottom = 16.dp),
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .fillMaxWidth()
                .height(148.dp)
                .clearAndSetSemantics {},
        ) {
            val goldInk = TilawaTheme.stage.goldLeafInk
            BasicText(
                text = artworkName,
                maxLines = if (wraps) 2 else 1,
                autoSize = TextAutoSize.StepBased(
                    minFontSize = 24.sp,
                    maxFontSize = if (wraps) 54.sp else 76.sp,
                    stepSize = 1.sp,
                ),
                color = { goldInk },
                style = TextStyle(
                    fontFamily = ReciterArtworkFont,
                    textAlign = TextAlign.Center,
                    textDirection = if (isArabicArtwork) TextDirection.Rtl else TextDirection.Ltr,
                    lineHeight = if (wraps) 1.1.em else 1.2.em,
                    platformStyle = PlatformTextStyle(includeFontPadding = false),
                ),
                modifier = Modifier.padding(horizontal = 12.dp),
            )
        }

        Text(
            text = displayName,
            style = MaterialTheme.typography.headlineSmall,
            fontWeight = FontWeight.Medium,
            color = MaterialTheme.colorScheme.onSurface,
            textAlign = TextAlign.Center,
            maxLines = 2,
            overflow = TextOverflow.Ellipsis,
        )

        Spacer(modifier = Modifier.height(14.dp))

        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Surface(
                onClick = onToggleFavorite,
                shape = CircleShape,
                color = Color.Transparent,
                modifier = Modifier.size(48.dp),
            ) {
                Box(contentAlignment = Alignment.Center) {
                    Icon(
                        imageVector = if (isFavorite) Icons.Rounded.Star else TilawaIcons.StarBorder,
                        contentDescription = stringResource(
                            if (isFavorite) R.string.action_remove_from_favorites else R.string.action_add_to_favorites
                        ),
                        tint = if (isFavorite) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface,
                        modifier = Modifier.size(20.dp),
                    )
                }
            }

            Button(
                onClick = onStart,
                enabled = canStart,
                shape = CircleShape,
                colors = ButtonDefaults.buttonColors(
                    containerColor = MaterialTheme.colorScheme.primary,
                    contentColor = MaterialTheme.colorScheme.onPrimary,
                ),
                contentPadding = PaddingValues(horizontal = 22.dp, vertical = 10.dp),
                modifier = Modifier.heightIn(min = 48.dp),
            ) {
                Icon(
                    imageVector = Icons.Rounded.PlayArrow,
                    contentDescription = null,
                    modifier = Modifier.size(18.dp),
                )
                Spacer(modifier = Modifier.width(6.dp))
                Text(
                    text = stringResource(R.string.reciter_start),
                    fontWeight = FontWeight.Medium,
                )
            }

            if (canStart) download()
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun RiwayahTabsBar(
    tabs: List<RecordingTab>,
    selectedIndex: Int,
    onSelectTab: (RecordingTab) -> Unit,
) {
    if (tabs.size == 1) {
        val tab = tabs.first()
        Column(modifier = Modifier.fillMaxWidth()) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                modifier = Modifier.padding(horizontal = 18.dp, vertical = 12.dp),
            ) {
                Text(
                    text = tab.title,
                    style = MaterialTheme.typography.titleSmall,
                    fontWeight = FontWeight.SemiBold,
                    color = MaterialTheme.colorScheme.primary,
                )
                if (tab.subtitle.isNotEmpty()) {
                    Text(
                        text = tab.subtitle,
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
            HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant.copy(alpha = 0.5f))
        }
    } else {
        PrimaryScrollableTabRow(
            selectedTabIndex = selectedIndex.coerceIn(0, tabs.lastIndex),
            containerColor = Color.Transparent,
            edgePadding = 8.dp,
            divider = {
                HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant.copy(alpha = 0.5f))
            },
        ) {
            tabs.forEachIndexed { index, tab ->
                val selected = index == selectedIndex
                Tab(
                    selected = selected,
                    onClick = { onSelectTab(tab) },
                    text = {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(5.dp),
                        ) {
                            Text(
                                text = tab.title,
                                fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Medium,
                                color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                            if (tab.subtitle.isNotEmpty()) {
                                Text(
                                    text = tab.subtitle,
                                    style = MaterialTheme.typography.bodySmall,
                                    color = if (selected) {
                                        MaterialTheme.colorScheme.primary.copy(alpha = 0.8f)
                                    } else {
                                        MaterialTheme.colorScheme.onSurfaceVariant
                                    },
                                )
                            }
                        }
                    },
                )
            }
        }
    }
}

@Composable
private fun EditionSummaryRow(
    edition: RecitationEdition,
    isDefault: Boolean,
    hasSurahs: Boolean,
    isArabic: Boolean,
) {
    val count = edition.availableSurahCount
    val countStr = if (count < 114) {
        stringResource(R.string.surah_of_114, formatNumber(count, isArabic))
    } else {
        pluralStringResource(R.plurals.surah_count, count, formatNumber(count, isArabic))
    }

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = 18.dp, vertical = 10.dp),
    ) {
        if (isDefault) {
            CapabilityTag(text = stringResource(R.string.reciter_default_badge), isAccent = true)
        }
        Text(
            text = "${edition.recordingName(isArabic)} · $countStr",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.weight(1f),
        )
        if (hasSurahs) {
            if (edition.hasTiming) {
                CapabilityTag(
                    text = stringResource(R.string.reciter_verse_sync),
                    isAccent = true,
                    showSyncIcon = true,
                )
            } else {
                CapabilityTag(
                    text = stringResource(R.string.reciter_full_audio),
                    isAccent = false,
                )
            }
        }
    }
}

@Composable
private fun SurahSearchField(
    query: String,
    onQueryChange: (String) -> Unit,
    focusRequester: FocusRequester,
    modifier: Modifier = Modifier,
) {
    Surface(
        shape = RoundedCornerShape(24.dp),
        color = MaterialTheme.colorScheme.surfaceContainerHigh,
        modifier = modifier
            .fillMaxWidth()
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
                        text = stringResource(R.string.reciter_find_surah),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
                BasicTextField(
                    value = query,
                    onValueChange = onQueryChange,
                    singleLine = true,
                    textStyle = MaterialTheme.typography.bodyMedium.copy(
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
                        modifier = Modifier.size(18.dp),
                    )
                }
            }
        }
    }
}
