package com.hashem.tilawa.features.player

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahReorderState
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

/** The queue, shown in place inside Now Playing. */
@Composable
fun QueueList(
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    surahLengths: SurahLengths,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    contentPadding: PaddingValues,
    modifier: Modifier = Modifier,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    var showPlayed by remember { mutableStateOf(false) }
    val played = state.played
    val upcoming = state.upcoming
    var editing by remember(upcoming.isEmpty()) { mutableStateOf(false) }
    val listState = rememberLazyListState()
    val reorder = remember(editing) { SurahReorderState(listState) }

    LazyColumn(
        state = listState,
        userScrollEnabled = !reorder.dragging,
        contentPadding = contentPadding,
        modifier = modifier,
    ) {
        if (played.isNotEmpty()) {
            item(key = "played-toggle") {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .heightIn(min = 48.dp)
                        .clickable { showPlayed = !showPlayed }
                        .padding(horizontal = 16.dp, vertical = 8.dp),
                ) {
                    Text(
                        text = "${stringResource(R.string.queue_listened)} · ${
                            formatNumber(played.size, isArabic)
                        }",
                        style = MaterialTheme.typography.titleSmall,
                        fontWeight = FontWeight.SemiBold,
                        color = MaterialTheme.colorScheme.primary,
                        modifier = Modifier.weight(1f),
                    )
                    Icon(
                        imageVector = if (showPlayed) Icons.Rounded.KeyboardArrowUp else Icons.Rounded.KeyboardArrowDown,
                        contentDescription = null,
                        tint = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.size(18.dp),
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
                        nowPlaying = nowPlaying,
                        isCurrent = false,
                        isFavorite = remember(collections, entry) { userLibrary.isFavorite(entry.item.recording) },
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

        item(key = "up-next-header") {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(start = 16.dp, end = 12.dp, top = 12.dp, bottom = 4.dp),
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
                    TextButton(onClick = { editing = !editing }) {
                        Text(stringResource(if (editing) R.string.action_done else R.string.action_edit))
                    }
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
                QueueTrackRow(
                    entry = entry,
                    isCurrent = false,
                    isFavorite = remember(collections, entry) {
                        userLibrary.isFavorite(entry.item.recording)
                    },
                    reorder = if (editing) reorder else null,
                    nowPlaying = nowPlaying,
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

@Composable
private fun QueueTrackRow(
    entry: QueueEntry,
    isCurrent: Boolean,
    isFavorite: Boolean,
    nowPlaying: NowPlaying,
    reorder: SurahReorderState? = null,
    surahLengths: SurahLengths,
    isArabic: Boolean,
    onClick: () -> Unit,
    onMoreClick: () -> Unit,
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
    val key = "upcoming-${entry.id}"

    SurahRow(
        chapterId = item.chapter.id,
        downloadRecording = item.recording,
        title = item.chapter.displayName(isArabic),
        arabicSecondaryTitle = item.chapter.secondaryName(isArabic),
        subtitle = subtitle,
        moreSubject = "${item.chapter.displayName(isArabic)}, $subtitle",
        isCurrent = isCurrent,
        isFavorite = isFavorite,
        audioUrl = item.audioUrl,
        surahLengths = surahLengths,
        reorderHandle = if (reorder != null) {
            {
                reorder.Handle(key) { step ->
                    val upcoming = nowPlaying.state.value.upcoming
                    val index = upcoming.indexOfFirst { it.id == entry.id }
                    if (index < 0 || index + step !in upcoming.indices) return@Handle false
                    nowPlaying.moveQueuedByDelta(entry.id, step)
                    true
                }
            }
        } else null,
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
        dragModifier = reorder?.dragModifier(key),
    )
}
