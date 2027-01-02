package com.hashem.tilawa.features.player

import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.SliderState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.formatClockTime
import com.hashem.tilawa.designsystem.formatRemainingTime
import com.hashem.tilawa.designsystem.isArabicUi
import com.hashem.tilawa.playback.PlaybackClockState
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.StateFlow
import kotlin.math.abs

/** The seek bar with its times: under it in the player, or at its ends in the tablet's mini player. */
@Composable
internal fun NowPlayingTimeRule(
    trackKey: Any?,
    clockFlow: StateFlow<PlaybackClockState>,
    accent: Color,
    trackColor: Color,
    secondaryText: Color,
    onSeekMs: (Long) -> Unit,
    modifier: Modifier = Modifier,
    isInline: Boolean = false,
    showsTimes: Boolean = true,
) {
    val clock by clockFlow.collectAsStateWithLifecycle()
    val isArabic = isArabicUi()
    var isDragging by remember(trackKey) { mutableStateOf(false) }
    var dragValueMs by remember(trackKey) { mutableFloatStateOf(0f) }
    var holdTargetMs by remember(trackKey) { mutableStateOf<Long?>(null) }

    LaunchedEffect(holdTargetMs) {
        if (holdTargetMs != null) {
            delay(3_000L)
            holdTargetMs = null
        }
    }

    LaunchedEffect(clock.elapsedMs, holdTargetMs, isDragging) {
        val held = holdTargetMs
        if (!isDragging && held != null && abs(clock.elapsedMs - held) < 750L) {
            holdTargetMs = null
        }
    }

    val duration = clock.durationMs.coerceAtLeast(1L).toFloat()
    val activeMs = when {
        isDragging -> dragValueMs.toLong()
        holdTargetMs != null -> holdTargetMs ?: clock.elapsedMs
        else -> clock.elapsedMs
    }
    val shownMs = activeMs.coerceIn(0L, clock.durationMs.coerceAtLeast(0L))
    val sliderValue = when {
        isDragging -> dragValueMs
        holdTargetMs != null -> (holdTargetMs ?: clock.elapsedMs).toFloat()
        else -> clock.elapsedMs.toFloat()
    }.coerceIn(0f, duration)

    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        val sliderLabel = stringResource(R.string.player_position)
        val sliderStateLabel = if (clock.durationMs > 0L) {
            stringResource(
                R.string.player_time_of,
                formatClockTime(shownMs, isArabic),
                formatClockTime(clock.durationMs, isArabic),
            )
        } else {
            ""
        }
        val colors = SliderDefaults.colors(
            thumbColor = accent,
            activeTrackColor = accent,
            inactiveTrackColor = trackColor,
        )
        val onSlide: (Float) -> Unit = { value ->
            isDragging = true
            dragValueMs = value
            holdTargetMs = null
        }
        val onSlideFinished: () -> Unit = {
            val target = dragValueMs.toLong().coerceIn(0L, clock.durationMs.coerceAtLeast(0L))
            isDragging = false
            holdTargetMs = target
            onSeekMs(target)
        }
        val isEnabled = clock.durationMs > 0L
        // The position above is the value: the slider shows it and only reports where it was moved to.
        val sliderState = remember(duration) { SliderState(sliderValue, 0, 0f..duration) }
        sliderState.value = sliderValue
        val interactionSource = remember { MutableInteractionSource() }
        val slider: @Composable (Modifier) -> Unit = { sliderModifier ->
            Slider(
                state = sliderState,
                onValueChange = onSlide,
                onValueChangeFinished = onSlideFinished,
                enabled = isEnabled,
                colors = colors,
                interactionSource = interactionSource,
                thumb = {
                    SliderDefaults.Thumb(
                        interactionSource = interactionSource,
                        colors = colors,
                        enabled = isEnabled,
                        thumbSize = DpSize(4.dp, if (isInline) 22.dp else 44.dp),
                    )
                },
                track = {
                    SliderDefaults.Track(
                        sliderState = it,
                        colors = colors,
                        enabled = isEnabled,
                        modifier = if (isInline) Modifier.height(6.dp) else Modifier,
                    )
                },
                modifier = sliderModifier.semantics {
                    contentDescription = sliderLabel
                    if (sliderStateLabel.isNotEmpty()) {
                        stateDescription = sliderStateLabel
                    }
                },
            )
        }
        val elapsed: @Composable () -> Unit = {
            Text(
                text = formatClockTime(shownMs, isArabic),
                style = MaterialTheme.typography.labelSmall,
                color = secondaryText,
            )
        }
        val remaining: @Composable () -> Unit = {
            Text(
                text = if (clock.durationMs > 0L) {
                    formatRemainingTime(shownMs, clock.durationMs, isArabic)
                } else {
                    "--:--"
                },
                style = MaterialTheme.typography.labelSmall,
                color = secondaryText,
            )
        }
        if (isInline) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp),
                modifier = modifier,
            ) {
                if (showsTimes) elapsed()
                slider(Modifier.weight(1f))
                if (showsTimes) remaining()
            }
        } else {
            Column(modifier = modifier.fillMaxWidth()) {
                slider(Modifier)
                Row(
                    horizontalArrangement = Arrangement.SpaceBetween,
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 4.dp),
                ) {
                    elapsed()
                    remaining()
                }
            }
        }
    }
}
