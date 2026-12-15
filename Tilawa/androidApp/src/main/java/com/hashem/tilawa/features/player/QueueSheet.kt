package com.hashem.tilawa.features.player

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.QueueEntry
import com.hashem.tilawa.playback.SurahLengths

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun QueueSheet(
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    surahLengths: SurahLengths,
    onDismiss: () -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    var showPlayed by remember { mutableStateOf(false) }

    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = sheetState,
    ) {
        val played = state.played
        val currentEntry = state.currentEntry
        val upcoming = state.upcoming
        val listState = rememberLazyListState()
        val density = LocalDensity.current
        val defaultRowHeightPx = with(density) { 64.dp.toPx() }
        var draggedEntryId by remember { mutableStateOf<String?>(null) }
        var dragOffsetY by remember { mutableFloatStateOf(0f) }

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 640.dp)
                .padding(bottom = 16.dp),
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(start = 24.dp, end = 12.dp, bottom = 6.dp),
            ) {
                Text(
                    text = stringResource(R.string.queue_title),
                    style = MaterialTheme.typography.headlineSmall,
                    modifier = Modifier.weight(1f),
                )
                IconButton(onClick = onDismiss) {
                    Icon(
                        imageVector = Icons.Rounded.Close,
                        contentDescription = stringResource(R.string.action_close),
                    )
                }
            }

            LazyColumn(
                state = listState,
                userScrollEnabled = draggedEntryId == null,
                modifier = Modifier.fillMaxWidth(),
            ) {
                if (played.isNotEmpty()) {
                    item(key = "played-toggle") {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.Center,
                            modifier = Modifier
                                .fillMaxWidth()
                                .heightIn(min = 48.dp)
                                .clickable { showPlayed = !showPlayed }
                                .padding(vertical = 8.dp),
                        ) {
                            Icon(
                                imageVector = if (showPlayed) Icons.Rounded.KeyboardArrowDown else Icons.Rounded.KeyboardArrowUp,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                                modifier = Modifier.size(18.dp),
                            )
                            Text(
                                text = "${stringResource(R.string.queue_listened)} · ${
                                    formatNumber(played.size, isArabic)
                                }",
                                style = MaterialTheme.typography.labelMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                        }
                    }

                    if (showPlayed) {
                        itemsIndexed(
                            items = played,
                            key = { _, entry -> "played-${entry.id}" },
                        ) { _, entry ->
                            QueueTrackRow(
                                entry = entry,
                                isCurrent = false,
                                isFavorite = remember(collections, entry) { userLibrary.isFavorite(entry.item.recording) },
                                showsDragHandle = false,
                                surahLengths = surahLengths,
                                isArabic = isArabic,
                                onClick = { nowPlaying.playPlayed(entry.id) },
                                onMoreClick = {
                                    onOpenActions(
                                        SurahActionRequest(
                                            recording = entry.item.recording,
                                            isAvailable = true,
                                            showsQueueInsertion = true,
                                            onPlayNext = { nowPlaying.enqueue(entry.item, next = true) },
                                            onAddToQueue = { nowPlaying.enqueue(entry.item, next = false) },
                                            onGoToReciter = {
                                                onOpenReciter(entry.item.reciter.provider, entry.item.reciter.id)
                                            },
                                            onGoToRecording = {
                                                onOpenRecording(
                                                    entry.item.edition.provider,
                                                    entry.item.reciter.id,
                                                    entry.item.edition.id,
                                                    entry.item.chapter.id,
                                                )
                                            },
                                        )
                                    )
                                },
                            )
                        }
                    }
                }

                item(key = "now-playing-header") {
                    Text(
                        text = stringResource(R.string.queue_listening_now),
                        style = MaterialTheme.typography.titleSmall,
                        fontWeight = FontWeight.SemiBold,
                        color = MaterialTheme.colorScheme.primary,
                        modifier = Modifier.padding(horizontal = 20.dp, vertical = 8.dp),
                    )
                }

                if (currentEntry != null) {
                    item(key = "current-${currentEntry.id}") {
                        QueueTrackRow(
                            entry = currentEntry,
                            isCurrent = true,
                            isFavorite = remember(collections, currentEntry) {
                                userLibrary.isFavorite(currentEntry.item.recording)
                            },
                            showsDragHandle = false,
                            surahLengths = surahLengths,
                            isArabic = isArabic,
                            onClick = nowPlaying::play,
                            onMoreClick = {
                                onOpenActions(
                                    SurahActionRequest(
                                        recording = currentEntry.item.recording,
                                        isAvailable = true,
                                        showsQueueInsertion = false,
                                        onGoToReciter = {
                                            onOpenReciter(
                                                currentEntry.item.reciter.provider,
                                                currentEntry.item.reciter.id,
                                            )
                                        },
                                        onGoToRecording = {
                                            onOpenRecording(
                                                currentEntry.item.edition.provider,
                                                currentEntry.item.reciter.id,
                                                currentEntry.item.edition.id,
                                                currentEntry.item.chapter.id,
                                            )
                                        },
                                    )
                                )
                            },
                        )
                    }
                } else {
                    item(key = "no-current") {
                        Text(
                            text = stringResource(R.string.player_no_surah_selected),
                            style = MaterialTheme.typography.bodyMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            modifier = Modifier.padding(horizontal = 20.dp, vertical = 8.dp),
                        )
                    }
                }

                item(key = "up-next-header") {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(start = 20.dp, end = 12.dp, top = 12.dp, bottom = 4.dp),
                    ) {
                        val upNextLabel = if (upcoming.isEmpty()) {
                            stringResource(R.string.queue_up_next)
                        } else {
                            "${stringResource(R.string.queue_up_next)} · ${formatNumber(upcoming.size, isArabic)}"
                        }
                        Text(
                            text = upNextLabel,
                            style = MaterialTheme.typography.titleSmall,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary,
                            modifier = Modifier.weight(1f),
                        )
                        if (upcoming.isNotEmpty()) {
                            TextButton(onClick = nowPlaying::clearUpcoming) {
                                Text(stringResource(R.string.action_clear))
                            }
                        }
                    }
                }

                if (upcoming.isEmpty()) {
                    item(key = "up-next-empty") {
                        StateMessage(
                            icon = TilawaIcons.QueueMusic,
                            title = stringResource(R.string.queue_empty_title),
                            message = stringResource(R.string.queue_empty_message),
                        )
                    }
                } else {
                    itemsIndexed(
                        items = upcoming,
                        key = { _, entry -> "upcoming-${entry.id}" },
                    ) { index, entry ->
                        val isDraggingThis = draggedEntryId == entry.id
                        val dragHandleModifier = Modifier.pointerInput(entry.id) {
                            detectVerticalDragGestures(
                                onDragStart = {
                                    draggedEntryId = entry.id
                                    dragOffsetY = 0f
                                },
                                onDragCancel = {
                                    if (draggedEntryId == entry.id) {
                                        draggedEntryId = null
                                        dragOffsetY = 0f
                                    }
                                },
                                onDragEnd = {
                                    if (draggedEntryId == entry.id) {
                                        draggedEntryId = null
                                        dragOffsetY = 0f
                                    }
                                },
                                onVerticalDrag = { change, dragAmount ->
                                    change.consume()
                                    dragOffsetY += dragAmount
                                    val latestUpcoming = nowPlaying.state.value.upcoming
                                    val currentIdx = latestUpcoming.indexOfFirst { it.id == entry.id }
                                    if (currentIdx < 0) return@detectVerticalDragGestures
                                    val itemHeight = listState.layoutInfo.visibleItemsInfo
                                        .firstOrNull { it.key == "upcoming-${entry.id}" }
                                        ?.size
                                        ?.toFloat()
                                        ?.coerceAtLeast(1f)
                                        ?: defaultRowHeightPx
                                    val threshold = itemHeight * 0.55f
                                    if (dragOffsetY > threshold && currentIdx < latestUpcoming.lastIndex) {
                                        val target = latestUpcoming[currentIdx + 1]
                                        nowPlaying.moveQueued(entry.id, target.id)
                                        dragOffsetY -= itemHeight
                                    } else if (dragOffsetY < -threshold && currentIdx > 0) {
                                        val target = latestUpcoming[currentIdx - 1]
                                        nowPlaying.moveQueued(entry.id, target.id)
                                        dragOffsetY += itemHeight
                                    }
                                },
                            )
                        }

                        QueueTrackRow(
                            entry = entry,
                            isCurrent = false,
                            isFavorite = remember(collections, entry) {
                                userLibrary.isFavorite(entry.item.recording)
                            },
                            showsDragHandle = true,
                            isDragging = isDraggingThis,
                            dragOffsetY = if (isDraggingThis) dragOffsetY else 0f,
                            dragHandleModifier = dragHandleModifier,
                            surahLengths = surahLengths,
                            isArabic = isArabic,
                            onClick = { nowPlaying.playQueued(entry.id) },
                            onMoreClick = {},
                            removeFromQueue = { nowPlaying.removeQueued(entry.id) },
                            moveUp = if (index > 0) ({ nowPlaying.moveQueuedByDelta(entry.id, -1) }) else null,
                            moveDown = if (index < upcoming.lastIndex) ({ nowPlaying.moveQueuedByDelta(entry.id, 1) }) else null,
                            onOpenActionsDirect = onOpenActions,
                            onGoToReciter = { onOpenReciter(entry.item.reciter.provider, entry.item.reciter.id) },
                            onGoToRecording = {
                                onOpenRecording(
                                    entry.item.edition.provider,
                                    entry.item.reciter.id,
                                    entry.item.edition.id,
                                    entry.item.chapter.id,
                                )
                            },
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun QueueTrackRow(
    entry: QueueEntry,
    isCurrent: Boolean,
    isFavorite: Boolean,
    showsDragHandle: Boolean,
    surahLengths: SurahLengths,
    isArabic: Boolean,
    onClick: () -> Unit,
    onMoreClick: () -> Unit,
    isDragging: Boolean = false,
    dragOffsetY: Float = 0f,
    dragHandleModifier: Modifier = Modifier,
    removeFromQueue: (() -> Unit)? = null,
    moveUp: (() -> Unit)? = null,
    moveDown: (() -> Unit)? = null,
    onOpenActionsDirect: ((SurahActionRequest) -> Unit)? = null,
    onGoToReciter: (() -> Unit)? = null,
    onGoToRecording: (() -> Unit)? = null,
) {
    val removeLabel = stringResource(R.string.action_remove_from_queue)
    val item = entry.item
    val subtitle = "${item.reciter.displayName(isArabic)} · ${item.edition.recordingName(isArabic)}"
    val dragSurface = MaterialTheme.colorScheme.surfaceContainerHighest

    val rowModifier = Modifier
        .zIndex(if (isDragging) 1f else 0f)
        .graphicsLayer {
            translationY = if (isDragging) dragOffsetY else 0f
            scaleX = if (isDragging) 1.02f else 1f
            scaleY = if (isDragging) 1.02f else 1f
            shadowElevation = if (isDragging) 8.dp.toPx() else 0f
        }
        .let { base ->
            if (isDragging) {
                base
                    .clip(RoundedCornerShape(14.dp))
                    .background(dragSurface)
            } else {
                base
            }
        }

    SurahRow(
        chapterId = item.chapter.id,
        title = item.chapter.displayName(isArabic),
        arabicSecondaryTitle = item.chapter.secondaryName(isArabic),
        subtitle = subtitle,
        isCurrent = isCurrent,
        isFavorite = isFavorite,
        audioUrl = item.audioUrl,
        surahLengths = surahLengths,
        leadingExtra = if (showsDragHandle) {
            {
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .size(width = 44.dp, height = 48.dp)
                        .then(dragHandleModifier),
                ) {
                    Icon(
                        imageVector = TilawaIcons.DragHandle,
                        contentDescription = null,
                        tint = if (isDragging) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.size(20.dp),
                    )
                }
            }
        } else {
            null
        },
        onClick = onClick,
        onMoreClick = {
            if (onOpenActionsDirect != null && removeFromQueue != null) {
                onOpenActionsDirect(
                    SurahActionRequest(
                        recording = item.recording,
                        isAvailable = true,
                        showsQueueInsertion = false,
                        onGoToReciter = onGoToReciter,
                        onGoToRecording = onGoToRecording,
                        onMoveUp = moveUp,
                        onMoveDown = moveDown,
                        removeLabel = removeLabel,
                        onRemove = removeFromQueue,
                    )
                )
            } else {
                onMoreClick()
            }
        },
        modifier = rowModifier,
    )
}
