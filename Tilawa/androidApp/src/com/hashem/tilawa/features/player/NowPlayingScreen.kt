package com.hashem.tilawa.features.player

import android.content.Context
import android.content.Intent
import android.media.MediaRouter2
import android.os.Build
import android.view.RoundedCorner
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.AnimationVector1D
import androidx.compose.foundation.clickable
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.SpringSpec
import androidx.compose.animation.core.animateOffsetAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.draggable
import androidx.compose.foundation.gestures.rememberDraggableState
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.absoluteOffset
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.width
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.lerp
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.LayoutCoordinates
import androidx.compose.ui.layout.layout
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.util.lerp
import com.hashem.tilawa.designsystem.SurahArtworkTile
import com.hashem.tilawa.playback.SurahLengths
import kotlinx.coroutines.launch
import kotlin.math.roundToInt
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.displayCutoutPadding
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.Warning
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconToggleButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.Alignment
import androidx.compose.ui.draw.clip
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.LocalDownloads
import com.hashem.tilawa.components.SurahActionRequest
import com.hashem.tilawa.designsystem.ObsidianGlowBackdrop
import com.hashem.tilawa.designsystem.SurahCalligraphyGlyph
import com.hashem.tilawa.designsystem.TilawaDarkStageTheme
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaStageColors
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.displayName
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.designsystem.recordingName
import com.hashem.tilawa.designsystem.secondaryName
import com.hashem.tilawa.designsystem.shortName
import com.hashem.tilawa.domain.model.RecitationCollection
import com.hashem.tilawa.library.UserLibrary
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.platform.NowPlayingPanel
import com.hashem.tilawa.playback.NowPlaying
import com.hashem.tilawa.playback.NowPlayingState
import com.hashem.tilawa.playback.PlaybackState
import kotlin.math.sqrt

private val PeekHeight = 46.dp
private val SettleSpec = spring<Float>(stiffness = Spring.StiffnessMediumLow)

private fun unit(x: Float) = x.coerceIn(0f, 1f)

/** Where the calligraphy rests in the player. */
private enum class HeroPlace { PORTRAIT, LANDSCAPE, TABLET, TABLET_TILE }

/** Where the calligraphy flies between: the player's hero and the mini player's tile, measured in the stage. */
private class ArtAnchors {
    var stage: LayoutCoordinates? = null
    /** Keyed by layout: during rotation the outgoing hero can report after the incoming one. */
    val hero = HashMap<HeroPlace, LayoutCoordinates>()
    var tile: LayoutCoordinates? = null

    fun rects(place: HeroPlace): Pair<Rect, Rect>? {
        val s = stage?.takeIf { it.isAttached } ?: return null
        val h = hero[place]?.takeIf { it.isAttached } ?: return null
        val t = tile?.takeIf { it.isAttached } ?: return null
        val heroRect = s.localBoundingBoxOf(h, clipBounds = false)
        return if (heroRect.width > 0f) heroRect to s.localBoundingBoxOf(t, clipBounds = false) else null
    }
}

/** The queue's title, else the recording all its surahs share ("Reciter · Recording"), else "Queue". */
@Composable
internal fun queueName(state: NowPlayingState, isArabic: Boolean): String {
    state.queueTitle?.let { return it }
    val first = state.queue.firstOrNull()?.item
    if (first != null && state.queue.all {
            it.item.edition.id == first.edition.id && it.item.edition.provider == first.edition.provider
        }
    ) {
        return "${first.reciter.displayName(isArabic)} · ${first.edition.recordingName(isArabic)}"
    }
    return stringResource(R.string.queue_title)
}

/**
 * Now Playing as a sheet that slides up from the mini player, which rides its top edge. In player mode the
 * mini player fades out at the top; it returns there as the header of the queue or the reader. The calligraphy
 * is the one shared element: it flies from the mini player's tile to the hero and back to the tile as either opens.
 */
