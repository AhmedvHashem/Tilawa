package com.hashem.tilawa

import android.content.Context
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.performTouchInput
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.google.common.truth.Truth.assertThat
import com.hashem.tilawa.designsystem.TilawaDarkStageTheme
import com.hashem.tilawa.features.player.AyahLensBand
import com.hashem.tilawa.playback.AyahSpan
import com.hashem.tilawa.playback.PlaybackClockState
import kotlinx.coroutines.flow.MutableStateFlow
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class AyahLensGestureTest {

    @get:Rule
    val composeTestRule = createComposeRule()

    private val spans = (1..10).map { ayah ->
        AyahSpan(
            ayah = ayah,
            startMs = (ayah - 1) * 10_000L,
            endMs = ayah * 10_000L,
        )
    }

    @Test
    fun draggingMidSurahStartsFromCurrentShownMsNotStaleZero() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val clockFlow = MutableStateFlow(
            PlaybackClockState(elapsedMs = 0L, durationMs = 100_000L, ayah = 1)
        )
        val committedSeeks = mutableListOf<Long>()

        composeTestRule.setContent {
            TilawaDarkStageTheme {
                AyahLensBand(
                    clockFlow = clockFlow,
                    spans = spans,
                    versesCount = 10,
                    onSeekMs = { committedSeeks += it },
                    onPreviousAyah = {},
                    onNextAyah = {},
                )
            }
        }

        // Advance mid-surah WITHOUT changing spans or durationMs (H2 regression setup)
        composeTestRule.runOnUiThread {
            clockFlow.value = PlaybackClockState(elapsedMs = 50_000L, durationMs = 100_000L, ayah = 6)
        }
        composeTestRule.waitForIdle()

        // Dragging finger to the left advances forward in time from current 50_000ms
        composeTestRule
            .onNodeWithContentDescription(context.getString(R.string.player_ayah_lens_description))
            .performTouchInput {
                down(center)
                moveBy(Offset(-120f, 0f))
                up()
            }
        composeTestRule.waitForIdle()

        assertThat(committedSeeks).hasSize(1)
        assertThat(committedSeeks.first()).isGreaterThan(50_000L)
    }

    @Test
    fun tappingAyahRuleCommitsExactTappedAyahStartMs() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val clockFlow = MutableStateFlow(
            PlaybackClockState(elapsedMs = 50_000L, durationMs = 100_000L, ayah = 6)
        )
        val committedSeeks = mutableListOf<Long>()

        composeTestRule.setContent {
            TilawaDarkStageTheme {
                AyahLensBand(
                    clockFlow = clockFlow,
                    spans = spans,
                    versesCount = 10,
                    onSeekMs = { committedSeeks += it },
                    onPreviousAyah = {},
                    onNextAyah = {},
                )
            }
        }
        composeTestRule.waitForIdle()

        // Tap to the right of center -> selects an āyah strictly after current 50_000ms
        composeTestRule
            .onNodeWithContentDescription(context.getString(R.string.player_ayah_lens_description))
            .performTouchInput {
                down(Offset(x = center.x + width * 0.25f, y = center.y))
                up()
            }
        composeTestRule.waitForIdle()

        assertThat(committedSeeks).hasSize(1)
        val target = committedSeeks.first()
        assertThat(target).isGreaterThan(50_000L)
        assertThat(spans.map { it.startMs }).contains(target)
    }
}
