package com.hashem.tilawa.components

import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.statusBars
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.unit.dp

private val StatusBarScrimEasing = CubicBezierEasing(0.40f, 0.0f, 0.74f, 1.0f)

@Composable
fun StatusBarProtection(
    color: Color = MaterialTheme.colorScheme.background.copy(alpha = 0.90f),
    modifier: Modifier = Modifier,
) {
    val density = LocalDensity.current
    val statusBarTopPx = WindowInsets.statusBars.getTop(density)
    if (statusBarTopPx <= 0) return

    val brush = remember(color) {
        val steps = 16
        Brush.verticalGradient(
            colorStops = Array(steps + 1) { index ->
                val t = index / steps.toFloat()
                t to color.copy(alpha = color.alpha * StatusBarScrimEasing.transform(1f - t))
            },
        )
    }

    Spacer(
        modifier = modifier
            .fillMaxWidth()
            .height(with(density) { statusBarTopPx.toDp() } + 52.dp)
            .background(brush = brush),
    )
}
