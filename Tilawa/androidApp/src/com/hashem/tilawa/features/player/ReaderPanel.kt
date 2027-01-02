package com.hashem.tilawa.features.player

import android.app.UiModeManager
import android.os.Build
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.animateScrollBy
import androidx.compose.foundation.gestures.scrollBy
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.InlineTextContent
import androidx.compose.foundation.text.appendInlineContent
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.FilledTonalIconButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderState
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.BlurredEdgeTreatment
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.blur
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.text
import androidx.compose.ui.semantics.toggleableState
import androidx.compose.ui.state.ToggleableState
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.Placeholder
import androidx.compose.ui.text.PlaceholderVerticalAlign
import androidx.compose.ui.text.intl.LocaleList
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.components.StateMessage
import com.hashem.tilawa.designsystem.TilawaIcons
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.domain.model.ReaderText
import com.hashem.tilawa.platform.AppPreferences
import com.hashem.tilawa.playback.NowPlaying
import kotlin.math.abs
import kotlin.math.roundToInt

/**
 * The King Fahd Complex font. The bundled Quran text is encoded for this exact file, and any other font
 * draws it with wrong marks and no āyah markers. Compose throws when a resource font fails to load.
 */
private val QuranTextFont = FontFamily(Font(R.font.uthmanic_hafs_v20))

/** In dp, whatever the system's font size. */
private val ReaderSizes = listOf(22, 26, 30, 36, 44)

private const val ReportMistakeUrl = "https://github.com/AhmedvHashem/Tilawa/issues/new"

private const val DotId = "dot"

/** Spoken for the basmalah row, which the core hands over as display text only. */
private const val BasmalahPlain = "بسم الله الرحمن الرحيم"

/**
 * The read-along text, shown in place inside Now Playing like the queue. It keeps the recited āyah centred
 * and in focus until the listener scrolls by hand; Return to Recitation resumes that. Touching the text
 * never seeks.
 */
@Composable
fun ReaderPanel(
    nowPlaying: NowPlaying,
    preferences: AppPreferences,
    /** The system bar the panel runs under. */
    bottomInset: Dp,
    modifier: Modifier = Modifier,
    /** Says why there is no text while a surah loads or fails. A phone leaves that to the player. */
    explainsGaps: Boolean = false,
) {
    val state by nowPlaying.state.collectAsStateWithLifecycle()
    val text = state.reader
    Box(contentAlignment = Alignment.Center, modifier = modifier) {
        when {
            // A new surah starts from its top, following again.
            text != null -> key(state.currentId) {
                ReaderRows(text, state.hasTiming, nowPlaying, preferences, bottomInset)
            }
            state.current == null -> StateMessage(
                icon = TilawaIcons.Reader,
                title = stringResource(R.string.reader_nothing_playing_title),
                message = stringResource(R.string.reader_nothing_playing_message),
            )
            !explainsGaps && (state.isLoading || state.errorMessage != null) -> Unit
            state.isLoading -> CircularProgressIndicator(color = TilawaTheme.stage.stageAccent)
            // Restored after a relaunch, or failed to load: its text comes with the recording.
            !state.isTrackLoaded -> StateMessage(
                icon = TilawaIcons.Reader,
                title = stringResource(R.string.reader_no_text_yet_title),
                message = stringResource(R.string.reader_no_text_yet_message),
            )
            else -> StateMessage(
                icon = TilawaIcons.Reader,
                title = stringResource(R.string.reader_no_text_title),
                message = stringResource(R.string.reader_no_text_message),
            )
        }
    }
}

