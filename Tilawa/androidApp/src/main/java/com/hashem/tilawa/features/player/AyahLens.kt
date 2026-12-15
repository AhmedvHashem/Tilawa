package com.hashem.tilawa.features.player

import android.graphics.Paint
import android.os.SystemClock
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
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
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.TilawaTheme
import com.hashem.tilawa.designsystem.formatNumber
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.playback.AyahSpan
import com.hashem.tilawa.playback.PlaybackClockState
import kotlinx.coroutines.flow.StateFlow
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.sin

/**
 * Interactive āyah lens: a horizontal rule of the surah's āyāt sliding beneath
 * a fixed center octagram medallion, flanked by previous/next āyah buttons.
 */
@Composable
fun AyahLensBand(
    clockFlow: StateFlow<PlaybackClockState>,
    spans: List<AyahSpan>,
    versesCount: Int,
    onSeekMs: (Long) -> Unit,
    onPreviousAyah: () -> Unit,
    onNextAyah: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val clock by clockFlow.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    val stageAccent = TilawaTheme.stage.stageAccent

    var dragTimeMs by remember { mutableStateOf<Long?>(null) }
    var holdTargetMs by remember { mutableStateOf<Long?>(null) }
    var holdUntilMs by remember { mutableStateOf(0L) }

    LaunchedEffect(spans) {
        dragTimeMs = null
        holdTargetMs = null
    }

    LaunchedEffect(clock.elapsedMs) {
        val held = holdTargetMs
        if (held != null && (abs(clock.elapsedMs - held) < 750L || SystemClock.elapsedRealtime() > holdUntilMs)) {
            holdTargetMs = null
        }
    }

    val shownMs = (dragTimeMs ?: holdTargetMs ?: clock.elapsedMs)
        .coerceIn(0L, max(clock.durationMs, 1L))
    val activeAyah = remember(spans, shownMs) {
        val idx = spans.indexAt(shownMs)
        idx?.let { if (shownMs < spans[it].endMs) spans[it].ayah else null }
    }
    val shownAyah = if (dragTimeMs == null && holdTargetMs == null) clock.ayah else activeAyah

    val ayahStatusText = if (shownAyah != null && shownAyah > 0) {
        stringResource(
            R.string.player_ayah_position,
            formatNumber(shownAyah, isArabic),
            formatNumber(versesCount, isArabic),
        )
    } else {
        ""
    }

    val lensDescription = stringResource(R.string.player_ayah_lens_description)

    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = modifier.fillMaxWidth(),
        ) {
            Text(
                text = ayahStatusText,
                style = MaterialTheme.typography.labelMedium,
                fontWeight = FontWeight.SemiBold,
                color = stageAccent,
                textAlign = TextAlign.Center,
                modifier = Modifier.heightIn(min = 18.dp),
            )

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(2.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .height(48.dp)
                    .padding(horizontal = 4.dp),
            ) {
                IconButton(
                    onClick = onPreviousAyah,
                    enabled = spans.isNotEmpty(),
                    modifier = Modifier.size(48.dp),
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowLeft,
                        contentDescription = stringResource(R.string.player_previous_ayah),
                        tint = Color.White.copy(alpha = if (spans.isNotEmpty()) 0.72f else 0.30f),
                    )
                }

                AyahLensRule(
                    spans = spans,
                    shownMs = shownMs,
                    durationMs = clock.durationMs,
                    medallionAyah = shownAyah,
                    isArabic = isArabic,
                    stageAccent = stageAccent,
                    onDrag = { targetMs -> dragTimeMs = targetMs },
                    onCommitSeek = { targetMs ->
                        dragTimeMs = null
                        holdTargetMs = targetMs
                        holdUntilMs = SystemClock.elapsedRealtime() + 3000L
                        onSeekMs(targetMs)
                    },
                    onCancelDrag = { dragTimeMs = null },
                    modifier = Modifier
                        .weight(1f)
                        .height(48.dp)
                        .semantics {
                            contentDescription = lensDescription
                            stateDescription = ayahStatusText
                        },
                )

                IconButton(
                    onClick = onNextAyah,
                    enabled = spans.isNotEmpty(),
                    modifier = Modifier.size(48.dp),
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.KeyboardArrowRight,
                        contentDescription = stringResource(R.string.player_next_ayah),
                        tint = Color.White.copy(alpha = if (spans.isNotEmpty()) 0.72f else 0.30f),
                    )
                }
            }
        }
    }
}

