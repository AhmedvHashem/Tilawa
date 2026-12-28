package com.hashem.tilawa.components

import android.text.format.Formatter
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.DownloadPhase
import com.hashem.tilawa.library.DownloadState
import com.hashem.tilawa.library.Downloads
import com.hashem.tilawa.library.DownloadsState
import com.hashem.tilawa.library.TrackKey
import com.hashem.tilawa.library.downloadKey
import com.hashem.tilawa.playback.QueueItem

/** The app's downloads, or null in previews and tests, where every download control stays away. */
val LocalDownloads = staticCompositionLocalOf<Downloads?> { null }

@Composable
fun formatBytes(bytes: Long): String = Formatter.formatShortFileSize(LocalContext.current, bytes)

/** What a transfer is doing, in words: its progress while bytes arrive, else its state. */
@Composable
fun downloadLabel(state: DownloadState, isOffline: Boolean): String = when (state.phase) {
    DownloadPhase.QUEUED -> stringResource(R.string.download_state_queued)
    DownloadPhase.WAITING_FOR_NETWORK ->
        stringResource(if (isOffline) R.string.download_state_waiting_connection else R.string.download_waiting_wifi)
    DownloadPhase.DOWNLOADING ->
        if (state.expected > 0) {
            stringResource(R.string.download_progress, formatBytes(state.received), formatBytes(state.expected))
        } else {
            stringResource(R.string.download_state_downloading)
        }
    DownloadPhase.PAUSED -> stringResource(R.string.download_state_paused)
    DownloadPhase.VERIFYING -> stringResource(R.string.download_state_verifying)
    DownloadPhase.SAVED -> stringResource(R.string.download_state_saved)
    DownloadPhase.FAILED -> stringResource(R.string.download_state_failed)
    DownloadPhase.BLOCKED -> stringResource(R.string.download_state_blocked)
}

private fun DownloadPhase.icon(): ImageVector = when (this) {
    DownloadPhase.QUEUED, DownloadPhase.VERIFYING, DownloadPhase.DOWNLOADING -> TilawaIcons.Schedule
    DownloadPhase.WAITING_FOR_NETWORK -> TilawaIcons.WifiOff
    DownloadPhase.PAUSED -> TilawaIcons.Pause
    DownloadPhase.SAVED -> Icons.Rounded.CheckCircle
    DownloadPhase.FAILED, DownloadPhase.BLOCKED -> Icons.Rounded.Warning
}

/** A surah row's download state. Nothing for a surah that is neither saved nor on its way. */
@Composable
fun DownloadBadge(recording: SurahRecording, modifier: Modifier = Modifier) {
    val downloads = LocalDownloads.current ?: return
    val state by downloads.state.collectAsStateWithLifecycle()
    val download = state.state(recording) ?: return
    val label = downloadLabel(download, state.isOffline)
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .size(24.dp)
            .semantics { contentDescription = label },
    ) {
        if (download.phase == DownloadPhase.DOWNLOADING && download.expected > 0) {
            CircularProgressIndicator(
                progress = { download.fraction },
                strokeWidth = 2.dp,
                modifier = Modifier.size(18.dp),
            )
        } else {
            Icon(
                imageVector = download.phase.icon(),
                contentDescription = null,
                tint = when (download.phase) {
                    DownloadPhase.SAVED -> MaterialTheme.colorScheme.primary
                    DownloadPhase.FAILED, DownloadPhase.BLOCKED -> MaterialTheme.colorScheme.error
                    else -> MaterialTheme.colorScheme.onSurfaceVariant
                },
                modifier = Modifier.size(18.dp),
            )
        }
    }
}

/** One thing that can be done about a surah's download, for an action sheet or a menu. */
data class DownloadAction(val label: String, val icon: ImageVector, val isDestructive: Boolean = false, val run: () -> Unit)

