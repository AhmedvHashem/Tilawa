package com.hashem.tilawa.features.player

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.indication
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.draggable
import androidx.compose.foundation.gestures.rememberDraggableState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.designsystem.SurahArtworkTile
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.shortName
import com.hashem.tilawa.platform.NowPlayingPanel
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.PlaybackClockState
import com.hashem.tilawa.playback.PlaybackState
import kotlinx.coroutines.flow.StateFlow

@Composable
fun MiniPlayerBar(
    nowPlaying: NowPlaying,
    onExpand: () -> Unit,
    modifier: Modifier = Modifier,
    /** Applied to the tile's calligraphy, which flies into Now Playing. */
    artGlyphModifier: Modifier = Modifier,
    /** The card's background and shadow; 0 lets the bar blend into the screen behind it. */
    containerAlpha: () -> Float = { 1f },
    /** Vertical drag on the bar, in pixels (negative is up), so Now Playing can follow the finger. */
    onSwipe: (Float) -> Unit = {},
    onSwipeEnd: suspend (velocity: Float) -> Unit = {},
    /** Opens the player with the reader or the queue. Given on a tablet, where the bar also seeks. */
    onOpenPanel: ((NowPlayingPanel) -> Unit)? = null,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val playerState by nowPlaying.playbackState.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val item = state.current
    val openPanel = onOpenPanel.takeIf { item != null }
    val windowWidth = LocalConfiguration.current.screenWidthDp
    // A small tablet held upright has no room to seek, and shows the progress along the edge as a phone does.
    val seeks = openPanel != null && windowWidth >= 800
    // Larger text takes the room the times need.
    val showsTimes = windowWidth >= 960 * LocalDensity.current.fontScale.coerceAtLeast(1f)
    val downloads = LocalDownloads.current?.state?.collectAsStateWithLifecycle()?.value
    // With surahs saved, a surah the network couldn't reach opens the player, where the choices are.
    val offlineStop = state.errorIsNetwork && downloads?.saved?.isNotEmpty() == true

    val containerColor = MaterialTheme.colorScheme.surfaceContainerHigh
    Surface(
        color = Color.Transparent,
        contentColor = MaterialTheme.colorScheme.onSurface,
        modifier = modifier
            .fillMaxWidth()
            .padding(horizontal = 8.dp, vertical = 6.dp)
            .graphicsLayer {
                shadowElevation = 2.dp.toPx() * containerAlpha()
                shape = RoundedCornerShape(18.dp)
                clip = true
            }
            .drawBehind { drawRect(containerColor.copy(alpha = containerColor.alpha * containerAlpha())) }
            .clickable(
                enabled = item != null,
                onClick = {
                    if (state.errorMessage != null && !offlineStop) nowPlaying.retry() else onExpand()
                },
            )
            .draggable(
                state = rememberDraggableState(onSwipe),
                orientation = Orientation.Vertical,
                enabled = item != null && state.errorMessage == null,
                onDragStopped = { velocity -> onSwipeEnd(velocity) },
            ),
    ) {
        Column(modifier = Modifier.fillMaxWidth()) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(min = 64.dp)
                    .padding(start = 9.dp, end = 4.dp, top = 6.dp, bottom = 6.dp),
            ) {
                SurahArtworkTile(
                    chapterId = item?.chapter?.id,
                    size = 48.dp,
                    cornerRadius = 12.dp,
                    glyphModifier = artGlyphModifier,
                )

                Column(
                    verticalArrangement = Arrangement.spacedBy(2.dp),
                    modifier = when {
                        !seeks -> Modifier.weight(1f)
                        windowWidth < 840 -> Modifier.width(208.dp)
                        else -> Modifier.width(232.dp)
                    },
                ) {
                    if (item != null) {
                        Text(
                            text = item.chapter.displayName(isArabic),
                            style = MaterialTheme.typography.titleSmall,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                        MiniPlayerSubtitle(
                            reciterName = item.reciter.displayName(isArabic),
                            riwayahShortName = item.edition.riwayah.shortName(isArabic),
                            versesCount = item.chapter.versesCount,
                            showsLens = state.showsLens,
                            errorMessage = when {
                                state.errorMessage == null -> null
                                !offlineStop -> stringResource(R.string.player_failed_mini)
                                downloads?.isOffline == true -> stringResource(R.string.player_offline)
                                else -> stringResource(R.string.player_could_not_connect)
                            },
                            playbackClockFlow = nowPlaying.playbackClock,
                            isShort = seeks,
                        )
                    } else {
                        Text(
                            text = stringResource(R.string.player_no_surah_selected),
                            style = MaterialTheme.typography.titleSmall,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                        Text(
                            text = stringResource(R.string.player_choose_reciter),
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                }

                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(if (openPanel != null) 6.dp else 2.dp),
                        modifier = if (seeks) Modifier.weight(1f) else Modifier,
                    ) {
                        if (openPanel != null) {
                            IconButton(onClick = nowPlaying::previousSurah, modifier = Modifier.size(48.dp)) {
                                Icon(
                                    imageVector = TilawaIcons.SkipPrevious,
                                    contentDescription = stringResource(R.string.player_previous_surah),
                                )
                            }
                        }
                        MiniPrimaryButton(
                            enabled = state.canPlay,
                            isError = state.errorMessage != null,
                            isLoading = (state.isLoading && state.pendingAutoplay) || playerState.isLoadingIndicator,
                            isPlaying = playerState.isPlaying || (state.isLoading && state.pendingAutoplay),
                            onClick = {
                                if (state.errorMessage != null) nowPlaying.retry() else nowPlaying.togglePlay()
                            },
                        )

                        IconButton(
                            onClick = nowPlaying::nextSurah,
                            enabled = state.hasNextSurah,
                            modifier = Modifier.size(48.dp),
                        ) {
                            Icon(
                                imageVector = TilawaIcons.SkipNext,
                                contentDescription = stringResource(R.string.player_next_surah),
                                modifier = Modifier.alpha(if (state.hasNextSurah) 1f else 0.38f),
                            )
                        }
                        if (seeks) {
                            NowPlayingTimeRule(
                                trackKey = state.currentId,
                                clockFlow = nowPlaying.playbackClock,
                                accent = MaterialTheme.colorScheme.primary,
                                trackColor = MaterialTheme.colorScheme.onSurface.copy(alpha = 0.18f),
                                secondaryText = MaterialTheme.colorScheme.onSurfaceVariant,
                                onSeekMs = nowPlaying::seekTo,
                                isInline = true,
                                showsTimes = showsTimes,
                                modifier = Modifier.weight(1f).padding(horizontal = 10.dp),
                            )
                        }
                    }
                }

                if (openPanel != null) {
                    // Only a compatible Hafs recording has text.
                    IconButton(onClick = { openPanel(NowPlayingPanel.READER) }, enabled = state.reader != null) {
                        Icon(TilawaIcons.Reader, contentDescription = stringResource(R.string.reader_show))
                    }
                    IconButton(onClick = { openPanel(NowPlayingPanel.QUEUE) }) {
                        Icon(TilawaIcons.QueueMusic, contentDescription = stringResource(R.string.player_up_next))
                    }
                }
            }

            if (item != null && !seeks) {
                MiniPlayerProgressEdge(playbackClockFlow = nowPlaying.playbackClock)
            }
        }
    }
}