@Composable
private fun AyahLensRule(
    spans: List<AyahSpan>,
    shownMs: Long,
    durationMs: Long,
    medallionAyah: Int?,
    isArabic: Boolean,
    stageAccent: Color,
    onDrag: (Long) -> Unit,
    onCommitSeek: (Long) -> Unit,
    onCancelDrag: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val density = LocalDensity.current
    val fadePx = with(density) { 28.dp.toPx() }
    val basePpsPx = with(density) { 3.dp.toPx() }
    val minLabelRoomPx = with(density) { 18.dp.toPx() }
    val lineY = with(density) { 28.dp.toPx() }
    val medallionOuterR = with(density) { 13.5.dp.toPx() }
    val medallionInnerR = medallionOuterR * 0.7654f
    val discRadius = with(density) { 19.dp.toPx() }

    val labelPaint = remember(density) {
        Paint(Paint.ANTI_ALIAS_FLAG).apply {
            textAlign = Paint.Align.CENTER
            textSize = with(density) { 9.5.sp.toPx().coerceAtMost(13.dp.toPx()) }
        }
    }
    val medallionPaint = remember(density) {
        Paint(Paint.ANTI_ALIAS_FLAG).apply {
            textAlign = Paint.Align.CENTER
            textSize = with(density) { 9.sp.toPx().coerceAtMost(10.5.dp.toPx()) }
            isFakeBoldText = true
        }
    }

    val currentShownMs by rememberUpdatedState(shownMs)
    val currentOnDrag by rememberUpdatedState(onDrag)
    val currentOnCommitSeek by rememberUpdatedState(onCommitSeek)
    val currentOnCancelDrag by rememberUpdatedState(onCancelDrag)

    var dragOriginMs by remember { mutableStateOf(0L) }
    var dragAccumulatedDx by remember { mutableStateOf(0f) }

    Box(
        modifier = modifier
            .pointerInput(spans, durationMs) {
                detectTapGestures { offset ->
                    if (spans.isEmpty() || durationMs <= 0L) return@detectTapGestures
                    val width = size.width.toFloat()
                    val ppsPx = scalePxPerSec(width, durationMs, basePpsPx, fadePx)
                    val tappedMs = (currentShownMs + ((offset.x - width / 2f) / ppsPx * 1000f)).toLong()
                    val idx = spans.indexAt(tappedMs)
                    val target = if (idx != null) spans[idx].startMs else 0L
                    currentOnCommitSeek(target.coerceIn(0L, durationMs))
                }
            }
            .pointerInput(spans, durationMs) {
                detectHorizontalDragGestures(
                    onDragStart = {
                        dragOriginMs = currentShownMs
                        dragAccumulatedDx = 0f
                    },
                    onDragCancel = { currentOnCancelDrag() },
                    onDragEnd = {
                        if (spans.isEmpty() || durationMs <= 0L) {
                            currentOnCancelDrag()
                            return@detectHorizontalDragGestures
                        }
                        val width = size.width.toFloat()
                        val ppsPx = scalePxPerSec(width, durationMs, basePpsPx, fadePx)
                        val target = (dragOriginMs - (dragAccumulatedDx / ppsPx * 1000f)).toLong()
                            .coerceIn(0L, durationMs)
                        currentOnCommitSeek(target)
                    },
                    onHorizontalDrag = { change, dragAmount ->
                        change.consume()
                        if (spans.isEmpty() || durationMs <= 0L) return@detectHorizontalDragGestures
                        dragAccumulatedDx += dragAmount
                        val width = size.width.toFloat()
                        val ppsPx = scalePxPerSec(width, durationMs, basePpsPx, fadePx)
                        val preview = (dragOriginMs - (dragAccumulatedDx / ppsPx * 1000f)).toLong()
                            .coerceIn(0L, durationMs)
                        currentOnDrag(preview)
                    },
                )
            },
    ) {
        Canvas(
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer { compositingStrategy = CompositingStrategy.Offscreen },
        ) {
            val mid = size.width / 2f
            val ppsPx = scalePxPerSec(size.width, durationMs, basePpsPx, fadePx)
            val timeSec = shownMs / 1000f
            val durSec = durationMs / 1000f
            fun xAt(sec: Float): Float = mid + (sec - timeSec) * ppsPx

            // Active āyah highlight band
            val currentIdx = spans.indexAt(shownMs)
            if (currentIdx != null && shownMs < spans[currentIdx].endMs) {
                val span = spans[currentIdx]
                val left = xAt(span.startMs / 1000f)
                val bandW = ((span.endMs - span.startMs) / 1000f) * ppsPx
                drawRoundRect(
                    color = stageAccent.copy(alpha = 0.14f),
                    topLeft = Offset(left, lineY - 6.dp.toPx()),
                    size = Size(bandW, 12.dp.toPx()),
                    cornerRadius = CornerRadius(6.dp.toPx(), 6.dp.toPx()),
                )
            }

            // Base line & read progress line
            val firstSec = (spans.firstOrNull()?.startMs ?: 0L) / 1000f
            val startX = max(xAt(firstSec), -2f)
            val endX = minOf(xAt(durSec), size.width + 2f)
            if (startX < endX) {
                drawLine(
                    color = Color.White.copy(alpha = 0.22f),
                    start = Offset(startX, lineY),
                    end = Offset(endX, lineY),
                    strokeWidth = 1.dp.toPx(),
                )
                if (startX < mid) {
                    drawLine(
                        color = stageAccent,
                        start = Offset(startX, lineY),
                        end = Offset(minOf(mid, endX), lineY),
                        strokeWidth = 1.8.dp.toPx(),
                    )
                }
            }

            // Visible ayah end dots and numbers
            val reachMs = ((mid / ppsPx) * 1000f).toLong() + 1000L
            var idx = spans.indexAt((shownMs - reachMs).coerceAtLeast(0L)) ?: 0
            while (idx < spans.size && spans[idx].startMs <= shownMs + reachMs) {
                val span = spans[idx]
                idx += 1
                val ex = xAt(span.endMs / 1000f)
                val read = ex <= mid
                val dotColor = if (read) stageAccent else Color.White.copy(alpha = 0.55f)
                drawCircle(
                    color = dotColor,
                    radius = 2.dp.toPx(),
                    center = Offset(ex, lineY),
                )
                val spanWidth = ((span.endMs - span.startMs) / 1000f) * ppsPx
                if (spanWidth >= minLabelRoomPx && span.ayah > 0) {
                    labelPaint.color = dotColor.toArgb()
                    drawContext.canvas.nativeCanvas.drawText(
                        formatNumber(span.ayah, isArabic),
                        ex,
                        lineY - 9.dp.toPx(),
                        labelPaint,
                    )
                }
            }

            // Fade edges via DstIn mask
            val fadeFraction = (fadePx / size.width.coerceAtLeast(1f)).coerceIn(0.01f, 0.35f)
            drawRect(
                brush = Brush.horizontalGradient(
                    0f to Color.Transparent,
                    fadeFraction to Color.Black,
                    1f - fadeFraction to Color.Black,
                    1f to Color.Transparent,
                ),
                blendMode = BlendMode.DstIn,
            )

            // Center medallion background disc to clear rule behind octagram
            drawCircle(
                brush = Brush.radialGradient(
                    colors = listOf(Color(0xFF101113), Color(0xFF101113), Color.Transparent),
                    center = Offset(mid, lineY),
                    radius = discRadius,
                ),
                radius = discRadius,
                center = Offset(mid, lineY),
            )

            val octagram = buildOctagramPath(
                cx = mid,
                cy = lineY,
                outerR = medallionOuterR,
                innerR = medallionInnerR,
            )
            drawPath(octagram, color = Color(0xFF101113))
            drawPath(octagram, color = stageAccent, style = Stroke(width = 1.2.dp.toPx()))

            if (medallionAyah != null && medallionAyah > 0) {
                medallionPaint.color = stageAccent.toArgb()
                val textY = lineY - (medallionPaint.descent() + medallionPaint.ascent()) / 2f
                drawContext.canvas.nativeCanvas.drawText(
                    formatNumber(medallionAyah, isArabic),
                    mid,
                    textY,
                    medallionPaint,
                )
            }
        }
    }
}

private fun scalePxPerSec(
    widthPx: Float,
    durationMs: Long,
    basePpsPx: Float,
    fadePx: Float,
): Float {
    if (durationMs <= 0L) return basePpsPx
    val durSec = durationMs / 1000f
    return max(basePpsPx, ((widthPx / 2f) - fadePx).coerceAtLeast(1f) / durSec)
}

private fun List<AyahSpan>.indexAt(positionMs: Long): Int? {
    var low = 0
    var high = size
    while (low < high) {
        val mid = (low + high) ushr 1
        if (this[mid].startMs <= positionMs) low = mid + 1 else high = mid
    }
    return if (low > 0) low - 1 else null
}

private fun buildOctagramPath(
    cx: Float,
    cy: Float,
    outerR: Float,
    innerR: Float,
): Path {
    val path = Path()
    for (k in 0 until 16) {
        val angleRad = (k * 22.5 - 90.0) * PI / 180.0
        val radius = if (k % 2 == 0) outerR else innerR
        val x = cx + (radius * cos(angleRad)).toFloat()
        val y = cy + (radius * sin(angleRad)).toFloat()
        if (k == 0) path.moveTo(x, y) else path.lineTo(x, y)
    }
    path.close()
    return path
}