/** What can be done about one surah's download right now. [item] is null once the catalog drops it. */
@Composable
fun downloadActions(
    downloads: Downloads,
    state: DownloadsState,
    recording: SurahRecording,
    item: QueueItem?,
    onOpenStorage: () -> Unit,
): List<DownloadAction> {
    val key = listOf(recording.downloadKey)
    val transfer = state.transfers.firstOrNull { it.key == recording.downloadKey }?.state
    val actions = mutableListOf<DownloadAction>()
    val cancel = DownloadAction(stringResource(R.string.download_cancel_action), Icons.Rounded.Warning, true) { downloads.cancel(key) }
    when (transfer?.phase) {
        DownloadPhase.QUEUED, DownloadPhase.DOWNLOADING, DownloadPhase.WAITING_FOR_NETWORK -> {
            if (transfer.phase == DownloadPhase.WAITING_FOR_NETWORK && !state.isOffline) {
                actions += DownloadAction(stringResource(R.string.download_allow_once), TilawaIcons.Download) { downloads.allowOnce(key) }
            }
            actions += DownloadAction(stringResource(R.string.download_pause_action), TilawaIcons.Pause) { downloads.pause(key) }
            actions += cancel
        }
        DownloadPhase.PAUSED -> {
            actions += DownloadAction(stringResource(R.string.download_resume_action), TilawaIcons.Download) { downloads.resume(key) }
            actions += cancel
        }
        // Trying again changes nothing until there is room.
        DownloadPhase.BLOCKED -> {
            actions += DownloadAction(stringResource(R.string.downloads_storage_settings), TilawaIcons.Download, run = onOpenStorage)
            actions += cancel
        }
        DownloadPhase.FAILED -> {
            actions += DownloadAction(stringResource(R.string.action_try_again), TilawaIcons.Download) { downloads.resume(key) }
            actions += cancel
        }
        DownloadPhase.VERIFYING -> actions += cancel
        // The version listed now, which a saved row's own recording may be behind.
        else -> if (item != null && !state.isSaved(item.recording)) {
            val label = if (state.saved.containsKey(recording.downloadKey)) R.string.download_new_version else R.string.download_action
            actions += DownloadAction(stringResource(label), TilawaIcons.Download) { downloads.download(listOf(item)) }
        }
    }
    if (state.saved.containsKey(recording.downloadKey)) {
        actions += DownloadAction(stringResource(R.string.download_remove), Icons.Rounded.Warning, true) { downloads.remove(key) }
    }
    return actions
}

/**
 * Downloads a recording's or a collection's surahs. The sheet says what will be saved before
 * anything transfers, and the button shows a check once every surah is.
 */
@Composable
fun DownloadButton(
    title: String,
    detail: String?,
    items: List<QueueItem>,
    modifier: Modifier = Modifier,
    unavailable: Int = 0,
) {
    val downloads = LocalDownloads.current ?: return
    val state by downloads.state.collectAsStateWithLifecycle()
    var showsSheet by remember { mutableStateOf(false) }
    val complete = items.isNotEmpty() && items.all { state.isSaved(it.recording) }
    IconButton(
        onClick = { showsSheet = true },
        enabled = items.isNotEmpty(),
        modifier = modifier.size(48.dp),
    ) {
        Icon(
            imageVector = if (complete) Icons.Rounded.CheckCircle else TilawaIcons.Download,
            contentDescription = stringResource(if (complete) R.string.download_state_saved else R.string.download_action),
            tint = if (complete) MaterialTheme.colorScheme.primary else androidx.compose.material3.LocalContentColor.current,
            modifier = Modifier.size(20.dp),
        )
    }
    if (showsSheet) DownloadSheet(downloads, state, title, detail, items, unavailable) { showsSheet = false }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun DownloadSheet(
    downloads: Downloads,
    state: DownloadsState,
    title: String,
    detail: String?,
    items: List<QueueItem>,
    unavailable: Int,
    picker: @Composable () -> Unit = {},
    onDismiss: () -> Unit,
) {
    val isArabic = isArabicUi()
    val onMobileData by downloads.onMobileData.collectAsStateWithLifecycle()
    var removing by remember { mutableStateOf<List<TrackKey>?>(null) }
    val saved = items.filter { state.isSaved(it.recording) }
    val moving = items.filter { state.state(it.recording)?.isActive == true }
    val waiting = items.filter { !state.isSaved(it.recording) && state.state(it.recording)?.isActive != true }

    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(start = 24.dp, end = 24.dp, bottom = 24.dp),
        ) {
            Text(title, style = MaterialTheme.typography.titleLarge, textAlign = TextAlign.Center)
            if (!detail.isNullOrBlank()) {
                Text(
                    detail,
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.padding(top = 4.dp),
                )
            }
            picker()
            Row(
                horizontalArrangement = Arrangement.SpaceEvenly,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(vertical = 20.dp),
            ) {
                Stat(formatNumber(items.size, isArabic), stringResource(R.string.download_stat_available))
                Stat(formatNumber(saved.size, isArabic), stringResource(R.string.download_stat_saved))
                if (moving.isNotEmpty()) Stat(formatNumber(moving.size, isArabic), stringResource(R.string.download_stat_in_progress))
                Stat(formatNumber(waiting.size, isArabic), stringResource(R.string.download_stat_to_get))
            }
            Text(
                text = stringResource(if (onMobileData) R.string.download_any_network_note else R.string.download_wifi_only_note),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                textAlign = TextAlign.Center,
            )
            if (unavailable > 0) {
                Text(
                    text = pluralStringResource(R.plurals.download_unavailable, unavailable, formatNumber(unavailable, isArabic)),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.padding(top = 4.dp),
                )
            }
            Spacer(Modifier.height(16.dp))
            if (waiting.isNotEmpty()) {
                Button(
                    onClick = {
                        downloads.download(waiting)
                        onDismiss()
                    },
                    modifier = Modifier
                        .fillMaxWidth()
                        .heightIn(min = 48.dp),
                ) {
                    Icon(TilawaIcons.Download, contentDescription = null, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(8.dp))
                    Text(
                        stringResource(
                            if (saved.isEmpty() && moving.isEmpty()) R.string.download_all else R.string.download_remaining,
                            formatNumber(waiting.size, isArabic),
                        ),
                    )
                }
            }
            if (moving.isNotEmpty()) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth().padding(top = 8.dp)) {
                    OutlinedButton(
                        onClick = { downloads.pause(moving.map { it.recording.downloadKey }) },
                        modifier = Modifier.weight(1f).heightIn(min = 48.dp),
                    ) { Text(stringResource(R.string.download_pause)) }
                    OutlinedButton(
                        onClick = { downloads.cancel(moving.map { it.recording.downloadKey }) },
                        modifier = Modifier.weight(1f).heightIn(min = 48.dp),
                    ) { Text(stringResource(R.string.download_cancel_batch)) }
                }
            }
            if (saved.isNotEmpty()) {
                TextButton(
                    onClick = { removing = saved.map { it.recording.downloadKey } },
                    modifier = Modifier.padding(top = 4.dp).heightIn(min = 48.dp),
                ) { Text(stringResource(R.string.download_remove_batch), color = MaterialTheme.colorScheme.error) }
            }
            TextButton(onClick = onDismiss, modifier = Modifier.heightIn(min = 48.dp)) {
                Text(stringResource(R.string.action_cancel))
            }
        }
    }
    removing?.let { keys -> RemoveDownloadsDialog(downloads, state, keys) { removing = null } }
}