@Composable
private fun MiniPlayerSubtitle(
    reciterName: String,
    riwayahShortName: String,
    versesCount: Int,
    showsLens: Boolean,
    errorMessage: String?,
    playbackClockFlow: StateFlow<PlaybackClockState>,
    /** Leaves out the surah's length and the time, where the bar has a seek bar. */
    isShort: Boolean,
) {
    val isArabic = isArabicUi()
    if (errorMessage != null) {
        Text(
            text = errorMessage,
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.error,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
        return
    }

    val clock by playbackClockFlow.collectAsStateWithLifecycle()
    val ayah = clock.ayah
    val subtitle = when {
        isShort && showsLens && ayah != null ->
            "$reciterName · ${stringResource(R.string.reader_ayah, formatNumber(ayah, isArabic))}"
        isShort -> reciterName
        showsLens && ayah != null ->
            "$reciterName · ${
                stringResource(
                    R.string.player_ayah_position,
                    formatNumber(ayah, isArabic),
                    formatNumber(versesCount, isArabic),
                )
            }"
        clock.durationMs > 0L ->
            "$reciterName · ${
                stringResource(
                    R.string.player_time_of,
                    formatClockTime(clock.elapsedMs, isArabic),
                    formatClockTime(clock.durationMs, isArabic),
                )
            }"
        else -> "$reciterName · $riwayahShortName"
    }
    Text(
        text = subtitle,
        style = MaterialTheme.typography.bodySmall,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        maxLines = 1,
        overflow = TextOverflow.Ellipsis,
    )
}

