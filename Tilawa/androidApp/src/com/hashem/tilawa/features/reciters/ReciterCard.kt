package com.hashem.tilawa.features.reciters

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.indication
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.hashem.tilawa.R
import com.hashem.tilawa.components.ReciterDownloadSheet
import com.hashem.tilawa.designsystem.CapabilityTag
import com.hashem.tilawa.designsystem.ReciterArtworkTile
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.availableSurahCount
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.domain.model.FavoriteReciter
import com.hashem.tilawa.domain.model.RecitationEdition
import com.hashem.tilawa.domain.model.Reciter
import com.hashem.tilawa.library.Catalog

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun ReciterCard(
    reciter: Reciter,
    catalog: Catalog,
    stylesSummary: String,
    hasSync: Boolean,
    isFavorite: Boolean,
    resolvedEdition: RecitationEdition?,
    onOpen: () -> Unit,
    onPlay: (() -> Unit)?,
    onToggleFavorite: () -> Unit,
    isSelected: Boolean = false,
    modifier: Modifier = Modifier,
) {
    val isArabic = isArabicUi()
    var showMenu by remember { mutableStateOf(false) }
    var isDownloading by remember { mutableStateOf(false) }

    Box(modifier = modifier) {
        Surface(
            shape = RoundedCornerShape(16.dp),
            color = if (isSelected) {
                MaterialTheme.colorScheme.secondaryContainer.copy(alpha = 0.55f)
            } else {
                MaterialTheme.colorScheme.surfaceContainer
            },
            border = if (isSelected) {
                BorderStroke(2.dp, MaterialTheme.colorScheme.primary)
            } else {
                null
            },
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(16.dp))
                .semantics { selected = isSelected }
                .combinedClickable(
                    onClick = onOpen,
                    onLongClick = { showMenu = true },
                ),
        ) {
            Column {
                ReciterArtworkTile(
                    artworkName = reciter.artworkName,
                    maxFontSize = 42.sp,
                    shape = RoundedCornerShape(topStart = 16.dp, topEnd = 16.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .aspectRatio(4f / 3f),
                ) {
                    if (isFavorite) {
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .align(Alignment.TopEnd)
                                .padding(8.dp)
                                .size(26.dp)
                                .clip(CircleShape)
                                .background(Color.Black.copy(alpha = 0.42f)),
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Star,
                                contentDescription = stringResource(R.string.home_favorites),
                                tint = TilawaTheme.stage.stageAccent,
                                modifier = Modifier.size(14.dp),
                            )
                        }
                    }
                }
                HorizontalDivider(
                    thickness = 0.5.dp,
                    color = MaterialTheme.colorScheme.outlineVariant.copy(alpha = 0.6f),
                )
                Column(
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                ) {
                    Text(
                        text = reciter.displayName(isArabic),
                        style = MaterialTheme.typography.titleSmall,
                        fontWeight = FontWeight.SemiBold,
                        minLines = 2,
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis,
                    )
                    if (stylesSummary.isNotBlank() || hasSync) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            if (stylesSummary.isNotBlank()) {
                                Text(
                                    text = stylesSummary,
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                    modifier = Modifier.weight(1f, fill = false),
                                )
                            }
                            if (hasSync) {
                                CapabilityTag(
                                    text = stringResource(R.string.reciter_sync_short),
                                    isAccent = true,
                                    showSyncIcon = true,
                                )
                            }
                        }
                    }
                }
            }
        }

        DropdownMenu(
            expanded = showMenu,
            onDismissRequest = { showMenu = false },
        ) {
            val canPlay = resolvedEdition != null && resolvedEdition.availableSurahCount > 0 && onPlay != null
            DropdownMenuItem(
                text = { Text(stringResource(R.string.player_play)) },
                leadingIcon = { Icon(Icons.Rounded.PlayArrow, contentDescription = null) },
                enabled = canPlay,
                onClick = {
                    showMenu = false
                    onPlay?.invoke()
                },
            )
            DropdownMenuItem(
                text = { Text(stringResource(R.string.download_action)) },
                leadingIcon = { Icon(TilawaIcons.Download, contentDescription = null) },
                enabled = canPlay,
                onClick = {
                    showMenu = false
                    isDownloading = true
                },
            )
            DropdownMenuItem(
                text = {
                    Text(
                        stringResource(
                            if (isFavorite) R.string.action_remove_from_favorites else R.string.action_add_to_favorites
                        )
                    )
                },
                leadingIcon = {
                    Icon(
                        if (isFavorite) Icons.Rounded.Star else TilawaIcons.StarBorder,
                        contentDescription = null,
                    )
                },
                onClick = {
                    showMenu = false
                    onToggleFavorite()
                },
            )
        }
    }
    if (isDownloading) ReciterDownloadSheet(reciter, catalog) { isDownloading = false }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
internal fun FavoriteReciterCard(
    favorite: FavoriteReciter,
    onOpen: () -> Unit,
    onRemove: () -> Unit,
) {
    var showMenu by remember { mutableStateOf(false) }
    val presses = remember { MutableInteractionSource() }
    Box {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(6.dp),
            modifier = Modifier
                .width(104.dp)
                .combinedClickable(
                    interactionSource = presses,
                    indication = null,
                    onClick = onOpen,
                    onLongClick = { showMenu = true },
                ),
        ) {
            ReciterArtworkTile(
                artworkName = favorite.artworkName,
                maxFontSize = 30.sp,
                compact = true,
                shape = RoundedCornerShape(18.dp),
                modifier = Modifier
                    .size(104.dp)
                    .clip(RoundedCornerShape(18.dp))
                    .indication(presses, ripple()),
            )
            Text(
                text = favorite.displayName(isArabicUi()),
                style = MaterialTheme.typography.bodySmall,
                fontWeight = FontWeight.Medium,
                textAlign = TextAlign.Center,
                minLines = 2,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.fillMaxWidth(),
            )
        }
        DropdownMenu(
            expanded = showMenu,
            onDismissRequest = { showMenu = false },
        ) {
            DropdownMenuItem(
                text = { Text(stringResource(R.string.action_go_to_reciter)) },
                onClick = {
                    showMenu = false
                    onOpen()
                },
            )
            DropdownMenuItem(
                text = { Text(stringResource(R.string.action_remove_from_favorites)) },
                onClick = {
                    showMenu = false
                    onRemove()
                },
            )
        }
    }
}
