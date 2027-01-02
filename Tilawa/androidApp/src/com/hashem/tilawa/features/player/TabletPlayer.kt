package com.hashem.tilawa.features.player

import androidx.compose.animation.Crossfade
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.util.lerp
import com.hashem.tilawa.R
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.NowPlayingPanel
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.NowPlayingState
import com.hashem.tilawa.playback.SurahLengths

private val ColumnWidth = 474.dp
private val PaneMargin = 14.dp
/** Clears the close button, over the pane in portrait and over the controls when they fill the height. */
private val CloseButtonHeight = 62.dp
private val PaneMinHeight = 160.dp
private val HeroMinHeight = 110.dp

/**
 * Now Playing on a tablet. The reader or the queue stays open beside the controls in landscape and above them in
 * portrait, instead of covering them as on a phone. With neither open, the player stands alone.
 */
@Composable
internal fun TabletPlayer(
    isWide: Boolean,
    panel: NowPlayingPanel?,
    navBottom: Dp,
    onCollapse: () -> Unit,
    hero: @Composable () -> Unit,
    controls: @Composable () -> Unit,
    bottomRow: @Composable () -> Unit,
    pane: @Composable (NowPlayingPanel) -> Unit,
    modifier: Modifier = Modifier,
) {
    val open = animateFloatAsState(
        targetValue = if (panel != null) 1f else 0f,
        animationSpec = spring(stiffness = Spring.StiffnessMediumLow),
    )
    // The pane keeps its content while it closes.
    var lastPanel by remember { mutableStateOf(panel) }
    LaunchedEffect(panel) { if (panel != null) lastPanel = panel }
    val isMoving by remember { derivedStateOf { open.value > 0f } }
    val shownPanel = panel ?: lastPanel.takeIf { isMoving }

    Box(modifier = modifier.fillMaxSize()) {
        // One layout for both orientations, so turning the tablet keeps the pane's scroll position.
        Layout(
            contents = listOf(
                hero,
                {
                    val scroll = rememberScrollState()
                    // Without an overflow the drag belongs to the sheet.
                    Column(modifier = Modifier.verticalScroll(scroll, enabled = scroll.maxValue > 0)) { controls() }
                },
                { Column { bottomRow() } },
                {
                    if (shownPanel != null) {
                        Box(if (panel != null) Modifier else Modifier.clearAndSetSemantics {}) {
                            Crossfade(targetState = shownPanel) { pane(it) }
                        }
                    }
                },
            ),
        ) { (heroes, controlColumns, bottomRows, panes), constraints ->
            val width = constraints.maxWidth
            val height = constraints.maxHeight
            val p = open.value
            val margin = PaneMargin.roundToPx()
            val top = CloseButtonHeight.roundToPx()
            val bottom = (navBottom + 8.dp).roundToPx()

            val openColumn = minOf(ColumnWidth.roundToPx(), width / 2)
            val column = if (isWide) lerp(width, openColumn, p) else width
            val row = bottomRows.single().measure(Constraints.fixedWidth(column))
            val rowTop = height - bottom - row.height

            val reserved = if (isWide) HeroMinHeight else maxOf(HeroMinHeight, PaneMinHeight)
            val controlsPlaceable = controlColumns.single().measure(
                Constraints.fixedWidth(minOf(column, (if (isWide) 568.dp else 688.dp).roundToPx()))
                    .copy(maxHeight = (rowTop - top - reserved.roundToPx()).coerceAtLeast(0)),
            )
            val controlsTop = rowTop - controlsPlaceable.height

            // The calligraphy is centred over the controls. Landscape shrinks it; portrait gives its space to the pane.
            val heroWidth = if (isWide) lerp(460.dp.toPx(), 300.dp.toPx(), p) else 480.dp.toPx()
            val heroHeight = if (isWide) lerp(320.dp.toPx(), 230.dp.toPx(), p) else 420.dp.toPx()
            val heroPlaceable = heroes.single().measure(
                Constraints.fixed(minOf(heroWidth.toInt(), column), minOf(heroHeight.toInt(), controlsTop).coerceAtLeast(0)),
            )

            val paneTop = if (isWide) 10.dp.roundToPx() else top
            val panePlaceable = panes.singleOrNull()?.measure(
                if (isWide) {
                    Constraints.fixed(width - openColumn - margin, (height - bottom - paneTop).coerceAtLeast(0))
                } else {
                    Constraints.fixed(width - 2 * margin, (controlsTop - margin - paneTop).coerceAtLeast(0))
                },
            )

            layout(width, height) {
                heroPlaceable.placeRelativeWithLayer(
                    x = (column - heroPlaceable.width) / 2,
                    y = (controlsTop - heroPlaceable.height) / 2,
                ) { alpha = if (isWide) 1f else (1f - 1.8f * p).coerceIn(0f, 1f) }
                controlsPlaceable.placeRelative((column - controlsPlaceable.width) / 2, controlsTop)
                row.placeRelative(0, rowTop)
                panePlaceable?.placeRelativeWithLayer(
                    x = if (isWide) column else margin,
                    y = if (isWide) paneTop else paneTop - ((1f - p) * 120.dp.toPx()).toInt(),
                ) { alpha = p.coerceIn(0f, 1f) }
            }
        }

        IconButton(
            onClick = onCollapse,
            colors = IconButtonDefaults.iconButtonColors(containerColor = Color.White.copy(alpha = 0.12f)),
            modifier = Modifier.padding(start = 18.dp, top = 6.dp).size(48.dp),
        ) {
            Icon(Icons.Rounded.KeyboardArrowDown, stringResource(R.string.action_collapse), tint = Color.White)
        }
    }
}

/** The card beside or above the controls, with the queue or the reader. */
@Composable
internal fun TabletPane(
    panel: NowPlayingPanel,
    state: NowPlayingState,
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    surahLengths: SurahLengths,
    preferences: AppPreferences,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
) {
    val stage = TilawaTheme.stage
    val shape = RoundedCornerShape(28.dp)
    Box(
        modifier = Modifier
            .fillMaxSize()
            .clip(shape)
            .background(stage.obsidianTop)
            .border(1.dp, Color.White.copy(alpha = 0.1f), shape),
    ) {
        when (panel) {
            NowPlayingPanel.QUEUE -> Column {
                Text(
                    text = queueName(state, isArabicUi()),
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    color = Color.White,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier
                        .padding(start = 20.dp, end = 20.dp, top = 20.dp, bottom = 6.dp)
                        .semantics { heading() },
                )
                QueueList(
                    nowPlaying = nowPlaying,
                    userLibrary = userLibrary,
                    surahLengths = surahLengths,
                    onOpenReciter = onOpenReciter,
                    onOpenRecording = onOpenRecording,
                    onOpenActions = onOpenActions,
                    contentPadding = PaddingValues(start = 4.dp, end = 4.dp, bottom = 12.dp),
                    modifier = Modifier.fillMaxSize(),
                )
            }
            NowPlayingPanel.READER -> {
                ReaderPanel(
                    nowPlaying = nowPlaying,
                    preferences = preferences,
                    bottomInset = 0.dp,
                    modifier = Modifier.fillMaxSize(),
                    explainsGaps = true,
                )
                if (state.reader != null) {
                    ReaderTextMenu(
                        preferences = preferences,
                        modifier = Modifier
                            .align(Alignment.TopEnd)
                            .padding(10.dp)
                            .background(stage.obsidianTop.copy(alpha = 0.9f), CircleShape),
                    )
                }
            }
        }
    }
}