@Composable
fun NowPlayingScreen(
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    surahLengths: SurahLengths,
    preferences: AppPreferences,
    /** 0 rests on the mini player, 1 shows the player. The root owns it so the mini player can drag it. */
    expansion: Animatable<Float, AnimationVector1D>,
    /** The resting mini player's bounds in the root, and how far the sheet travels up from it. */
    miniBar: Rect,
    sheetTravel: Float,
    /** A tablet keeps [panel] beside the controls or above them; a phone slides it up over the player. */
    isTablet: Boolean,
    /** The queue or the reader, when open. */
    panel: NowPlayingPanel?,
    onPanelChange: (NowPlayingPanel?) -> Unit,
    onExpand: () -> Unit,
    onCollapse: () -> Unit,
    /** The mini player's own drag while it isn't the queue's header. */
    onBarSwipe: (Float) -> Unit,
    onBarSwipeEnd: suspend (velocity: Float) -> Unit,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    onOpenActions: (SurahActionRequest) -> Unit,
    modifier: Modifier = Modifier,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val playerState by nowPlaying.playbackState.collectAsStateWithLifecycle()
    val collections by userLibrary.collections.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val item = state.current
    val showsTabletPlayer = isTablet && item != null
    // Only a phone's panel covers the player.
    val risingPanel = panel.takeUnless { showsTabletPlayer }
    val isPanelOpen = risingPanel != null
    val context = LocalContext.current
    val view = LocalView.current
    val configuration = LocalConfiguration.current
    val isCompactHeight = configuration.screenHeightDp < 540
    val isWide = configuration.screenWidthDp >= 840 && configuration.screenWidthDp > configuration.screenHeightDp
    val heroPlace = when {
        showsTabletPlayer -> if (panel != null && !isWide) HeroPlace.TABLET_TILE else HeroPlace.TABLET
        isCompactHeight -> HeroPlace.LANDSCAPE
        else -> HeroPlace.PORTRAIT
    }
    val density = LocalDensity.current
    val fontScale = density.fontScale
    val scope = rememberCoroutineScope()
    val anchors = remember { ArtAnchors() }
    val travel by rememberUpdatedState(sheetTravel.coerceAtLeast(1f))

    // The sheet's top corners follow the screen's own, where the device reports them.
    val screenCorner = remember(view) {
        if (Build.VERSION.SDK_INT >= 31) {
            view.rootWindowInsets?.getRoundedCorner(RoundedCorner.POSITION_TOP_LEFT)?.radius?.takeIf { it > 0 }
        } else {
            null
        }
    }
    val fallbackCorner = with(density) { 28.dp.toPx() }

    // 0 shows the player, 1 the queue or the reader. A drag moves it with the finger and release settles it.
    val queueProgress = remember { Animatable(if (isPanelOpen) 1f else 0f) }
    // The panel keeps its content while it slides shut, then rests as the queue's handle.
    var lastPanel by remember { mutableStateOf(NowPlayingPanel.QUEUE) }
    val shownPanel = risingPanel ?: lastPanel
    LaunchedEffect(risingPanel) {
        if (risingPanel != null) lastPanel = risingPanel
        queueProgress.animateTo(if (risingPanel != null) 1f else 0f, SettleSpec)
        if (risingPanel == null) lastPanel = NowPlayingPanel.QUEUE
    }
    // Where the calligraphy is: 0 in the hero, 1 in the mini player's tile.
    val artProgress = { 1f - expansion.value * (1f - queueProgress.value) }
    // The mini player and the flying calligraphy exist only away from the plain player, so at rest they
    // can't cover the drag indicator's taps.
    val showsBar by remember { derivedStateOf { artProgress() > 0f } }
    val isQueueMoving by remember { derivedStateOf { queueProgress.value > 0f } }
    var barHeight by remember { mutableStateOf(78.dp) }
    var queueTravel by remember { mutableFloatStateOf(1f) }

    val dragQueue: (Float) -> Unit = { delta ->
        scope.launch { queueProgress.snapTo(unit(queueProgress.value - delta / queueTravel)) }
    }
    val settleQueue: suspend (Float) -> Unit = { velocity ->
        val projected = queueProgress.value - velocity * 0.15f / queueTravel
        val open = if (isPanelOpen) projected > 0.8f else projected > 0.2f
        if (open != isPanelOpen) {
            onPanelChange(if (open) shownPanel else null)
        } else {
            queueProgress.animateTo(if (open) 1f else 0f, SettleSpec)
        }
    }
    val queueDrag = Modifier.draggable(
        state = rememberDraggableState(dragQueue),
        orientation = Orientation.Vertical,
        onDragStopped = { velocity -> settleQueue(velocity) },
    )

    // Dragging the player down slides the sheet back toward the mini player and dismisses it past a threshold.
    val dismissDrag = Modifier.draggable(
        state = rememberDraggableState { delta ->
            scope.launch { expansion.snapTo(unit(expansion.value - delta / travel)) }
        },
        orientation = Orientation.Vertical,
        enabled = !isPanelOpen,
        onDragStopped = { velocity ->
            if (expansion.value < 0.85f || (velocity > 1500f && expansion.value < 1f)) {
                onCollapse()
            } else {
                expansion.animateTo(1f, SettleSpec)
            }
        },
    )

    val openMore: () -> Unit = {
        item?.let { current ->
            onOpenActions(
                SurahActionRequest(
                    recording = current.recording,
                    isAvailable = true,
                    showsQueueInsertion = false,
                    onGoToReciter = { onOpenReciter(current.reciter.provider, current.reciter.id) },
                    onGoToRecording = {
                        onOpenRecording(
                            current.edition.provider,
                            current.reciter.id,
                            current.edition.id,
                            current.chapter.id,
                        )
                    },
                )
            )
        }
    }

    Box(
        modifier = modifier
            .fillMaxSize()
            .graphicsLayer { translationY = (1f - expansion.value) * travel },
    ) {
        // The sheet's surface fades in as it leaves the mini player, so it never flashes over the tabs.
        val sheetAlpha = { unit(expansion.value / 0.25f) }
        val isRtl = LocalLayoutDirection.current == LayoutDirection.Rtl
        val glowCenter by animateOffsetAsState(
            when {
                !showsTabletPlayer -> Offset(0.5f, 0.24f)
                panel == null -> Offset(0.5f, 0.3f)
                isWide -> Offset(if (isRtl) 0.81f else 0.19f, 0.34f)
                else -> Offset(0.5f, 0.86f)
            },
            SpringSpec(stiffness = Spring.StiffnessMediumLow),
        )
        TilawaDarkStageTheme {
            ObsidianGlowBackdrop(
                modifier = Modifier
                    .fillMaxSize()
                    .graphicsLayer {
                        alpha = sheetAlpha()
                        val corner = screenCorner?.toFloat() ?: (fallbackCorner * (1f - expansion.value))
                        shape = RoundedCornerShape(topStart = corner, topEnd = corner)
                        clip = true
                    },
                isHeroStage = true,
                glowCenter = { glowCenter },
            )
        }

        val navBottom = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
        BoxWithConstraints(
            modifier = Modifier
                .fillMaxSize()
                .statusBarsPadding()
                .displayCutoutPadding()
                .onGloballyPositioned { anchors.stage = it },
        ) {
            // Landscape has no room for the resting handle: the queue opens from its button.
            val peek = if (isCompactHeight) 0.dp else PeekHeight + navBottom
            val stageHeight = maxHeight
            val collapsedTop = stageHeight - peek
            queueTravel = with(density) { (collapsedTop - barHeight).toPx() }.coerceAtLeast(1f)
            val grabberHeight = if (isCompactHeight) 36.dp else 48.dp
            val heroGlyph: (HeroPlace) -> Modifier = { place ->
                Modifier
                    .onGloballyPositioned { anchors.hero[place] = it }
                    // The one in flight is drawn over the sheet.
                    .graphicsLayer {
                        alpha = if (place == heroPlace && artProgress() > 0f && anchors.rects(place) != null) 0f else 1f
                    }
            }
            val heroModifier = Modifier.fillMaxSize().then(heroGlyph(heroPlace))

            TilawaDarkStageTheme {
                val stage = TilawaTheme.stage
                val controls: @Composable (Boolean) -> Unit = { compact ->
                    NowPlayingControls(
                        state = state,
                        playerState = playerState,
                        collections = collections,
                        nowPlaying = nowPlaying,
                        userLibrary = userLibrary,
                        stage = stage,
                        isArabic = isArabic,
                        isCompact = compact,
                        onOpenReciter = onOpenReciter,
                        onOpenRecording = onOpenRecording,
                    )
                    PlayerBottomRow(
                        state = state,
                        stage = stage,
                        isCompact = compact,
                        openPanel = null,
                        onPanel = onPanelChange,
                        onMore = openMore,
                        modifier = queueDrag,
                    )
                }

                if (item != null && isTablet) {
                    TabletPlayer(
                        isWide = isWide,
                        panel = panel,
                        navBottom = navBottom,
                        onCollapse = onCollapse,
                        hero = {
                            SurahCalligraphyGlyph(
                                chapterId = item.chapter.id,
                                widthFill = 0.85f,
                                heightFill = 0.72f,
                                fallbackText = formatNumber(item.chapter.id, isArabic),
                                modifier = Modifier.fillMaxSize().then(heroGlyph(HeroPlace.TABLET)),
                            )
                        },
                        controls = {
                            NowPlayingControls(
                                state = state,
                                playerState = playerState,
                                collections = collections,
                                nowPlaying = nowPlaying,
                                userLibrary = userLibrary,
                                stage = stage,
                                isArabic = isArabic,
                                isCompact = false,
                                onOpenReciter = onOpenReciter,
                                onOpenRecording = onOpenRecording,
                                leadingArt = {
                                    AnimatedVisibility(visible = heroPlace == HeroPlace.TABLET_TILE) {
                                        SurahArtworkTile(
                                            chapterId = item.chapter.id,
                                            size = 56.dp,
                                            cornerRadius = 14.dp,
                                            glyphModifier = heroGlyph(HeroPlace.TABLET_TILE),
                                            modifier = Modifier.padding(end = 14.dp),
                                        )
                                    }
                                },
                            )
                        },
                        bottomRow = {
                            PlayerBottomRow(
                                state = state,
                                stage = stage,
                                isCompact = false,
                                openPanel = panel,
                                onPanel = { onPanelChange(it.takeIf { it != panel }) },
                                onMore = openMore,
                            )
                        },
                        pane = { shown ->
                            TabletPane(
                                panel = shown,
                                state = state,
                                nowPlaying = nowPlaying,
                                userLibrary = userLibrary,
                                surahLengths = surahLengths,
                                preferences = preferences,
                                onOpenReciter = onOpenReciter,
                                onOpenRecording = onOpenRecording,
                                onOpenActions = onOpenActions,
                            )
                        },
                        modifier = Modifier.graphicsLayer { alpha = sheetAlpha() }.then(dismissDrag),
                    )
                } else Box(modifier = Modifier.fillMaxSize().graphicsLayer { alpha = sheetAlpha() }) {
                        // The player rises and fades as the queue comes up.
                        Column(
                            modifier = Modifier
                                .fillMaxSize()
                                .offset { IntOffset(0, (-140.dp.toPx() * queueProgress.value).roundToInt()) }
                                .graphicsLayer { alpha = unit(1f - 1.8f * queueProgress.value) }
                                .then(if (isPanelOpen) Modifier.clearAndSetSemantics {} else Modifier)
                                .then(dismissDrag)
                                .padding(top = grabberHeight, bottom = (if (isCompactHeight) navBottom else peek) + 8.dp),
                        ) {
                            if (isCompactHeight) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .weight(1f)
                                        .padding(horizontal = 12.dp),
                                ) {
                                    Box(
                                        contentAlignment = Alignment.Center,
                                        modifier = Modifier
                                            .weight(0.40f)
                                            .fillMaxHeight()
                                            .padding(12.dp),
                                    ) {
                                        if (item != null) {
                                            SurahCalligraphyGlyph(
                                                chapterId = item.chapter.id,
                                                widthFill = 0.85f,
                                                heightFill = 0.72f,
                                                fallbackText = formatNumber(item.chapter.id, isArabic),
                                                modifier = heroModifier,
                                            )
                                        }
                                    }

                                    Column(
                                        verticalArrangement = Arrangement.Center,
                                        modifier = Modifier
                                            .weight(0.60f)
                                            .fillMaxHeight()
                                            .verticalScroll(rememberScrollState()),
                                    ) {
                                        controls(true)
                                    }
                                }
                            } else {
                                BoxWithConstraints(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .weight(1f),
                                ) {
                                    val needsVerticalScroll = fontScale > 1.25f || maxHeight < 520.dp
                                    Column(
                                        modifier = Modifier
                                            .fillMaxSize()
                                            .let { if (needsVerticalScroll) it.verticalScroll(rememberScrollState()) else it },
                                    ) {
                                        // Center calligraphy stage (no bounding card box)
                                        Box(
                                            contentAlignment = Alignment.Center,
                                            modifier = Modifier
                                                .fillMaxWidth()
                                                .let {
                                                    if (needsVerticalScroll) {
                                                        it.height(160.dp).padding(horizontal = 32.dp, vertical = 8.dp)
                                                    } else {
                                                        it.weight(1f).padding(horizontal = 32.dp, vertical = 12.dp)
                                                    }
                                                },
                                        ) {
                                            if (item != null) {
                                                SurahCalligraphyGlyph(
                                                    chapterId = item.chapter.id,
                                                    widthFill = 0.85f,
                                                    heightFill = 0.72f,
                                                    fallbackText = formatNumber(item.chapter.id, isArabic),
                                                    modifier = heroModifier,
                                                )
                                            }
                                        }
                                        controls(false)
                                    }
                                }
                            }
                        }

                        // Drag indicator: tap or swipe down to dismiss. It fades as the queue comes up.
                        val collapseLabel = stringResource(R.string.action_collapse)
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(grabberHeight)
                                .graphicsLayer { alpha = unit(1f - 1.6f * queueProgress.value) }
                                .then(if (isPanelOpen) Modifier.clearAndSetSemantics {} else Modifier),
                        ) {
                            Box(
                                contentAlignment = Alignment.Center,
                                modifier = Modifier
                                    .fillMaxHeight()
                                    .width(120.dp)
                                    .clickable(
                                        interactionSource = null,
                                        indication = null,
                                        enabled = !isPanelOpen,
                                        role = Role.Button,
                                        onClick = onCollapse,
                                    )
                                    .then(dismissDrag)
                                    .semantics { contentDescription = collapseLabel },
                            ) {
                                Box(
                                    modifier = Modifier
                                        .size(width = 36.dp, height = 5.dp)
                                        .background(Color.White.copy(alpha = 0.32f), CircleShape),
                                )
                            }
                        }

                        // The queue or the reader: the queue's handle at rest, sliding up under the mini player when open.
                        val panelShape = RoundedCornerShape(topStart = 22.dp, topEnd = 22.dp)
                        Column(
                            modifier = Modifier
                                .offset {
                                    IntOffset(
                                        0,
                                        lerp(collapsedTop.toPx(), barHeight.toPx(), queueProgress.value).roundToInt(),
                                    )
                                }
                                .fillMaxWidth()
                                .height(stageHeight - barHeight)
                                .graphicsLayer { alpha = if (isCompactHeight && queueProgress.value == 0f) 0f else 1f }
                                .background(stage.obsidianTop, panelShape)
                                .border(1.dp, Color.White.copy(alpha = 0.08f), panelShape),
                        ) {
                            val showsReader = shownPanel == NowPlayingPanel.READER
                            val handleLabel = stringResource(if (showsReader) R.string.reader_hide else R.string.queue_title)
                            Box {
                                Column(
                                    horizontalAlignment = Alignment.CenterHorizontally,
                                    verticalArrangement = Arrangement.spacedBy(10.dp),
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .heightIn(min = if (showsReader) 48.dp else barHeight)
                                        .clickable(interactionSource = null, indication = null, role = Role.Button) {
                                            onPanelChange(if (isPanelOpen) null else NowPlayingPanel.QUEUE)
                                        }
                                        .then(queueDrag)
                                        .semantics { contentDescription = handleLabel }
                                        .padding(top = 8.dp),
                                ) {
                                    Box(
                                        modifier = Modifier
                                            .size(width = 36.dp, height = 5.dp)
                                            .background(Color.White.copy(alpha = 0.32f), CircleShape),
                                    )
                                    if (!showsReader) {
                                        Text(
                                            text = queueName(state, isArabic),
                                            style = MaterialTheme.typography.titleSmall,
                                            fontWeight = FontWeight.SemiBold,
                                            color = Color.White,
                                            textAlign = TextAlign.Center,
                                            maxLines = 1,
                                            overflow = TextOverflow.Ellipsis,
                                            modifier = Modifier.padding(horizontal = 20.dp),
                                        )
                                    }
                                }
                                if (showsReader) {
                                    ReaderTextMenu(
                                        preferences = preferences,
                                        modifier = Modifier.align(Alignment.CenterEnd).padding(end = 4.dp),
                                    )
                                }
                            }
                            val contentModifier = Modifier
                                .fillMaxWidth()
                                .weight(1f)
                                .graphicsLayer { alpha = unit(queueProgress.value * 5f) }
                                .then(if (isPanelOpen) Modifier else Modifier.clearAndSetSemantics {})
                            if (showsReader) {
                                ReaderPanel(
                                    nowPlaying = nowPlaying,
                                    preferences = preferences,
                                    bottomInset = navBottom,
                                    modifier = contentModifier,
                                )
                            } else {
                                QueueList(
                                    nowPlaying = nowPlaying,
                                    userLibrary = userLibrary,
                                    surahLengths = surahLengths,
                                    onOpenReciter = onOpenReciter,
                                    onOpenRecording = onOpenRecording,
                                    onOpenActions = onOpenActions,
                                    contentPadding = PaddingValues(bottom = navBottom + 8.dp),
                                    modifier = contentModifier,
                                )
                            }
                        }
                }
            }

            if (item != null && showsBar) {
                // The mini player itself, as it rests over the tabs. It rides the sheet's top edge, fades out
                // in player mode and returns as the queue's header.
                val cutoutLeft = WindowInsets.displayCutout.getLeft(density, LayoutDirection.Ltr)
                Box(
                    modifier = Modifier
                        .align(AbsoluteAlignment.TopLeft)
                        .absoluteOffset { IntOffset((miniBar.left - cutoutLeft).roundToInt(), 0) }
                        .width(with(density) { miniBar.width.toDp() })
                        .onSizeChanged { barHeight = with(density) { it.height.toDp() } }
                        .graphicsLayer {
                            alpha = maxOf(
                                unit((1f - expansion.value) / 0.4f),
                                unit((queueProgress.value - 0.55f) / 0.45f),
                            )
                        }
                        .then(if (isPanelOpen) Modifier else Modifier.clearAndSetSemantics {}),
                ) {
                    val bar: @Composable () -> Unit = {
                        MiniPlayerBar(
                            nowPlaying = nowPlaying,
                            onExpand = { if (isPanelOpen) onPanelChange(null) else onExpand() },
                            onSwipe = { delta -> if (isPanelOpen) dragQueue(delta) else onBarSwipe(delta) },
                            onSwipeEnd = { velocity ->
                                if (isPanelOpen) settleQueue(velocity) else onBarSwipeEnd(velocity)
                            },
                            artGlyphModifier = Modifier
                                .onGloballyPositioned { anchors.tile = it }
                                .graphicsLayer {
                                    alpha = if (artProgress() > 0f && anchors.rects(heroPlace) != null) 0f else 1f
                                },
                            onOpenPanel = if (isTablet) {
                                { opened ->
                                    onPanelChange(opened)
                                    onExpand()
                                }
                            } else {
                                null
                            },
                            // As the queue's header it sheds its card and blends into the stage.
                            containerAlpha = { unit(1f - 2f * queueProgress.value) },
                        )
                    }
                    // Over the queue it sits on the dark stage, so it takes the stage's colors; it is hidden
                    // when the queue starts moving, so the switch never shows.
                    if (isQueueMoving) TilawaDarkStageTheme { bar() } else bar()
                }

                // The calligraphy flies between the hero and the mini player's tile.
                TilawaDarkStageTheme {
                    Box(
                        // Anchor coordinates are measured from the physical left in both directions.
                        modifier = Modifier.align(AbsoluteAlignment.TopLeft).layout { measurable, _ ->
                            // Reading the progress first re-runs this each frame, once the anchors have reported.
                            if (artProgress() < 0f) return@layout layout(0, 0) {}
                            val size = anchors.rects(heroPlace)?.first?.size
                                ?: return@layout layout(0, 0) {}
                            val placeable = measurable.measure(
                                Constraints.fixed(size.width.roundToInt(), size.height.roundToInt())
                            )
                            layout(0, 0) {
                                // Re-read after the player and mini player are placed for this frame.
                                val (hero, tile) = anchors.rects(heroPlace) ?: return@layout
                                val p = artProgress()
                                val center = lerp(hero.center, tile.center, p)
                                placeable.placeWithLayer(
                                    x = (center.x - hero.width / 2).roundToInt(),
                                    y = (center.y - hero.height / 2).roundToInt(),
                                ) {
                                    // By area, so a wide tablet hero doesn't shrink the calligraphy below the tile's own.
                                    val tileScale = sqrt((tile.width * tile.height) / (hero.width * hero.height))
                                    val scale = 1f + (tileScale - 1f) * p
                                    scaleX = scale
                                    scaleY = scale
                                }
                            }
                        },
                    ) {
                        SurahCalligraphyGlyph(
                            chapterId = item.chapter.id,
                            widthFill = 0.85f,
                            heightFill = 0.72f,
                            fallbackText = formatNumber(item.chapter.id, isArabic),
                            modifier = Modifier
                                .fillMaxSize()
                                .clearAndSetSemantics {},
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun NowPlayingControls(
    state: NowPlayingState,
    playerState: PlaybackState,
    collections: List<RecitationCollection>,
    nowPlaying: NowPlaying,
    userLibrary: UserLibrary,
    stage: TilawaStageColors,
    isArabic: Boolean,
    isCompact: Boolean,
    onOpenReciter: (provider: String, reciterId: Int) -> Unit,
    onOpenRecording: (provider: String, reciterId: Int, editionId: Int, chapterId: Int) -> Unit,
    /** Before the surah's name. */
    leadingArt: @Composable () -> Unit = {},
) {
    val item = state.current
    val horizontalPad = if (isCompact) 12.dp else 24.dp
    val repeatsSurah by nowPlaying.repeatsSurah.collectAsStateWithLifecycle()
    val isFav = remember(collections, item) {
        item != null && userLibrary.isFavorite(item.recording)
    }

    if (item != null) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = horizontalPad),
        ) {
            leadingArt()
            Column(modifier = Modifier.weight(1f)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.clip(RoundedCornerShape(8.dp)).clickable {
                        onOpenRecording(
                            item.edition.provider,
                            item.reciter.id,
                            item.edition.id,
                            item.chapter.id,
                        )
                    },
                ) {
                    Text(
                        text = item.chapter.displayName(isArabic),
                        style = MaterialTheme.typography.headlineSmall,
                        fontWeight = FontWeight.Bold,
                        color = Color.White,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier
                            .weight(1f, fill = false)
                            .semantics { heading() },
                    )
                    val secondary = item.chapter.secondaryName(isArabic)
                    if (!secondary.isNullOrBlank()) {
                        Text(
                            text = secondary,
                            style = MaterialTheme.typography.titleMedium.copy(
                                textDirection = TextDirection.Rtl,
                            ),
                            color = stage.secondaryText,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                }
                Text(
                    text = "${item.reciter.displayName(isArabic)} · ${item.edition.recordingName(isArabic)} · ${item.edition.riwayah.shortName(isArabic)}",
                    style = MaterialTheme.typography.bodyMedium,
                    color = stage.secondaryText,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.clip(RoundedCornerShape(8.dp)).clickable {
                        onOpenReciter(item.reciter.provider, item.reciter.id)
                    },
                )
            }
        }

        Spacer(modifier = Modifier.height(if (isCompact) 4.dp else 10.dp))

        NowPlayingTimeRule(
            trackKey = state.currentId ?: item.recording,
            clockFlow = nowPlaying.playbackClock,
            accent = stage.stageAccent,
            trackColor = Color.White.copy(alpha = 0.22f),
            secondaryText = stage.secondaryText,
            onSeekMs = nowPlaying::seekTo,
            modifier = Modifier.padding(horizontal = if (isCompact) 10.dp else 22.dp),
        )
    }

    if (state.errorMessage != null) {
        PlaybackFailureBanner(state = state, nowPlaying = nowPlaying, horizontalPad = horizontalPad)
    }

    // Transport controls strictly LTR in all locales
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            // Repeat by Previous and the star by Next flank the transport, in secondary weight.
            horizontalArrangement = Arrangement.spacedBy(if (isCompact) 8.dp else 12.dp, Alignment.CenterHorizontally),
            modifier = Modifier
                .fillMaxWidth()
                .padding(top = if (isCompact) 6.dp else 12.dp, bottom = if (isCompact) 4.dp else 8.dp),
        ) {
            IconToggleButton(
                checked = repeatsSurah,
                onCheckedChange = { nowPlaying.toggleRepeatSurah() },
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.RepeatOne,
                    contentDescription = stringResource(R.string.player_repeat_surah),
                    tint = if (repeatsSurah) stage.stageAccent else stage.secondaryText,
                    modifier = Modifier.size(26.dp),
                )
            }

            IconButton(
                onClick = nowPlaying::previousSurah,
                enabled = item != null,
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.SkipPrevious,
                    contentDescription = stringResource(R.string.player_previous_surah),
                    tint = Color.White.copy(alpha = if (item != null) 1f else 0.35f),
                    modifier = Modifier.size(36.dp),
                )
            }

            val isLoadingPlayback = (state.isLoading && state.pendingAutoplay) || playerState.isLoadingIndicator
            val isActivelyPlaying = playerState.isPlaying || (state.isLoading && state.pendingAutoplay)
            val primaryActionLabel = when {
                state.errorMessage != null -> stringResource(R.string.action_retry)
                isActivelyPlaying -> stringResource(R.string.player_pause)
                else -> stringResource(R.string.player_play)
            }
            val loadingLabel = stringResource(R.string.player_loading)
            Surface(
                onClick = {
                    if (state.errorMessage != null) nowPlaying.retry() else nowPlaying.togglePlay()
                },
                enabled = state.canPlay,
                shape = RoundedCornerShape(26.dp),
                color = stage.stageAccent,
                contentColor = stage.stageOnAccent,
                modifier = Modifier
                    .size(
                        width = if (isCompact) 76.dp else 88.dp,
                        height = if (isCompact) 56.dp else 68.dp,
                    )
                    .semantics(mergeDescendants = true) {
                        contentDescription = primaryActionLabel
                        if (isLoadingPlayback) {
                            stateDescription = loadingLabel
                        }
                    },
            ) {
                Box(contentAlignment = Alignment.Center) {
                    when {
                        isLoadingPlayback -> CircularProgressIndicator(
                            modifier = Modifier.size(26.dp),
                            strokeWidth = 2.5.dp,
                            color = stage.stageOnAccent,
                        )
                        isActivelyPlaying -> Icon(
                            imageVector = TilawaIcons.Pause,
                            contentDescription = null,
                            modifier = Modifier.size(34.dp),
                        )
                        else -> Icon(
                            imageVector = Icons.Rounded.PlayArrow,
                            contentDescription = null,
                            modifier = Modifier.size(34.dp),
                        )
                    }
                }
            }

            IconButton(
                onClick = nowPlaying::nextSurah,
                enabled = state.hasNextSurah,
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = TilawaIcons.SkipNext,
                    contentDescription = stringResource(R.string.player_next_surah),
                    tint = Color.White.copy(alpha = if (state.hasNextSurah) 1f else 0.35f),
                    modifier = Modifier.size(36.dp),
                )
            }

            IconButton(
                onClick = { item?.let { userLibrary.toggleFavorite(it.recording) } },
                enabled = item != null,
                modifier = Modifier.size(48.dp),
            ) {
                Icon(
                    imageVector = if (isFav) Icons.Rounded.Star else TilawaIcons.StarBorder,
                    contentDescription = stringResource(
                        if (isFav) R.string.action_remove_from_favorites else R.string.action_add_to_favorites
                    ),
                    tint = if (isFav) stage.stageAccent else stage.secondaryText,
                    modifier = Modifier.size(26.dp),
                )
            }
        }
    }

    if (state.showsLens && state.spans.isNotEmpty() && item != null) {
        AyahLensBand(
            clockFlow = nowPlaying.playbackClock,
            spans = state.spans,
            versesCount = item.chapter.versesCount,
            onSeekMs = nowPlaying::seekTo,
            onPreviousAyah = nowPlaying::previousAyah,
            onNextAyah = nowPlaying::nextAyah,
            modifier = Modifier.padding(top = 4.dp),
        )
    } else {
        Spacer(modifier = Modifier.height(if (isCompact) 8.dp else 16.dp))
    }
}