/**
 * From a reciter's card: which recording to save, then the same sheet their page shows. A reciter
 * with one recording goes straight to it, and no recording is ever fetched unasked.
 */
@Composable
fun ReciterDownloadSheet(reciter: Reciter, catalog: Catalog, onDismiss: () -> Unit) {
    val downloads = LocalDownloads.current ?: return
    val state by downloads.state.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val editions = remember(reciter) { catalog.editions(reciter).filter { it.availableSurahCount > 0 } }
    var chosen by remember { mutableStateOf(editions.firstOrNull()) }
    val edition = chosen ?: return
    DownloadSheet(
        downloads = downloads,
        state = state,
        title = stringResource(R.string.download_sheet_recording),
        detail = "${reciter.displayName(isArabic)} · ${edition.riwayah.displayName(isArabic)} · ${edition.recordingName(isArabic)}",
        items = remember(edition) { catalog.queue(edition) },
        unavailable = 0,
        picker = {
            if (editions.size > 1) {
                Column(
                    modifier = Modifier
                        .padding(top = 12.dp)
                        .heightIn(max = 220.dp)
                        .verticalScroll(rememberScrollState())
                        .selectableGroup(),
                ) {
                    for (option in editions) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            modifier = Modifier
                                .fillMaxWidth()
                                .heightIn(min = 48.dp)
                                .selectable(selected = option == edition, role = Role.RadioButton) { chosen = option },
                        ) {
                            RadioButton(selected = option == edition, onClick = null)
                            Text(
                                "${option.riwayah.displayName(isArabic)} · ${option.recordingName(isArabic)}",
                                style = MaterialTheme.typography.bodyLarge,
                            )
                        }
                    }
                }
            }
        },
        onDismiss = onDismiss,
    )
}

@Composable
private fun Stat(value: String, label: String) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Text(value, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.SemiBold)
        Text(label, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

/** Asks before saved audio goes, with the count and the space it frees. */
@Composable
fun RemoveDownloadsDialog(downloads: Downloads, state: DownloadsState, keys: List<TrackKey>, onDismiss: () -> Unit) {
    val isArabic = isArabicUi()
    val bytes = keys.sumOf { state.saved[it]?.bytes ?: 0L }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(pluralStringResource(R.plurals.download_remove_title, keys.size, formatNumber(keys.size, isArabic))) },
        text = { Text(stringResource(R.string.download_remove_message, formatBytes(bytes))) },
        confirmButton = {
            TextButton(onClick = {
                downloads.remove(keys)
                onDismiss()
            }) { Text(stringResource(R.string.download_remove_confirm), color = MaterialTheme.colorScheme.error) }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text(stringResource(R.string.action_cancel)) } },
    )
}