@Composable
private fun MiniPlayerProgressEdge(
    playbackClockFlow: StateFlow<PlaybackClockState>,
) {
    val clock by playbackClockFlow.collectAsStateWithLifecycle()
    val fraction = if (clock.durationMs > 0L) {
        (clock.elapsedMs.toFloat() / clock.durationMs.toFloat()).coerceIn(0f, 1f)
    } else {
        0f
    }
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(3.dp)
                .background(MaterialTheme.colorScheme.surfaceContainerHighest),
        ) {
            Box(
                modifier = Modifier
                    .fillMaxHeight()
                    .fillMaxWidth(fraction)
                    .background(MaterialTheme.colorScheme.primary),
            )
        }
    }
}

@Composable
private fun MiniPrimaryButton(
    enabled: Boolean,
    isError: Boolean,
    isLoading: Boolean,
    isPlaying: Boolean,
    onClick: () -> Unit,
) {
    val actionLabel = when {
        isError -> stringResource(R.string.action_retry)
        isPlaying -> stringResource(R.string.player_pause)
        else -> stringResource(R.string.player_play)
    }
    val presses = remember { MutableInteractionSource() }
    val loadingLabel = stringResource(R.string.player_loading)
    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .size(48.dp)
            .semantics(mergeDescendants = true) {
                contentDescription = actionLabel
                if (isLoading) {
                    stateDescription = loadingLabel
                }
            }
            .clickable(
                interactionSource = presses,
                indication = null,
                enabled = enabled,
                role = Role.Button,
                onClick = onClick,
            ),
    ) {
        Surface(
            shape = RoundedCornerShape(14.dp),
            color = MaterialTheme.colorScheme.secondaryContainer.copy(alpha = if (enabled) 1f else 0.45f),
            contentColor = MaterialTheme.colorScheme.onSecondaryContainer,
            modifier = Modifier
                .size(width = 48.dp, height = 42.dp)
                .clip(RoundedCornerShape(14.dp))
                .indication(presses, ripple()),
        ) {
            Box(contentAlignment = Alignment.Center) {
                when {
                    isError -> Icon(
                        imageVector = Icons.Rounded.Refresh,
                        contentDescription = null,
                        modifier = Modifier.size(20.dp),
                    )
                    isLoading -> CircularProgressIndicator(
                        modifier = Modifier.size(18.dp),
                        strokeWidth = 2.dp,
                        color = MaterialTheme.colorScheme.onSecondaryContainer,
                    )
                    isPlaying -> Icon(
                        imageVector = TilawaIcons.Pause,
                        contentDescription = null,
                        modifier = Modifier.size(22.dp),
                    )
                    else -> Icon(
                        imageVector = Icons.Rounded.PlayArrow,
                        contentDescription = null,
                        modifier = Modifier.size(22.dp),
                    )
                }
            }
        }
    }
}