/** The player's last row: more, the audio output, the reader and the queue. The open panel's icon is tinted. */
@Composable
private fun PlayerBottomRow(
    state: NowPlayingState,
    stage: TilawaStageColors,
    isCompact: Boolean,
    openPanel: NowPlayingPanel?,
    onPanel: (NowPlayingPanel) -> Unit,
    onMore: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val context = LocalContext.current
    val quiet = Color.White.copy(alpha = 0.78f)
    val verticalPad = if (isCompact) 6.dp else 10.dp
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
        modifier = Modifier
            .fillMaxWidth()
            .then(modifier)
            .padding(horizontal = if (isCompact) 0.dp else 12.dp, vertical = verticalPad),
    ) {
        IconButton(onClick = onMore, enabled = state.current != null) {
            Icon(
                imageVector = Icons.Rounded.MoreVert,
                contentDescription = stringResource(R.string.action_more),
                tint = quiet,
            )
        }
        IconButton(onClick = { showOutputSwitcher(context) }) {
            Icon(
                imageVector = TilawaIcons.Speaker,
                contentDescription = stringResource(R.string.player_audio_output),
                tint = quiet,
            )
        }
        // Only a compatible Hafs recording has text. An open reader can always be closed.
        val isReading = openPanel == NowPlayingPanel.READER
        IconButton(
            onClick = { onPanel(NowPlayingPanel.READER) },
            enabled = state.reader != null || isReading,
            modifier = Modifier.semantics { selected = isReading },
        ) {
            Icon(
                imageVector = TilawaIcons.Reader,
                contentDescription = stringResource(if (isReading) R.string.reader_hide else R.string.reader_show),
                tint = when {
                    isReading -> stage.stageAccent
                    state.reader != null -> quiet
                    else -> Color.White.copy(alpha = 0.3f)
                },
            )
        }
        val showsQueue = openPanel == NowPlayingPanel.QUEUE
        IconButton(
            onClick = { onPanel(NowPlayingPanel.QUEUE) },
            modifier = Modifier.semantics { selected = showsQueue },
        ) {
            Icon(
                imageVector = TilawaIcons.QueueMusic,
                contentDescription = stringResource(R.string.player_up_next),
                tint = if (showsQueue) stage.stageAccent else quiet,
            )
        }
    }
}

