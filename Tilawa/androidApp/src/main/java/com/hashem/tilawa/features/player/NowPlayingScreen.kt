package com.hashem.tilawa.features.player

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.displayCutoutPadding
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.Warning
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.designsystem.ObsidianGlowBackdrop
import com.hashem.tilawa.designsystem.SurahCalligraphyGlyph
import com.hashem.tilawa.designsystem.TilawaDarkStageTheme
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaStageColors
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.formatRemainingTime
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.designsystem.shortName
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.NowPlayingState
import com.hashem.tilawa.playback.PlaybackClockState
import com.hashem.tilawa.playback.PlaybackState
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.StateFlow
import kotlin.math.abs

@Composable
fun NowPlayingScreen(
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    onCollapse: () -> Unit,
    onOpenQueue: () -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    modifier: Modifier = Modifier,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val playerState by nowPlaying.playbackState.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val item = state.current
    val isCompactHeight = LocalConfiguration.current.screenHeightDp < 540
    val fontScale = LocalDensity.current.fontScale

    TilawaDarkStageTheme {
        val stage = TilawaTheme.stage
        Box(modifier = modifier.fillMaxSize()) {
            ObsidianGlowBackdrop(
                modifier = Modifier.fillMaxSize(),
                isHeroStage = true,
            )

            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .statusBarsPadding()
                    .navigationBarsPadding()
                    .displayCutoutPadding()
                    .padding(bottom = if (isCompactHeight) 8.dp else 16.dp),
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 8.dp, vertical = if (isCompactHeight) 2.dp else 6.dp),
                ) {
                    IconButton(onClick = onCollapse) {
                        Icon(
                            imageVector = Icons.Rounded.KeyboardArrowDown,
                            contentDescription = stringResource(R.string.action_collapse),
                            tint = Color.White,
                            modifier = Modifier.size(28.dp),
                        )
                    }
                    Column(
                        horizontalAlignment = Alignment.CenterHorizontally,
                        modifier = Modifier.weight(1f),
                    ) {
                        Text(
                            text = stringResource(R.string.player_playing_from).uppercase(),
                            style = MaterialTheme.typography.labelSmall,
                            color = stage.secondaryText,
                            maxLines = 1,
                        )
                        if (item != null) {
                            Text(
                                text = "${item.reciter.displayName(isArabic)} · ${item.edition.riwayah.shortName(isArabic)}",
                                style = MaterialTheme.typography.labelLarge,
                                color = Color.White,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                        }
                    }
                    IconButton(
                        enabled = item != null,
                        onClick = {
                            val current = item ?: return@IconButton
                            onOpenActions(
                                SurahActionRequest(
                                    recording = current.recording,
                                    isAvailable = true,
                                    showsQueueInsertion = false,
                                    onGoToReciter = {
                                        onOpenReciter(current.reciter.provider, current.reciter.id)
                                    },
                                    onGoToRecording = {
                                        onOpenRecording(
                                            current.edition.provider,
                                            current.reciter.id,
                                            current.edition.id,
                                            current.chapter.id,
                                        )
                                    },
                                )
                            )
                        },
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.MoreVert,
                            contentDescription = stringResource(R.string.action_more),
                            tint = Color.White,
                        )
                    }
                }

                if (isCompactHeight) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .weight(1f)
                            .padding(horizontal = 12.dp),
                    ) {
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .weight(0.40f)
                                .fillMaxHeight()
                                .padding(12.dp),
                        ) {
                            if (item != null) {
                                SurahCalligraphyGlyph(
                                    chapterId = item.chapter.id,
                                    widthFill = 0.85f,
                                    heightFill = 0.72f,
                                    fallbackText = formatNumber(item.chapter.id, isArabic),
                                    modifier = Modifier.fillMaxSize(),
                                )
                            }
                        }

                        Column(
                            verticalArrangement = Arrangement.Center,
                            modifier = Modifier
                                .weight(0.60f)
                                .fillMaxHeight()
                                .verticalScroll(rememberScrollState()),
                        ) {
                            NowPlayingControlsColumn(
                                state = state,
                                playerState = playerState,
                                collections = collections,
                                nowPlaying = nowPlaying,
                                userLibrary = userLibrary,
                                stage = stage,
                                isArabic = isArabic,
                                isCompact = true,
                                onOpenQueue = onOpenQueue,
                                onOpenReciter = onOpenReciter,
                                onOpenRecording = onOpenRecording,
                            )
                        }
                    }
                } else {
                    BoxWithConstraints(
                        modifier = Modifier
                            .fillMaxWidth()
                            .weight(1f),
                    ) {
                        val needsVerticalScroll = fontScale > 1.25f || maxHeight < 520.dp
                        if (needsVerticalScroll) {
                            Column(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .verticalScroll(rememberScrollState()),
                            ) {
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .height(160.dp)
                                        .padding(horizontal = 32.dp, vertical = 8.dp),
                                ) {
                                    if (item != null) {
                                        SurahCalligraphyGlyph(
                                            chapterId = item.chapter.id,
                                            widthFill = 0.85f,
                                            heightFill = 0.72f,
                                            fallbackText = formatNumber(item.chapter.id, isArabic),
                                            modifier = Modifier.fillMaxSize(),
                                        )
                                    }
                                }
                                NowPlayingControlsColumn(
                                    state = state,
                                    playerState = playerState,
                                    collections = collections,
                                    nowPlaying = nowPlaying,
                                    userLibrary = userLibrary,
                                    stage = stage,
                                    isArabic = isArabic,
                                    isCompact = false,
                                    onOpenQueue = onOpenQueue,
                                    onOpenReciter = onOpenReciter,
                                    onOpenRecording = onOpenRecording,
                                )
                            }
                        } else {
                            Column(modifier = Modifier.fillMaxSize()) {
                                // Center calligraphy stage (no bounding card box)
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .weight(1f)
                                        .padding(horizontal = 32.dp, vertical = 12.dp),
                                ) {
                                    if (item != null) {
                                        SurahCalligraphyGlyph(
                                            chapterId = item.chapter.id,
                                            widthFill = 0.85f,
                                            heightFill = 0.72f,
                                            fallbackText = formatNumber(item.chapter.id, isArabic),
                                            modifier = Modifier.fillMaxSize(),
                                        )
                                    }
                                }
                                NowPlayingControlsColumn(
                                    state = state,
                                    playerState = playerState,
                                    collections = collections,
                                    nowPlaying = nowPlaying,
                                    userLibrary = userLibrary,
                                    stage = stage,
                                    isArabic = isArabic,
                                    isCompact = false,
                                    onOpenQueue = onOpenQueue,
                                    onOpenReciter = onOpenReciter,
                                    onOpenRecording = onOpenRecording,
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun NowPlayingControlsColumn(
    state: NowPlayingState,
    playerState: PlaybackState,
    collections: List<RecitationCollection>,
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    stage: TilawaStageColors,
    isArabic: Boolean,
    isCompact: Boolean,
    onOpenQueue: () -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
) {
    val item = state.current
    val horizontalPad = if (isCompact) 12.dp else 24.dp

    if (item != null) {
        val isFav = remember(collections, item) {
            userLibrary.isFavorite(item.recording)
        }
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = horizontalPad),
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.clickable {
                        onOpenRecording(
                            item.edition.provider,
                            item.reciter.id,
                            item.edition.id,
                            item.chapter.id,
                        )
                    },
                ) {
                    Text(
                        text = item.chapter.displayName(isArabic),
                        style = MaterialTheme.typography.headlineSmall,
                        fontWeight = FontWeight.Bold,
                        color = Color.White,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier
                            .weight(1f, fill = false)
                            .semantics { heading() },
                    )
                    val secondary = item.chapter.secondaryName(isArabic)
                    if (!secondary.isNullOrBlank()) {
                        Text(
                            text = secondary,
                            style = MaterialTheme.typography.titleMedium.copy(
                                textDirection = TextDirection.Rtl,
                            ),
                            color = stage.secondaryText,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                }
                Text(
                    text = "${item.reciter.displayName(isArabic)} · ${item.edition.recordingName(isArabic)} · ${item.edition.riwayah.shortName(isArabic)}",
                    style = MaterialTheme.typography.bodyMedium,
                    color = stage.secondaryText,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.clickable {
                        onOpenReciter(item.reciter.provider, item.reciter.id)
                    },
                )
            }

            IconButton(onClick = { userLibrary.toggleFavorite(item.recording) }) {
                Icon(
                    imageVector = if (isFav) Icons.Rounded.Star else TilawaIcons.StarBorder,
                    contentDescription = stringResource(
                        if (isFav) R.string.action_remove_from_favorites else R.string.action_add_to_favorites
                    ),
                    tint = if (isFav) stage.stageAccent else stage.secondaryText,
                    modifier = Modifier.size(26.dp),
                )
            }
        }

        Spacer(modifier = Modifier.height(if (isCompact) 4.dp else 10.dp))

        NowPlayingTimeRule(
            trackKey = state.currentId ?: item.recording,
            clockFlow = nowPlaying.playbackClock,
            stageAccent = stage.stageAccent,
            secondaryText = stage.secondaryText,
            onSeekMs = nowPlaying::seekTo,
            horizontalPadding = if (isCompact) 10.dp else 22.dp,
        )
    }

    if (state.errorMessage != null) {
        Surface(
            shape = RoundedCornerShape(16.dp),
            color = Color(0x2EFF6961),
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = horizontalPad, vertical = 8.dp)
                .semantics { liveRegion = LiveRegionMode.Polite },
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp),
                modifier = Modifier.padding(start = 14.dp, end = 8.dp, top = 6.dp, bottom = 6.dp),
            ) {
                Icon(
                    imageVector = Icons.Rounded.Warning,
                    contentDescription = null,
                    tint = Color(0xFFFFB0AA),
                    modifier = Modifier.size(18.dp),
                )
                Text(
                    text = state.errorMessage.orEmpty(),
                    style = MaterialTheme.typography.bodySmall,
                    color = Color(0xFFFFB0AA),
                    modifier = Modifier.weight(1f),
                )
                Button(
                    onClick = nowPlaying::retry,
                    shape = CircleShape,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = Color.White,
                        contentColor = Color(0xFF121315),
                    ),
                    contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp),
                    modifier = Modifier.heightIn(min = 48.dp),
                ) {
                    Text(
                        text = stringResource(R.string.action_retry),
                        style = MaterialTheme.typography.labelMedium,
                        fontWeight = FontWeight.SemiBold,
                    )
                }
            }
        }
    }

    // Transport controls strictly LTR in all locales
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(if (isCompact) 24.dp else 32.dp, Alignment.CenterHorizontally),
            modifier = Modifier
                .fillMaxWidth()
                .padding(top = if (isCompact) 6.dp else 12.dp, bottom = if (isCompact) 4.dp else 8.dp),
        ) {
            IconButton(
                onClick = nowPlaying::previousSurah,
                enabled = item != null,
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.SkipPrevious,
                    contentDescription = stringResource(R.string.player_previous_surah),
                    tint = Color.White.copy(alpha = if (item != null) 1f else 0.35f),
                    modifier = Modifier.size(36.dp),
                )
            }

            val isLoadingPlayback = (state.isLoading && state.pendingAutoplay) || playerState.isLoadingIndicator
            val isActivelyPlaying = playerState.isPlaying || (state.isLoading && state.pendingAutoplay)
            val primaryActionLabel = when {
                state.errorMessage != null -> stringResource(R.string.action_retry)
                isActivelyPlaying -> stringResource(R.string.player_pause)
                else -> stringResource(R.string.player_play)
            }
            val loadingLabel = stringResource(R.string.player_loading)
            Surface(
                onClick = {
                    if (state.errorMessage != null) nowPlaying.retry() else nowPlaying.togglePlay()
                },
                enabled = state.canPlay,
                shape = RoundedCornerShape(26.dp),
                color = stage.stageAccent,
                contentColor = stage.stageOnAccent,
                modifier = Modifier
                    .size(
                        width = if (isCompact) 76.dp else 88.dp,
                        height = if (isCompact) 56.dp else 68.dp,
                    )
                    .semantics(mergeDescendants = true) {
                        contentDescription = primaryActionLabel
                        if (isLoadingPlayback) {
                            stateDescription = loadingLabel
                        }
                    },
            ) {
                Box(contentAlignment = Alignment.Center) {
                    when {
                        isLoadingPlayback -> CircularProgressIndicator(
                            modifier = Modifier.size(26.dp),
                            strokeWidth = 2.5.dp,
                            color = stage.stageOnAccent,
                        )
                        isActivelyPlaying -> Icon(
                            imageVector = TilawaIcons.Pause,
                            contentDescription = null,
                            modifier = Modifier.size(34.dp),
                        )
                        else -> Icon(
                            imageVector = Icons.Rounded.PlayArrow,
                            contentDescription = null,
                            modifier = Modifier.size(34.dp),
                        )
                    }
                }
            }

            IconButton(
                onClick = nowPlaying::nextSurah,
                enabled = state.hasNextSurah,
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.SkipNext,
                    contentDescription = stringResource(R.string.player_next_surah),
                    tint = Color.White.copy(alpha = if (state.hasNextSurah) 1f else 0.35f),
                    modifier = Modifier.size(36.dp),
                )
            }
        }
    }

    if (state.showsLens && state.spans.isNotEmpty() && item != null) {
        AyahLensBand(
            clockFlow = nowPlaying.playbackClock,
            spans = state.spans,
            versesCount = item.chapter.versesCount,
            onSeekMs = nowPlaying::seekTo,
            onPreviousAyah = nowPlaying::previousAyah,
            onNextAyah = nowPlaying::nextAyah,
            modifier = Modifier.padding(top = 4.dp),
        )
    } else {
        Spacer(modifier = Modifier.height(if (isCompact) 8.dp else 16.dp))
    }

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.End,
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = horizontalPad, vertical = if (isCompact) 6.dp else 10.dp),
    ) {
        Surface(
            onClick = onOpenQueue,
            shape = CircleShape,
            color = Color.White.copy(alpha = 0.12f),
            contentColor = Color.White,
            modifier = Modifier.heightIn(min = 48.dp),
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier.padding(horizontal = 16.dp, vertical = 10.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.QueueMusic,
                    contentDescription = null,
                    modifier = Modifier.size(20.dp),
                )
                Text(
                    text = stringResource(R.string.player_up_next),
                    style = MaterialTheme.typography.labelLarge,
                    fontWeight = FontWeight.Medium,
                )
            }
        }
    }
}