@Composable
private fun ReaderRows(
    text: ReaderText,
    timed: Boolean,
    nowPlaying: NowPlaying,
    preferences: AppPreferences,
    bottomInset: Dp,
) {
    val sizeStep by preferences.readerTextSize.collectAsStateWithLifecycle()
    val dimsOthers by preferences.readerDimsOthers.collectAsStateWithLifecycle()
    // The āyah whose recitation started last. Unlike the lens's āyah it lasts through the silence that follows
    // almost every āyah, so the focus does not blink at each boundary. Null before the first āyah and without
    // timing. Derived, so a clock tick alone redraws nothing.
    val clock = nowPlaying.playbackClock.collectAsStateWithLifecycle()
    val ayah by remember(timed) { derivedStateOf { clock.value.recited.takeIf { timed } } }
    val isArabic = isArabicUi()
    val context = LocalContext.current
    // Android has no reduce-transparency setting; increased contrast (Android 14+) drops the blur.
    val blurs = remember {
        Build.VERSION.SDK_INT < 34 || context.getSystemService(UiModeManager::class.java).contrast <= 0f
    }
    val size = ReaderSizes[sizeStep]
    val listState = rememberLazyListState()
    var follows by remember { mutableStateOf(true) }
    var isAppScrolling by remember { mutableStateOf(false) }
    var isPlaced by remember { mutableStateOf(false) }
    // Only the followed āyah is in focus, and before the first āyah the basmalah, where the surah has that row.
    // Browsing shows every row in full ink.
    val focus = dimsOthers && follows && timed && (ayah != null || text.basmalah != null)
    val focused = ayah ?: 0
    val firstAyahIndex = if (text.basmalah != null) 1 else 0

    BoxWithConstraints(modifier = Modifier.fillMaxSize()) {
        // Room for the first and last āyāt to reach the centre. An untimed surah reads from its top.
        val half = if (timed) (maxHeight - bottomInset) / 2 else 24.dp
        val topMargin = with(LocalDensity.current) { 16.dp.roundToPx() }

        // Before the first āyah the reader shows the surah's opening row, so a surah that starts again shows its top
        // again. System animations off makes this a jump.
        LaunchedEffect(ayah, follows, size, half, timed) {
            if (!follows || !timed) return@LaunchedEffect
            isAppScrolling = true
            try {
                listState.follow(ayah?.let { it - 1 + firstAyahIndex } ?: 0, topMargin, animated = isPlaced)
                isPlaced = true
            } finally {
                isAppScrolling = false
            }
        }
        // Any scroll the reader didn't start is the listener browsing, which suspends following.
        LaunchedEffect(timed) {
            snapshotFlow { listState.isScrollInProgress && !isAppScrolling }
                .collect { browsing -> if (browsing && timed) follows = false }
        }

        LazyColumn(
            state = listState,
            contentPadding = PaddingValues(start = 20.dp, end = 20.dp, top = half, bottom = half + bottomInset),
            verticalArrangement = Arrangement.spacedBy((size * 0.9f).dp),
            modifier = Modifier.fillMaxSize(),
        ) {
            text.basmalah?.let { basmalah ->
                item(key = 0) {
                    ReaderRow(
                        text = basmalah,
                        label = stringResource(R.string.reader_basmalah),
                        plain = BasmalahPlain,
                        size = size * 0.9f,
                        marked = false,
                        distance = if (focus) focused else 0,
                        blurs = blurs,
                    )
                }
            }
            items(text.verses, key = { it.number }) { verse ->
                ReaderRow(
                    text = verse.text,
                    label = stringResource(R.string.reader_ayah, formatNumber(verse.number, isArabic)),
                    plain = verse.plain,
                    size = size.toFloat(),
                    marked = !focus && verse.number == ayah,
                    distance = if (focus) abs(verse.number - focused) else 0,
                    blurs = blurs,
                )
            }
            item(key = "credits") { ReaderCredits() }
        }

        AnimatedVisibility(
            visible = timed && !follows,
            enter = fadeIn(),
            exit = fadeOut(),
            modifier = Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 16.dp),
        ) {
            val stage = TilawaTheme.stage
            Button(
                onClick = { follows = true },
                colors = ButtonDefaults.buttonColors(
                    containerColor = stage.stageAccent,
                    contentColor = stage.stageOnAccent,
                ),
                elevation = ButtonDefaults.buttonElevation(defaultElevation = 6.dp),
            ) {
                Icon(TilawaIcons.NearMe, contentDescription = null, modifier = Modifier.size(18.dp))
                Spacer(modifier = Modifier.width(8.dp))
                Text(stringResource(R.string.reader_return))
            }
        }
    }
}

/**
 * Scrolls the row to the centre of the visible area, or to its first line when it is taller than that.
 * The list's top padding is half the visible height, so a row at offset 0 starts at the centre.
 */
private suspend fun LazyListState.follow(index: Int, topMargin: Int, animated: Boolean) {
    fun row() = layoutInfo.visibleItemsInfo.firstOrNull { it.index == index }
    if (row() == null) {
        if (animated) animateScrollToItem(index) else scrollToItem(index)
    }
    val row = row() ?: return
    val half = layoutInfo.beforeContentPadding
    val isTall = row.size > 2 * (half - topMargin)
    val delta = (row.offset + if (isTall) half - topMargin else row.size / 2).toFloat()
    if (animated) animateScrollBy(delta, tween(400)) else scrollBy(delta)
}

@Composable
private fun ReaderRow(
    text: String,
    label: String,
    plain: String,
    /** In dp. */
    size: Float,
    /** A dot before the first word marks the recited āyah when nothing is dimmed. */
    marked: Boolean,
    /** Rows away from the recited āyah while it is in focus; 0 draws in full ink. */
    distance: Int,
    blurs: Boolean,
) {
    val accent = TilawaTheme.stage.stageAccent
    val fontSize = with(LocalDensity.current) { size.dp.toSp() }
    val alpha by animateFloatAsState(
        targetValue = when (distance) { 0 -> 1f; 1 -> 0.36f; else -> 0.22f },
        animationSpec = tween(350),
    )
    val blur by animateDpAsState(
        targetValue = if (!blurs || distance == 0) 0.dp else if (distance == 1) 1.5.dp else 2.8.dp,
        animationSpec = tween(350),
    )
    Text(
        // The dot is always laid out, so marking a row never moves its words.
        text = remember(text) {
            buildAnnotatedString {
                appendInlineContent(DotId)
                append(text)
            }
        },
        inlineContent = mapOf(
            DotId to InlineTextContent(
                Placeholder(fontSize * 0.3f, fontSize * 0.44f, PlaceholderVerticalAlign.AboveBaseline),
            ) {
                Box(contentAlignment = Alignment.TopCenter, modifier = Modifier.fillMaxSize()) {
                    Box(
                        modifier = Modifier
                            .size((size * 0.15f).dp)
                            .background(if (marked) accent else Color.Transparent, CircleShape),
                    )
                }
            },
        ),
        // One right-to-left paragraph whichever way the app reads. The line is the font's own 1.76 of its
        // size plus 0.29 of spacing, which the default trim keeps between lines only.
        style = TextStyle(
            color = Color.White,
            fontFamily = QuranTextFont,
            fontSize = fontSize,
            lineHeight = fontSize * 2.05f,
            textAlign = TextAlign.Center,
            textDirection = TextDirection.Rtl,
        ),
        modifier = Modifier
            .fillMaxWidth()
            // A readable line on a tablet, centred in the panel.
            .wrapContentWidth()
            .widthIn(max = 600.dp)
            .alpha(alpha)
            // Unbounded, or the layer clips the marks that reach past the line.
            .blur(blur, BlurredEdgeTreatment.Unbounded)
            .clearAndSetSemantics { this.text = spoken(label, plain) },
    )
}

