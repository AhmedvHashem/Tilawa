package com.hashem.tilawa.components

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.Star
import com.hashem.tilawa.designsystem.TilawaIcons
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.displayStyle
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.domain.model.SurahRecording
import com.hashem.tilawa.library.Catalog
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.library.displayTitle

data class SurahActionRequest(
    val recording: SurahRecording,
    val isAvailable: Boolean = true,
    val showsQueueInsertion: Boolean = true,
    val onPlayNext: (() -> Unit)? = null,
    val onAddToQueue: (() -> Unit)? = null,
    val onGoToReciter: (() -> Unit)? = null,
    val onGoToRecording: (() -> Unit)? = null,
    val onMoveUp: (() -> Unit)? = null,
    val onMoveDown: (() -> Unit)? = null,
    val removeLabel: String? = null,
    val onRemove: (() -> Unit)? = null,
)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SurahActionSheetsHost(
    request: SurahActionRequest?,
    catalog: Catalog,
    userLibrary: UserLibrary,
    onDismiss: () -> Unit,
    onNewCollection: (SurahRecording) -> Unit,
    onOpenStorage: () -> Unit,
) {
    if (request == null) return
    var showAddToCollection by remember(request) { mutableStateOf(false) }

    val isArabic = isArabicUi()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isFav = userLibrary.isFavorite(request.recording)
    val chapter = catalog.chapter(request.recording.chapterId)
    val title = chapter?.displayName(isArabic)
        ?: stringResource(R.string.surah_fallback_name, formatNumber(request.recording.chapterId, isArabic))
    val secondary = chapter?.secondaryName(isArabic)
    val reciterName = catalog.reciterName(request.recording, isArabic)
    val style = request.recording.displayStyle(isArabic)

    if (!showAddToCollection) {
        val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
        ModalBottomSheet(
            onDismissRequest = onDismiss,
            sheetState = sheetState,
        ) {
            Column(modifier = Modifier.padding(bottom = 24.dp)) {
                SurahRow(
                    chapterId = request.recording.chapterId,
                    title = title,
                    arabicSecondaryTitle = secondary,
                    subtitle = "$reciterName · $style",
                    isAvailable = request.isAvailable,
                )
                HorizontalDivider(modifier = Modifier.padding(vertical = 6.dp))

                if (request.showsQueueInsertion && request.isAvailable) {
                    request.onPlayNext?.let { action ->
                        ActionSheetItem(
                            icon = TilawaIcons.PlaylistPlay,
                            label = stringResource(R.string.action_play_next),
                            onClick = {
                                onDismiss()
                                action()
                            },
                        )
                    }
                    request.onAddToQueue?.let { action ->
                        ActionSheetItem(
                            icon = TilawaIcons.PlaylistAdd,
                            label = stringResource(R.string.action_add_to_queue),
                            onClick = {
                                onDismiss()
                                action()
                            },
                        )
                    }
                }
                request.onGoToReciter?.let { action ->
                    ActionSheetItem(
                        icon = Icons.Rounded.Person,
                        label = stringResource(R.string.action_go_to_reciter),
                        onClick = {
                            onDismiss()
                            action()
                        },
                    )
                }
                request.onGoToRecording?.let { action ->
                    ActionSheetItem(
                        icon = TilawaIcons.MusicNote,
                        label = stringResource(R.string.action_go_to_recording),
                        onClick = {
                            onDismiss()
                            action()
                        },
                    )
                }
                ActionSheetItem(
                    icon = if (isFav) Icons.Rounded.Star else TilawaIcons.StarBorder,
                    label = stringResource(
                        if (isFav) R.string.action_remove_from_favorites else R.string.action_add_to_favorites
                    ),
                    onClick = {
                        userLibrary.toggleFavorite(request.recording)
                        onDismiss()
                    },
                )
                ActionSheetItem(
                    icon = TilawaIcons.QueueMusic,
                    label = stringResource(R.string.action_add_to_collection),
                    onClick = { showAddToCollection = true },
                )
                LocalDownloads.current?.let { downloads ->
                    val downloadsState by downloads.state.collectAsStateWithLifecycle()
                    for (action in downloadActions(downloads, downloadsState, request.recording, catalog.item(request.recording), onOpenStorage)) {
                        ActionSheetItem(
                            icon = action.icon,
                            label = action.label,
                            isDestructive = action.isDestructive,
                            onClick = {
                                onDismiss()
                                action.run()
                            },
                        )
                    }
                }
                request.onMoveUp?.let { action ->
                    ActionSheetItem(
                        icon = TilawaIcons.ArrowUpward,
                        label = stringResource(R.string.action_move_up),
                        onClick = {
                            onDismiss()
                            action()
                        },
                    )
                }
                request.onMoveDown?.let { action ->
                    ActionSheetItem(
                        icon = TilawaIcons.ArrowDownward,
                        label = stringResource(R.string.action_move_down),
                        onClick = {
                            onDismiss()
                            action()
                        },
                    )
                }
                if (request.removeLabel != null && request.onRemove != null) {
                    ActionSheetItem(
                        icon = Icons.Rounded.Delete,
                        label = request.removeLabel,
                        isDestructive = true,
                        onClick = {
                            onDismiss()
                            request.onRemove.invoke()
                        },
                    )
                }
            }
        }
    } else {
        val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
        val context = LocalContext.current
        ModalBottomSheet(
            onDismissRequest = onDismiss,
            sheetState = sheetState,
        ) {
            Column(modifier = Modifier.padding(bottom = 24.dp)) {
                Text(
                    text = stringResource(R.string.action_add_to_collection),
                    style = MaterialTheme.typography.titleLarge,
                    modifier = Modifier.padding(horizontal = 24.dp, vertical = 8.dp),
                )
                ActionSheetItem(
                    icon = Icons.Rounded.Add,
                    label = stringResource(R.string.library_new_collection),
                    onClick = {
                        onDismiss()
                        onNewCollection(request.recording)
                    },
                )
                collections.drop(1).forEach { collection ->
                    val alreadyIn = userLibrary.contains(request.recording, collection.id)
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(16.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .clickable {
                                if (alreadyIn) {
                                    userLibrary.remove(request.recording, collection.id)
                                } else {
                                    userLibrary.add(request.recording, collection.id)
                                }
                                onDismiss()
                            }
                            .padding(horizontal = 24.dp, vertical = 10.dp),
                    ) {
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .size(38.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(MaterialTheme.colorScheme.secondaryContainer),
                        ) {
                            Icon(
                                imageVector = TilawaIcons.LibraryMusic,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.onSecondaryContainer,
                                modifier = Modifier.size(20.dp),
                            )
                        }
                        Text(
                            text = collection.displayTitle(context),
                            style = MaterialTheme.typography.bodyLarge,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.weight(1f),
                        )
                        if (alreadyIn) {
                            Icon(
                                imageVector = Icons.Rounded.Check,
                                contentDescription = null,
                                tint = MaterialTheme.colorScheme.primary,
                            )
                        }
                    }
                }
                Spacer(modifier = Modifier.height(8.dp))
            }
        }
    }
}

@Composable
private fun ActionSheetItem(
    icon: ImageVector,
    label: String,
    isDestructive: Boolean = false,
    onClick: () -> Unit,
) {
    val tint: Color = if (isDestructive) {
        MaterialTheme.colorScheme.error
    } else {
        MaterialTheme.colorScheme.onSurfaceVariant
    }
    val textColor: Color = if (isDestructive) {
        MaterialTheme.colorScheme.error
    } else {
        MaterialTheme.colorScheme.onSurface
    }
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(18.dp),
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(horizontal = 24.dp, vertical = 14.dp),
    ) {
        Icon(
            imageVector = icon,
            contentDescription = null,
            tint = tint,
            modifier = Modifier.size(22.dp),
        )
        Text(
            text = label,
            style = MaterialTheme.typography.bodyLarge,
            fontWeight = FontWeight.Normal,
            color = textColor,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
    }
}