@Composable
private fun NowPlayingTimeRule(
    trackKey: Any?,
    clockFlow: StateFlow<PlaybackClockState>,
    stageAccent: Color,
    secondaryText: Color,
    onSeekMs: (Long) -> Unit,
    horizontalPadding: androidx.compose.ui.unit.Dp = 22.dp,
) {
    val clock by clockFlow.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    var isDragging by remember(trackKey) { mutableStateOf(false) }
    var dragValueMs by remember(trackKey) { mutableFloatStateOf(0f) }
    var holdTargetMs by remember(trackKey) { mutableStateOf<Long?>(null) }

    LaunchedEffect(holdTargetMs) {
        if (holdTargetMs != null) {
            delay(3_000L)
            holdTargetMs = null
        }
    }

    LaunchedEffect(clock.elapsedMs, holdTargetMs, isDragging) {
        val held = holdTargetMs
        if (!isDragging && held != null && abs(clock.elapsedMs - held) < 750L) {
            holdTargetMs = null
        }
    }

    val duration = clock.durationMs.coerceAtLeast(1L).toFloat()
    val activeMs = when {
        isDragging -> dragValueMs.toLong()
        holdTargetMs != null -> holdTargetMs ?: clock.elapsedMs
        else -> clock.elapsedMs
    }
    val shownMs = activeMs.coerceIn(0L, clock.durationMs.coerceAtLeast(0L))
    val sliderValue = when {
        isDragging -> dragValueMs
        holdTargetMs != null -> (holdTargetMs ?: clock.elapsedMs).toFloat()
        else -> clock.elapsedMs.toFloat()
    }.coerceIn(0f, duration)

    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = horizontalPadding),
        ) {
            val sliderLabel = stringResource(R.string.player_position)
            val sliderStateLabel = if (clock.durationMs > 0L) {
                stringResource(
                    R.string.player_time_of,
                    formatClockTime(shownMs, isArabic),
                    formatClockTime(clock.durationMs, isArabic),
                )
            } else {
                ""
            }
            Slider(
                value = sliderValue,
                onValueChange = { value ->
                    isDragging = true
                    dragValueMs = value
                    holdTargetMs = null
                },
                onValueChangeFinished = {
                    val target = dragValueMs.toLong().coerceIn(0L, clock.durationMs.coerceAtLeast(0L))
                    isDragging = false
                    holdTargetMs = target
                    onSeekMs(target)
                },
                enabled = clock.durationMs > 0L,
                valueRange = 0f..duration,
                colors = SliderDefaults.colors(
                    thumbColor = stageAccent,
                    activeTrackColor = stageAccent,
                    inactiveTrackColor = Color.White.copy(alpha = 0.22f),
                ),
                modifier = Modifier.semantics {
                    contentDescription = sliderLabel
                    if (sliderStateLabel.isNotEmpty()) {
                        stateDescription = sliderStateLabel
                    }
                },
            )
            Row(
                horizontalArrangement = Arrangement.SpaceBetween,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 4.dp),
            ) {
                Text(
                    text = formatClockTime(shownMs, isArabic),
                    style = MaterialTheme.typography.labelSmall,
                    color = secondaryText,
                )
                Text(
                    text = if (clock.durationMs > 0L) {
                        formatRemainingTime(shownMs, clock.durationMs, isArabic)
                    } else {
                        "--:--"
                    },
                    style = MaterialTheme.typography.labelSmall,
                    color = secondaryText,
                )
            }
        }
    }
}
