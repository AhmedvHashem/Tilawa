package com.hashem.tilawa.components

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.PlayArrow
import com.hashem.tilawa.designsystem.TilawaIcons
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.SurahArtworkTile
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.Chapter
import com.hashem.tilawa.domain.model.ListeningSession
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.playback.PlaybackClockState
import com.hashem.tilawa.playback.PlaybackState
import kotlinx.coroutines.flow.StateFlow

/**
 * Resolves the single surah offered by Continue Listening on both Home and History:
 * active player surah first, otherwise the newest unfinished session in the catalog.
 */
data class ContinueState(
    val resumable: ListeningSession?,
    val continuing: SurahRecording?,
    val earlier: List<ListeningSession>,
) {
    companion object {
        fun resolve(
            sessions: List<ListeningSession>,
            current: SurahRecording?,
            catalog: Catalog,
        ): ContinueState {
            val resumable = if (current == null) {
                sessions.firstOrNull { session ->
                    val item = catalog.item(session.recording) ?: return@firstOrNull false
                    session.resumePositionMs(item.edition.revision) > 0L
                }
            } else {
                null
            }
            val continuing = current ?: resumable?.recording
            val earlier = sessions.filter { session ->
                session != resumable && !(current?.sameTrack(session.recording) == true)
            }
            return ContinueState(resumable = resumable, continuing = continuing, earlier = earlier)
        }
    }
}

@Composable
fun ContinueCard(
    recording: SurahRecording,
    session: ListeningSession?,
    chapter: Chapter?,
    reciterDisplayName: String,
    riwayahShortName: String,
    isCurrent: Boolean,
    isAvailable: Boolean,
    showProgressBar: Boolean,
    playbackStateFlow: StateFlow<PlaybackState>,
    playbackClockFlow: StateFlow<PlaybackClockState>,
    onResumeOrPlay: () -> Unit,
    onPause: () -> Unit,
    onOpenCard: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val isArabic = isArabicUi()
    val surahTitle = chapter?.displayName(isArabic)
        ?: stringResource(R.string.surah_fallback_name, formatNumber(recording.chapterId, isArabic))
    val secondarySurah = chapter?.secondaryName(isArabic)
    val recordingStyle = recording.displayStyle(isArabic)

    Surface(
        shape = RoundedCornerShape(24.dp),
        color = MaterialTheme.colorScheme.surfaceContainer,
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(24.dp))
            .clickable(enabled = isAvailable, onClick = onOpenCard),
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(14.dp),
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 12.dp, vertical = 12.dp)
                .semantics(mergeDescendants = true) {},
        ) {
            SurahArtworkTile(
                chapterId = recording.chapterId,
                size = 68.dp,
                cornerRadius = 14.dp,
            )

            Column(
                verticalArrangement = Arrangement.spacedBy(2.dp),
                modifier = Modifier.weight(1f),
            ) {
                Text(
                    text = stringResource(R.string.home_continue_listening),
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                )
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    Text(
                        text = surahTitle,
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f, fill = false),
                    )
                    if (!secondarySurah.isNullOrBlank()) {
                        Text(
                            text = secondarySurah,
                            style = MaterialTheme.typography.bodySmall.copy(textDirection = TextDirection.Rtl),
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                }
                if (isCurrent) {
                    LiveContinueSubtitle(
                        reciterDisplayName = reciterDisplayName,
                        riwayahShortName = riwayahShortName,
                        recordingStyle = recordingStyle,
                        chapter = chapter,
                        showProgressBar = showProgressBar,
                        playbackClockFlow = playbackClockFlow,
                    )
                } else if (session != null) {
                    StaticContinueSubtitle(
                        reciterDisplayName = reciterDisplayName,
                        riwayahShortName = riwayahShortName,
                        recordingStyle = recordingStyle,
                        session = session,
                        chapter = chapter,
                        showProgressBar = showProgressBar,
                    )
                }
            }

            ContinueActionButton(
                isCurrent = isCurrent,
                isAvailable = isAvailable,
                playbackStateFlow = playbackStateFlow,
                onResumeOrPlay = onResumeOrPlay,
                onPause = onPause,
            )
        }
    }
}

@Composable
private fun LiveContinueSubtitle(
    reciterDisplayName: String,
    riwayahShortName: String,
    recordingStyle: String,
    chapter: Chapter?,
    showProgressBar: Boolean,
    playbackClockFlow: StateFlow<PlaybackClockState>,
) {
    val isArabic = isArabicUi()
    val clock by playbackClockFlow.collectAsStateWithLifecycle()
    val ayah = clock.ayah
    val subtitle = when {
        showProgressBar && ayah != null ->
            "$reciterDisplayName · ${stringResource(R.string.player_ayah_short, formatNumber(ayah, isArabic))}"
        !showProgressBar ->
            "$reciterDisplayName · ${recordingStyle.ifBlank { riwayahShortName }}"
        else ->
            "$reciterDisplayName · $riwayahShortName"
    }
    Text(
        text = subtitle,
        style = MaterialTheme.typography.bodySmall,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        maxLines = 1,
        overflow = TextOverflow.Ellipsis,
    )

    val remainingMs = (clock.durationMs - clock.elapsedMs).coerceAtLeast(0L)
    val leftLabel = if (clock.durationMs > 0L) {
        stringResource(R.string.player_time_left, formatClockTime(remainingMs, isArabic))
    } else {
        ""
    }
    val fraction = if (clock.durationMs > 0L) {
        (clock.elapsedMs.toFloat() / clock.durationMs.toFloat()).coerceIn(0f, 1f)
    } else {
        0f
    }

    ContinuePositionFooter(
        ayah = ayah,
        versesCount = chapter?.versesCount,
        elapsedMs = clock.elapsedMs,
        leftLabel = leftLabel,
        fraction = fraction,
        showProgressBar = showProgressBar,
        isStopped = false,
    )
}

