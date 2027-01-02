package com.hashem.tilawa.features.downloads

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.components.RemoveDownloadsDialog
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.components.SurahNumberTile
import com.hashem.tilawa.components.SurahRow
import com.hashem.tilawa.components.downloadLabel
import com.hashem.tilawa.components.formatBytes
import com.hashem.tilawa.designsystem.CapabilityTag
import com.hashem.tilawa.designsystem.LocalMiniPlayerInset
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayRecording
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.DownloadPhase
import com.hashem.tilawa.library.SavedSurah
import com.hashem.tilawa.library.TrackKey
import com.hashem.tilawa.library.Transfer
import com.hashem.tilawa.library.downloadKey
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.QueueItem

/** What is kept on this device and what is on its way, under Library. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DownloadsScreen(
    catalog: Catalog,
    nowPlaying: NowPlaying,
    onBack: () -> Unit,
    onOpenSettings: () -> Unit,
    onBrowse: () -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    showBackButton: Boolean = true,
    modifier: Modifier = Modifier,
) {
    val downloads = LocalDownloads.current ?: return
    val state by downloads.state.collectAsStateWithLifecycle()
    val catalogState by catalog.state.collectAsStateWithLifecycle()
    val playing by nowPlaying.state.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    var showMenu by remember { mutableStateOf(false) }
    var removing by remember { mutableStateOf<List<TrackKey>?>(null) }

    // One group per recording, its surahs in order. Copies of a version the catalog has since
    // replaced are a group of their own. Read with the catalog's state, so it splits once loaded.
    val groups = remember(state.saved, catalogState.isLoaded) {
        state.saved.values.filter { it.recording != null }
            .groupBy { copy ->
                val listed = if (catalogState.isLoaded) catalog.edition(copy.recording!!)?.revision else null
                val isEarlier = listed != null && copy.revision != null && copy.revision != listed
                Triple(copy.recording!!.provider, copy.recording.editionId, isEarlier)
            }
            .map { (id, copies) -> id to copies.sortedBy { it.recording!!.chapterId } }
            .sortedBy { (_, copies) -> copies.first().recording!!.reciterName }
    }
    val stopped = state.transfers.filter { !it.state.isActive }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0),
        topBar = {
            TopAppBar(
                title = {
                    Column {
                        Text(stringResource(R.string.downloads_title))
                        if (state.saved.isNotEmpty()) {
                            Text(
                                text = stringResource(
                                    R.string.downloads_summary,
                                    pluralStringResource(R.plurals.surah_count, state.saved.size, formatNumber(state.saved.size, isArabic)),
                                    formatBytes(state.savedBytes),
                                ),
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                        }
                    }
                },
                navigationIcon = {
                    if (showBackButton) {
                        IconButton(onClick = onBack) {
                            Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = stringResource(R.string.action_back))
                        }
                    }
                },
                actions = {
                    Box {
                        IconButton(onClick = { showMenu = true }) {
                            Icon(Icons.Rounded.MoreVert, contentDescription = stringResource(R.string.downloads_manage))
                        }
                        DropdownMenu(expanded = showMenu, onDismissRequest = { showMenu = false }) {
                            if (stopped.any { it.state.phase != DownloadPhase.PAUSED }) {
                                DropdownMenuItem(
                                    text = { Text(stringResource(R.string.downloads_retry_failed)) },
                                    onClick = {
                                        showMenu = false
                                        downloads.resume(stopped.filter { it.state.phase != DownloadPhase.PAUSED }.map { it.key })
                                    },
                                )
                            }
                            if (state.transfers.isNotEmpty()) {
                                DropdownMenuItem(
                                    text = { Text(stringResource(R.string.downloads_cancel_all)) },
                                    onClick = {
                                        showMenu = false
                                        downloads.cancel(state.transfers.map { it.key })
                                    },
                                )
                            }
                            if (state.saved.isNotEmpty()) {
                                DropdownMenuItem(
                                    text = { Text(stringResource(R.string.downloads_remove_all)) },
                                    onClick = {
                                        showMenu = false
                                        removing = state.saved.keys.toList()
                                    },
                                )
                            }
                            DropdownMenuItem(
                                text = { Text(stringResource(R.string.downloads_storage_settings)) },
                                onClick = {
                                    showMenu = false
                                    onOpenSettings()
                                },
                            )
                        }
                    }
                },
            )
        },
        modifier = modifier.fillMaxSize(),
    ) { innerPadding ->
        if (state.isLoaded && state.saved.isEmpty() && state.transfers.isEmpty()) {
            StateMessage(
                icon = TilawaIcons.Download,
                title = stringResource(R.string.downloads_empty_title),
                message = stringResource(if (state.isOffline) R.string.downloads_empty_offline else R.string.downloads_empty_message),
                actionLabel = stringResource(R.string.downloads_browse),
                onAction = onBrowse,
                modifier = Modifier.padding(innerPadding),
            )
            return@Scaffold
        }
        LazyColumn(
            contentPadding = PaddingValues(
                top = innerPadding.calculateTopPadding(),
                bottom = 24.dp + LocalMiniPlayerInset.current,
            ),
            modifier = Modifier.fillMaxSize(),
        ) {
            if (state.transfers.isNotEmpty()) {
                item(key = "in-progress") {
                    val moving = state.transfers.filter { it.state.isActive }
                    SectionHeader(stringResource(R.string.downloads_in_progress)) {
                        if (moving.isNotEmpty()) {
                            TextButton(onClick = { downloads.pause(moving.map { it.key }) }) {
                                Text(stringResource(R.string.downloads_pause_all))
                            }
                        } else {
                            TextButton(onClick = { downloads.resume(stopped.map { it.key }) }) {
                                Text(stringResource(R.string.downloads_resume_all))
                            }
                        }
                    }
                }
                items(state.transfers, key = { "transfer-${it.key}" }) { transfer ->
                    TransferRow(
                        transfer = transfer,
                        catalog = catalog,
                        isOffline = state.isOffline,
                        onAllowOnce = { downloads.allowOnce(listOf(transfer.key)) },
                        onResume = { downloads.resume(listOf(transfer.key)) },
                        onOpenSettings = onOpenSettings,
                        onMore = { transfer.recording?.let { onOpenActions(SurahActionRequest(recording = it, showsQueueInsertion = false)) } },
                    )
                }
            }
            if (groups.isNotEmpty()) {
                item(key = "saved") { SectionHeader(stringResource(R.string.downloads_saved)) {} }
            }
            for ((id, group) in groups) {
                val first = group.first().recording!!
                // As they were saved, so what plays and what History keeps name the same version.
                val items = group.mapNotNull { copy ->
                    catalog.chapter(copy.recording!!.chapterId)
                        ?.let { QueueItem.saved(copy.recording, it, copy.revision.orEmpty(), copy.hasTiming) }
                }
                item(key = "group-$id") {
                    GroupHeader(
                        name = catalog.reciterName(first, isArabic),
                        recording = first.displayRecording(isArabic),
                        detail = "${first.displayRecording(isArabic)} · " +
                            pluralStringResource(R.plurals.surah_count, group.size, formatNumber(group.size, isArabic)) +
                            " · ${formatBytes(group.sumOf { it.bytes })}",
                        earlier = id.third,
                        canPlay = items.isNotEmpty(),
                        onPlay = { nowPlaying.play(items, title = catalog.reciterName(first, isArabic)) },
                        onRemove = { removing = group.map { it.recording!!.downloadKey } },
                    )
                }
                items(group, key = { "saved-${it.path}" }) { copy ->
                    SavedRow(
                        copy = copy,
                        catalog = catalog,
                        isCurrent = playing.current?.recording?.sameTrack(copy.recording!!) == true,
                        onPlay = items.indexOfFirst { it.chapter.id == copy.recording!!.chapterId }.takeIf { it >= 0 }?.let { index ->
                            { nowPlaying.play(items, startingAt = index, title = catalog.reciterName(first, isArabic)) }
                        },
                        onMore = { onOpenActions(SurahActionRequest(recording = copy.recording!!, showsQueueInsertion = false)) },
                    )
                }
            }
        }
    }
    removing?.let { keys -> RemoveDownloadsDialog(downloads, state, keys) { removing = null } }
}

@Composable
private fun SectionHeader(title: String, trailing: @Composable () -> Unit) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .padding(start = 18.dp, end = 8.dp, top = 8.dp),
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.labelLarge,
            fontWeight = FontWeight.SemiBold,
            color = MaterialTheme.colorScheme.primary,
            modifier = Modifier
                .weight(1f)
                .padding(vertical = 12.dp)
                .semantics { heading() },
        )
        trailing()
    }
}

@Composable
private fun GroupHeader(
    name: String,
    recording: String,
    detail: String,
    earlier: Boolean,
    canPlay: Boolean,
    onPlay: () -> Unit,
    onRemove: () -> Unit,
) {
    val tag = stringResource(R.string.downloads_earlier_version)
    val subject = listOfNotNull(name, recording, tag.takeIf { earlier }).joinToString()
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .padding(start = 18.dp, end = 8.dp, top = 4.dp),
    ) {
        Column(modifier = Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(name, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (earlier) CapabilityTag(text = tag, isAccent = false)
            }
            Text(detail, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        IconButton(onClick = onPlay, enabled = canPlay) {
            Icon(Icons.Rounded.PlayArrow, contentDescription = "${stringResource(R.string.library_play_all)}, $subject")
        }
        IconButton(onClick = onRemove) {
            Icon(Icons.Rounded.Delete, contentDescription = "${stringResource(R.string.download_remove_batch)}, $subject")
        }
    }
}

@Composable
private fun SavedRow(copy: SavedSurah, catalog: Catalog, isCurrent: Boolean, onPlay: (() -> Unit)?, onMore: () -> Unit) {
    val isArabic = isArabicUi()
    val recording = copy.recording!!
    val chapter = catalog.chapter(recording.chapterId)
    val name = chapter?.displayName(isArabic)
        ?: stringResource(R.string.surah_fallback_name, formatNumber(recording.chapterId, isArabic))
    SurahRow(
        chapterId = recording.chapterId,
        title = name,
        arabicSecondaryTitle = chapter?.secondaryName(isArabic),
        subtitle = formatBytes(copy.bytes),
        isCurrent = isCurrent,
        isAvailable = onPlay != null,
        onClick = onPlay,
        onMoreClick = onMore,
        moreSubject = "$name, ${catalog.reciterName(recording, isArabic)}, ${recording.displayRecording(isArabic)}",
    )
}

@Composable
private fun TransferRow(
    transfer: Transfer,
    catalog: Catalog,
    isOffline: Boolean,
    onAllowOnce: () -> Unit,
    onResume: () -> Unit,
    onOpenSettings: () -> Unit,
    onMore: () -> Unit,
) {
    val isArabic = isArabicUi()
    val chapter = catalog.chapter(transfer.key.chapterId)
    val recording: SurahRecording? = transfer.recording
    val name = chapter?.displayName(isArabic)
        ?: stringResource(R.string.surah_fallback_name, formatNumber(transfer.key.chapterId, isArabic))
    val reciter = recording?.let { catalog.reciterName(it, isArabic) }
    // Every row has the same buttons, so each says aloud what it acts on.
    val subject = listOfNotNull(name, reciter, recording?.displayRecording(isArabic)).joinToString()
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        modifier = Modifier
            .fillMaxWidth()
            .padding(start = 16.dp, top = 8.dp, bottom = 8.dp)
            .semantics(mergeDescendants = true) {},
    ) {
        SurahNumberTile(chapterId = transfer.key.chapterId, isCurrent = false, isArabic = isArabic)
        Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(
                text = name,
                style = MaterialTheme.typography.bodyLarge,
                fontWeight = FontWeight.Medium,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Text(
                // The state leads: beside a button there is room for little more, and it says what to do.
                text = listOfNotNull(downloadLabel(transfer.state, isOffline), reciter).joinToString(" · "),
                style = MaterialTheme.typography.bodySmall,
                color = if (transfer.state.phase == DownloadPhase.FAILED || transfer.state.phase == DownloadPhase.BLOCKED) {
                    MaterialTheme.colorScheme.error
                } else {
                    MaterialTheme.colorScheme.onSurfaceVariant
                },
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            if (transfer.state.phase == DownloadPhase.DOWNLOADING && transfer.state.expected > 0) {
                LinearProgressIndicator(progress = { transfer.state.fraction }, modifier = Modifier.fillMaxWidth())
            }
        }
        when (transfer.state.phase) {
            DownloadPhase.WAITING_FOR_NETWORK -> if (!isOffline) {
                RowButton(stringResource(R.string.download_allow_once), subject, onAllowOnce)
            }
            DownloadPhase.PAUSED -> RowButton(stringResource(R.string.download_resume), subject, onResume)
            DownloadPhase.FAILED -> RowButton(stringResource(R.string.action_try_again), subject, onResume)
            // Trying again changes nothing until there is room.
            DownloadPhase.BLOCKED -> RowButton(stringResource(R.string.settings_storage), subject, onOpenSettings)
            else -> Unit
        }
        IconButton(onClick = onMore, enabled = recording != null) {
            Icon(Icons.Rounded.MoreVert, contentDescription = "${stringResource(R.string.action_more)}, $subject")
        }
    }
}

@Composable
private fun RowButton(label: String, subject: String, onClick: () -> Unit) {
    TextButton(onClick = onClick) {
        Text(label, modifier = Modifier.clearAndSetSemantics { contentDescription = "$label, $subject" })
    }
}