/**
 * Opens the system's audio output picker, Android's counterpart to AirPlay.
 * ponytail: Android 12–13 rely on SystemUI's output dialog receiver; an OEM build without it does nothing.
 */
private fun showOutputSwitcher(context: Context) {
    when {
        Build.VERSION.SDK_INT >= 34 -> MediaRouter2.getInstance(context).showSystemOutputSwitcher()
        Build.VERSION.SDK_INT >= 31 -> context.sendBroadcast(
            Intent("com.android.systemui.action.LAUNCH_MEDIA_OUTPUT_DIALOG")
                .setPackage("com.android.systemui")
                .putExtra("package_name", context.packageName)
        )
        else -> runCatching {
            context.startActivity(
                Intent("com.android.settings.panel.action.MEDIA_OUTPUT")
                    .putExtra("com.android.settings.panel.extra.PACKAGE_NAME", context.packageName)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            )
        }
    }
}

/**
 * Why playback stopped, with Retry. When the network failed on a surah that isn't saved, it
 * also says how much of the queue is, and offers to skip it or carry on with the saved surahs.
 */
@Composable
private fun PlaybackFailureBanner(state: NowPlayingState, nowPlaying: NowPlaying, horizontalPad: Dp) {
    val isArabic = isArabicUi()
    val downloads = LocalDownloads.current?.state?.collectAsStateWithLifecycle()?.value
    val current = state.current
    val offlineStop = downloads != null && current != null && state.errorIsNetwork && !downloads.isSaved(current.recording)
    val savedInQueue = if (offlineStop) state.queue.count { downloads.isSaved(it.item.recording) } else 0
    val message = if (offlineStop) {
        stringResource(R.string.player_not_downloaded, current.chapter.displayName(isArabic)) + " · " +
            stringResource(if (downloads.isOffline) R.string.player_offline else R.string.player_could_not_connect) + " " +
            stringResource(
                R.string.player_saved_in_queue,
                formatNumber(savedInQueue, isArabic),
                formatNumber(state.queue.size, isArabic),
            )
    } else {
        state.errorMessage.orEmpty()
    }
    Surface(
        shape = RoundedCornerShape(16.dp),
        color = Color(0x2EFF6961),
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = horizontalPad, vertical = 8.dp)
            .semantics { liveRegion = LiveRegionMode.Polite },
    ) {
        Column(modifier = Modifier.padding(start = 14.dp, end = 8.dp, top = 6.dp, bottom = 6.dp)) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Icon(
                    imageVector = if (offlineStop) TilawaIcons.WifiOff else Icons.Rounded.Warning,
                    contentDescription = null,
                    tint = Color(0xFFFFB0AA),
                    modifier = Modifier.size(18.dp),
                )
                Text(
                    text = message,
                    style = MaterialTheme.typography.bodySmall,
                    color = Color(0xFFFFB0AA),
                    modifier = Modifier.weight(1f),
                )
                if (!offlineStop) FailureButton(stringResource(R.string.action_retry), nowPlaying::retry)
            }
            if (offlineStop) {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.End),
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(top = 6.dp),
                ) {
                    FailureButton(stringResource(R.string.action_retry), nowPlaying::retry)
                    if (state.hasNextSurah) FailureButton(stringResource(R.string.player_skip), nowPlaying::nextSurah)
                    if (savedInQueue > 0) {
                        FailureButton(stringResource(R.string.player_play_downloaded)) {
                            nowPlaying.playSaved { downloads.isSaved(it) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun FailureButton(label: String, onClick: () -> Unit) {
    Button(
        onClick = onClick,
        shape = CircleShape,
        colors = ButtonDefaults.buttonColors(
            containerColor = Color.White,
            contentColor = Color(0xFF121315),
        ),
        contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp),
        modifier = Modifier.heightIn(min = 48.dp),
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.labelMedium,
            fontWeight = FontWeight.SemiBold,
        )
    }
}