@Composable
private fun StaticContinueSubtitle(
    reciterDisplayName: String,
    riwayahShortName: String,
    recordingStyle: String,
    session: ListeningSession,
    chapter: Chapter?,
    showProgressBar: Boolean,
) {
    val isArabic = isArabicUi()
    val ayah = session.ayah
    val subtitle = when {
        showProgressBar && ayah != null ->
            "$reciterDisplayName · ${stringResource(R.string.player_ayah_short, formatNumber(ayah, isArabic))}"
        !showProgressBar ->
            "$reciterDisplayName · ${recordingStyle.ifBlank { riwayahShortName }}"
        else ->
            "$reciterDisplayName · $riwayahShortName"
    }
    Text(
        text = subtitle,
        style = MaterialTheme.typography.bodySmall,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        maxLines = 1,
        overflow = TextOverflow.Ellipsis,
    )

    val remainingMs = (session.durationMs - session.positionMs).coerceAtLeast(0L)
    val leftLabel = if (session.durationMs > 0L) {
        stringResource(R.string.player_time_left, formatClockTime(remainingMs, isArabic))
    } else {
        ""
    }
    val fraction = if (session.durationMs > 0L) {
        (session.positionMs.toFloat() / session.durationMs.toFloat()).coerceIn(0f, 1f)
    } else {
        0f
    }

    ContinuePositionFooter(
        ayah = ayah,
        versesCount = chapter?.versesCount,
        elapsedMs = session.positionMs,
        leftLabel = leftLabel,
        fraction = fraction,
        showProgressBar = showProgressBar,
        isStopped = true,
    )
}

@Composable
private fun ContinuePositionFooter(
    ayah: Int?,
    versesCount: Int?,
    elapsedMs: Long,
    leftLabel: String,
    fraction: Float,
    showProgressBar: Boolean,
    isStopped: Boolean,
) {
    val isArabic = isArabicUi()
    if (showProgressBar) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            modifier = Modifier.padding(top = 5.dp),
        ) {
            CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .height(3.dp)
                        .clip(RoundedCornerShape(1.5.dp))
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
            if (leftLabel.isNotEmpty()) {
                Text(
                    text = leftLabel,
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                )
            }
        }
    } else {
        val statusText = buildList {
            if (ayah != null && versesCount != null) {
                add(
                    stringResource(
                        R.string.player_ayah_position,
                        formatNumber(ayah, isArabic),
                        formatNumber(versesCount, isArabic),
                    )
                )
            } else {
                val timeStr = formatClockTime(elapsedMs, isArabic)
                add(
                    if (isStopped) stringResource(R.string.player_stopped_at, timeStr) else timeStr
                )
            }
            if (leftLabel.isNotEmpty()) add(leftLabel)
        }.joinToString(" · ")
        Text(
            text = statusText,
            style = MaterialTheme.typography.labelMedium,
            fontWeight = FontWeight.SemiBold,
            color = MaterialTheme.colorScheme.primary,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.padding(top = 2.dp),
        )
    }
}

@Composable
private fun ContinueActionButton(
    isCurrent: Boolean,
    isAvailable: Boolean,
    playbackStateFlow: StateFlow<PlaybackState>,
    onResumeOrPlay: () -> Unit,
    onPause: () -> Unit,
) {
    val playerState by playbackStateFlow.collectAsStateWithLifecycle()
    val isPlaying = isCurrent && playerState.isActive
    val isBuffering = isCurrent && playerState.isLoadingIndicator

    val actionLabel = if (isPlaying) {
        stringResource(R.string.player_pause)
    } else {
        stringResource(R.string.player_resume)
    }
    val loadingLabel = stringResource(R.string.player_loading)

    Surface(
        onClick = { if (isPlaying) onPause() else onResumeOrPlay() },
        enabled = isAvailable,
        shape = CircleShape,
        color = MaterialTheme.colorScheme.primary,
        contentColor = MaterialTheme.colorScheme.onPrimary,
        modifier = Modifier
            .size(48.dp)
            .semantics(mergeDescendants = true) {
                contentDescription = actionLabel
                if (isBuffering) {
                    stateDescription = loadingLabel
                }
            },
    ) {
        Box(contentAlignment = Alignment.Center) {
            when {
                isBuffering -> CircularProgressIndicator(
                    modifier = Modifier.size(20.dp),
                    strokeWidth = 2.dp,
                    color = MaterialTheme.colorScheme.onPrimary,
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
