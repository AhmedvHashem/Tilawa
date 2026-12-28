package com.hashem.tilawa.components

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.CapabilityTag
import com.hashem.tilawa.designsystem.PlayingBars
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.playback.SurahLengths

@Composable
fun SurahNumberTile(
    chapterId: Int,
    isCurrent: Boolean,
    isArabic: Boolean,
    modifier: Modifier = Modifier,
    size: Dp = 40.dp,
) {
    val container = if (isCurrent) {
        MaterialTheme.colorScheme.primary
    } else {
        MaterialTheme.colorScheme.secondaryContainer
    }
    val content = if (isCurrent) {
        MaterialTheme.colorScheme.onPrimary
    } else {
        MaterialTheme.colorScheme.onSecondaryContainer
    }
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .size(size)
            .clip(RoundedCornerShape(12.dp))
            .background(container),
    ) {
        if (isCurrent) {
            PlayingBars(color = content)
        } else {
            Text(
                text = formatNumber(chapterId, isArabic),
                color = content,
                fontFamily = FontFamily.Serif,
                fontSize = 15.sp,
                fontWeight = FontWeight.Medium,
                maxLines = 1,
            )
        }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun SurahRow(
    chapterId: Int,
    title: String,
    arabicSecondaryTitle: String?,
    subtitle: String,
    isCurrent: Boolean = false,
    isAvailable: Boolean = true,
    isFavorite: Boolean = false,
    progressFraction: Float? = null,
    progressLabel: String? = null,
    trailingText: String? = null,
    trailingBadge: String? = null,
    audioUrl: String? = null,
    surahLengths: SurahLengths? = null,
    /** Shows this recording's download state before the more button. */
    downloadRecording: SurahRecording? = null,
    dragModifier: Modifier? = null,
    reorderHandle: (@Composable RowScope.() -> Unit)? = null,
    onClick: (() -> Unit)? = null,
    onMoreClick: (() -> Unit)? = null,
    /** What the more button acts on, said aloud. */
    moreSubject: String = title,
    modifier: Modifier = Modifier,
) {
    val isArabic = isArabicUi()
    val containerColor = if (isCurrent && dragModifier == null) {
        MaterialTheme.colorScheme.secondaryContainer.copy(alpha = 0.55f)
    } else {
        Color.Transparent
    }
    val rowModifier = modifier
        .fillMaxWidth()
        .padding(horizontal = 8.dp)
        .then(dragModifier ?: Modifier)
        .clip(RoundedCornerShape(16.dp))
        .background(containerColor)
        .let { base ->
            if (reorderHandle == null && (onClick != null || onMoreClick != null)) {
                base.combinedClickable(
                    enabled = (isAvailable && onClick != null) || onMoreClick != null,
                    onClick = { if (isAvailable) onClick?.invoke() },
                    onLongClick = onMoreClick,
                )
            } else {
                base
            }
        }
        .alpha(if (isAvailable) 1f else 0.5f)

    Column(modifier = rowModifier) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
            modifier = Modifier
                .fillMaxWidth()
                .padding(
                    start = 8.dp,
                    end = if (onMoreClick != null) 0.dp else 8.dp,
                    top = 10.dp,
                    bottom = if (progressFraction != null) 6.dp else 10.dp,
                )
                .semantics(mergeDescendants = true) {},
        ) {
            SurahNumberTile(
                chapterId = chapterId,
                isCurrent = isCurrent,
                isArabic = isArabic,
            )

            Column(modifier = Modifier.weight(1f)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    Text(
                        text = title,
                        style = MaterialTheme.typography.bodyLarge,
                        fontWeight = FontWeight.Medium,
                        color = if (isCurrent) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f, fill = false),
                    )
                    if (!arabicSecondaryTitle.isNullOrBlank()) {
                        Text(
                            text = arabicSecondaryTitle,
                            style = MaterialTheme.typography.bodySmall.copy(textDirection = TextDirection.Rtl),
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                }
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    // As wide as the space after the length's own dot.
                    horizontalArrangement = Arrangement.spacedBy(3.dp),
                ) {
                    Text(
                        text = subtitle,
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f, fill = false),
                    )
                    if (audioUrl != null && surahLengths != null) {
                        SurahLengthSuffix(audioUrl = audioUrl, recording = downloadRecording, surahLengths = surahLengths)
                    }
                }
            }

            if (isFavorite) {
                Icon(
                    imageVector = Icons.Rounded.Star,
                    contentDescription = stringResource(R.string.home_favorites),
                    tint = MaterialTheme.colorScheme.primary,
                    modifier = Modifier.size(16.dp),
                )
            }
            if (!trailingBadge.isNullOrBlank()) {
                CapabilityTag(text = trailingBadge, isAccent = false)
            }
            if (!trailingText.isNullOrBlank()) {
                Text(
                    text = trailingText,
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    maxLines = 1,
                )
            }
            if (downloadRecording != null) {
                DownloadBadge(recording = downloadRecording)
            }
            if (reorderHandle != null) {
                reorderHandle()
            } else if (onMoreClick != null) {
                IconButton(onClick = onMoreClick) {
                    Icon(
                        imageVector = Icons.Rounded.MoreVert,
                        contentDescription = "${stringResource(R.string.action_more)}, $moreSubject",
                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }

        if (progressFraction != null) {
            val clamped = progressFraction.coerceIn(0f, 1f)
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(start = 60.dp, end = 8.dp, bottom = 8.dp),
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
                                .fillMaxWidth(clamped)
                                .background(MaterialTheme.colorScheme.primary),
                        )
                    }
                }
                if (!progressLabel.isNullOrBlank()) {
                    Text(
                        text = progressLabel,
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        maxLines = 1,
                    )
                }
            }
        }
    }
}

@Composable
private fun SurahLengthSuffix(
    audioUrl: String,
    recording: SurahRecording?,
    surahLengths: SurahLengths,
) {
    val isArabic = isArabicUi()
    // A saved surah's length is read from its own bytes, with no connection.
    val downloads = LocalDownloads.current?.state?.collectAsStateWithLifecycle()?.value
    val audioUrl = recording?.let { downloads?.savedUrl(it) } ?: audioUrl
    var durationMs by remember(audioUrl) { mutableStateOf<Long?>(null) }
    LaunchedEffect(audioUrl) {
        durationMs = surahLengths.durationMs(audioUrl)
    }
    val resolved = durationMs
    if (resolved != null && resolved > 0L) {
        Text(
            text = "· ${formatClockTime(resolved, isArabic)}",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            maxLines = 1,
        )
    }
}