/** The row for TalkBack: its label, then the plain spelling tagged as Arabic so it is read in an Arabic voice. */
private fun spoken(label: String, plain: String): AnnotatedString = buildAnnotatedString {
    append(label)
    append(". ")
    withStyle(SpanStyle(localeList = LocaleList("ar"))) { append(plain) }
}

/** Who the text and its font belong to, and where to report a mistake, after the last āyah. */
@Composable
private fun ReaderCredits() {
    val uriHandler = LocalUriHandler.current
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier.fillMaxWidth().padding(top = 12.dp),
    ) {
        Text(
            text = stringResource(R.string.reader_credits),
            style = MaterialTheme.typography.labelSmall,
            color = TilawaTheme.stage.secondaryText,
            textAlign = TextAlign.Center,
        )
        // A device with no browser has nowhere to open the page.
        TextButton(onClick = { try { uriHandler.openUri(ReportMistakeUrl) } catch (_: IllegalArgumentException) {} }) {
            Text(stringResource(R.string.reader_report_mistake), style = MaterialTheme.typography.labelSmall)
        }
    }
}

/** Text size and the fading switch, in a menu from the reader's header. */
@Composable
fun ReaderTextMenu(preferences: AppPreferences, modifier: Modifier = Modifier) {
    val sizeStep by preferences.readerTextSize.collectAsStateWithLifecycle()
    val dimsOthers by preferences.readerDimsOthers.collectAsStateWithLifecycle()
    var isOpen by remember { mutableStateOf(false) }
    Box(modifier = modifier) {
        IconButton(onClick = { isOpen = true }) {
            Icon(
                imageVector = TilawaIcons.TextSize,
                contentDescription = stringResource(R.string.reader_text_size),
                tint = Color.White.copy(alpha = 0.78f),
            )
        }
        DropdownMenu(expanded = isOpen, onDismissRequest = { isOpen = false }) {
            // A stop for each size. The letter at either end moves it one stop.
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier.width(280.dp).padding(start = 12.dp, end = 12.dp, bottom = 8.dp),
            ) {
                SizeStepButton(
                    name = stringResource(R.string.reader_smaller_text),
                    glyphSize = 14.sp,
                    enabled = sizeStep > 0,
                    onClick = { preferences.setReaderTextSize(sizeStep - 1) },
                )
                val name = stringResource(R.string.reader_text_size)
                // The saved step is the value: the slider shows it and only reports where it was moved to.
                val slider = remember { SliderState(sizeStep.toFloat(), ReaderSizes.size - 2, 0f..ReaderSizes.lastIndex.toFloat()) }
                slider.value = sizeStep.toFloat()
                Slider(
                    state = slider,
                    onValueChange = { preferences.setReaderTextSize(it.roundToInt()) },
                    modifier = Modifier.weight(1f).semantics { contentDescription = name },
                )
                SizeStepButton(
                    name = stringResource(R.string.reader_larger_text),
                    glyphSize = 22.sp,
                    enabled = sizeStep < ReaderSizes.lastIndex,
                    onClick = { preferences.setReaderTextSize(sizeStep + 1) },
                )
            }
            HorizontalDivider()
            DropdownMenuItem(
                text = { Text(stringResource(R.string.reader_dim_others)) },
                trailingIcon = { Switch(checked = dimsOthers, onCheckedChange = null) },
                onClick = { preferences.setReaderDimsOthers(!dimsOthers) },
                modifier = Modifier.semantics {
                    role = Role.Switch
                    toggleableState = ToggleableState(dimsOthers)
                },
            )
        }
    }
}

/** The letter A on a round button, small or large, named for what it does. */
@Composable
private fun SizeStepButton(name: String, glyphSize: TextUnit, enabled: Boolean, onClick: () -> Unit) {
    FilledTonalIconButton(
        onClick = onClick,
        enabled = enabled,
        modifier = Modifier.semantics { contentDescription = name },
    ) {
        Text("A", fontSize = glyphSize, modifier = Modifier.clearAndSetSemantics {})
    }
}
