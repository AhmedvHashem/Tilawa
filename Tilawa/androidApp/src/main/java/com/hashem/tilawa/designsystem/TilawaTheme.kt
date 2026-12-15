package com.hashem.tilawa.designsystem

import android.os.Build
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.hashem.tilawa.platform.AccentChoice
import com.hashem.tilawa.platform.AppearanceChoice

@Immutable
data class TilawaBrandColors(
    val mushafSurface: Color,
    val mushafInk: Color,
    val ornamentSurface: Color,
    val ornamentBorder: Color,
    val ornamentTitle: Color,
    val ornamentSubtitle: Color,
)

@Immutable
data class TilawaStageColors(
    val obsidianTop: Color = Color(0xFF121315),
    val obsidianBottom: Color = Color(0xFF070708),
    val obsidianTile: Color = Color(0xFF121214),
    val goldLeafTop: Color = Color(0xFFF0DEAE),
    val goldLeafInk: Color = Color(0xFFE2C88E),
    val goldLeafBottom: Color = Color(0xFFC9A45C),
    val secondaryText: Color = Color(0x9EFFFFFF),
    val stageAccent: Color,
    val stageOnAccent: Color,
    val stageGlow: Color,
)

private val LightBrandColors = TilawaBrandColors(
    mushafSurface = Color(0xFFFDFBF7),
    mushafInk = Color(0xFF1A1613),
    ornamentSurface = Color(0xFFFBF6EC),
    ornamentBorder = Color(0xFFB08A3E),
    ornamentTitle = Color(0xFF6B5220),
    ornamentSubtitle = Color(0xFF8A6E33),
)

private val DarkBrandColors = TilawaBrandColors(
    mushafSurface = Color(0xFF17140F),
    mushafInk = Color(0xFFEDE6D8),
    ornamentSurface = Color(0xFF211B12),
    ornamentBorder = Color(0xFFC9A45C),
    ornamentTitle = Color(0xFFE2C88E),
    ornamentSubtitle = Color(0xFFB69A63),
)

private val LightSystemColorScheme = lightColorScheme(
    primary = Color(0xFF3F5F90),
    onPrimary = Color(0xFFFFFFFF),
    primaryContainer = Color(0xFFD6E3FF),
    onPrimaryContainer = Color(0xFF0F1C2E),
    secondary = Color(0xFF3F5F90),
    onSecondary = Color(0xFFFFFFFF),
    secondaryContainer = Color(0xFFD6E3FF),
    onSecondaryContainer = Color(0xFF0F1C2E),
    background = Color(0xFFF8FAF8),
    onBackground = Color(0xFF191C1B),
    surface = Color(0xFFF8FAF8),
    onSurface = Color(0xFF191C1B),
    surfaceVariant = Color(0xFFE6E9E6),
    onSurfaceVariant = Color(0xFF414846),
    surfaceContainerLowest = Color(0xFFFFFFFF),
    surfaceContainerLow = Color(0xFFF2F4F2),
    surfaceContainer = Color(0xFFECEFEC),
    surfaceContainerHigh = Color(0xFFE6E9E6),
    surfaceContainerHighest = Color(0xFFE1E3E1),
    outline = Color(0xFF717876),
    outlineVariant = Color(0xFFC1C8C5),
    error = Color(0xFFBA1A1A),
    onError = Color(0xFFFFFFFF),
)

private val DarkSystemColorScheme = darkColorScheme(
    primary = Color(0xFFA8C8FF),
    onPrimary = Color(0xFF0A305F),
    primaryContainer = Color(0xFF3A4760),
    onPrimaryContainer = Color(0xFFD6E3FF),
    secondary = Color(0xFFA8C8FF),
    onSecondary = Color(0xFF0A305F),
    secondaryContainer = Color(0xFF3A4760),
    onSecondaryContainer = Color(0xFFD6E3FF),
    background = Color(0xFF111413),
    onBackground = Color(0xFFE1E3E1),
    surface = Color(0xFF111413),
    onSurface = Color(0xFFE1E3E1),
    surfaceVariant = Color(0xFF272B29),
    onSurfaceVariant = Color(0xFFC1C8C5),
    surfaceContainerLowest = Color(0xFF0C0F0E),
    surfaceContainerLow = Color(0xFF191C1B),
    surfaceContainer = Color(0xFF1D201F),
    surfaceContainerHigh = Color(0xFF272B29),
    surfaceContainerHighest = Color(0xFF323634),
    outline = Color(0xFF8B9290),
    outlineVariant = Color(0xFF414846),
    error = Color(0xFFFFB4AB),
    onError = Color(0xFF690005),
)

private val LightGreenColorScheme = LightSystemColorScheme.copy(
    primary = Color(0xFF1B7A5A),
    onPrimary = Color(0xFFFFFFFF),
    primaryContainer = Color(0xFFCDE9DB),
    onPrimaryContainer = Color(0xFF0B3A2B),
    secondary = Color(0xFF1B7A5A),
    onSecondary = Color(0xFFFFFFFF),
    secondaryContainer = Color(0xFFCDE9DB),
    onSecondaryContainer = Color(0xFF0B3A2B),
)

private val DarkGreenColorScheme = DarkSystemColorScheme.copy(
    primary = Color(0xFF8AD8B5),
    onPrimary = Color(0xFF003826),
    primaryContainer = Color(0xFF2F4A3F),
    onPrimaryContainer = Color(0xFFCDE9DB),
    secondary = Color(0xFF8AD8B5),
    onSecondary = Color(0xFF003826),
    secondaryContainer = Color(0xFF2F4A3F),
    onSecondaryContainer = Color(0xFFCDE9DB),
)

private val LightGoldColorScheme = LightSystemColorScheme.copy(
    primary = Color(0xFF97762B),
    onPrimary = Color(0xFFFFFFFF),
    primaryContainer = Color(0xFFF6E3BA),
    onPrimaryContainer = Color(0xFF2A1F04),
    secondary = Color(0xFF97762B),
    onSecondary = Color(0xFFFFFFFF),
    secondaryContainer = Color(0xFFF6E3BA),
    onSecondaryContainer = Color(0xFF2A1F04),
)

private val DarkGoldColorScheme = DarkSystemColorScheme.copy(
    primary = Color(0xFFE8C46E),
    onPrimary = Color(0xFF3D2E00),
    primaryContainer = Color(0xFF56451A),
    onPrimaryContainer = Color(0xFFF6E3BA),
    secondary = Color(0xFFE8C46E),
    onSecondary = Color(0xFF3D2E00),
    secondaryContainer = Color(0xFF56451A),
    onSecondaryContainer = Color(0xFFF6E3BA),
)

val LocalTilawaBrandColors = staticCompositionLocalOf { LightBrandColors }
val LocalTilawaStageColors = staticCompositionLocalOf {
    TilawaStageColors(
        stageAccent = Color(0xFF3FBF8F),
        stageOnAccent = Color(0xFF06100C),
        stageGlow = Color(0x4D3FBF8F),
    )
}
val LocalTilawaDarkTheme = staticCompositionLocalOf { false }
val LocalTilawaAccentChoice = staticCompositionLocalOf { AccentChoice.SYSTEM }
val LocalMiniPlayerInset = compositionLocalOf<Dp> { 0.dp }

object TilawaTheme {
    val brand: TilawaBrandColors
        @Composable
        @ReadOnlyComposable
        get() = LocalTilawaBrandColors.current

    val stage: TilawaStageColors
        @Composable
        @ReadOnlyComposable
        get() = LocalTilawaStageColors.current

    val isDark: Boolean
        @Composable
        @ReadOnlyComposable
        get() = LocalTilawaDarkTheme.current
}

@Composable
fun TilawaTheme(
    appearance: AppearanceChoice = AppearanceChoice.SYSTEM,
    accent: AccentChoice = AccentChoice.SYSTEM,
    content: @Composable () -> Unit,
) {
    val darkTheme = when (appearance) {
        AppearanceChoice.SYSTEM -> isSystemInDarkTheme()
        AppearanceChoice.LIGHT -> false
        AppearanceChoice.DARK -> true
    }

    val colorScheme = resolveColorScheme(darkTheme = darkTheme, accent = accent)
    val brandColors = if (darkTheme) DarkBrandColors else LightBrandColors
    val stageColors = resolveStageColors(accent = accent)

    CompositionLocalProvider(
        LocalTilawaBrandColors provides brandColors,
        LocalTilawaStageColors provides stageColors,
        LocalTilawaDarkTheme provides darkTheme,
        LocalTilawaAccentChoice provides accent,
    ) {
        MaterialTheme(
            colorScheme = colorScheme,
            content = content,
        )
    }
}

/**
 * Forces the dark obsidian stage palette for Now Playing and Reciter Detail,
 * regardless of whether the app is currently in light or dark mode.
 */
@Composable
fun TilawaDarkStageTheme(
    accent: AccentChoice = LocalTilawaAccentChoice.current,
    content: @Composable () -> Unit,
) {
    val darkColorScheme = resolveColorScheme(darkTheme = true, accent = accent)
    val stageColors = resolveStageColors(accent = accent)
    CompositionLocalProvider(
        LocalTilawaBrandColors provides DarkBrandColors,
        LocalTilawaStageColors provides stageColors,
        LocalTilawaDarkTheme provides true,
        LocalTilawaAccentChoice provides accent,
    ) {
        MaterialTheme(
            colorScheme = darkColorScheme,
            content = content,
        )
    }
}

@Composable
private fun resolveColorScheme(darkTheme: Boolean, accent: AccentChoice): ColorScheme {
    val context = LocalContext.current
    return when (accent) {
        AccentChoice.SYSTEM -> {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                val dynamic = if (darkTheme) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
                val base = if (darkTheme) DarkSystemColorScheme else LightSystemColorScheme
                dynamic.copy(
                    background = base.background,
                    surface = base.surface,
                    surfaceVariant = base.surfaceVariant,
                    surfaceContainerLowest = base.surfaceContainerLowest,
                    surfaceContainerLow = base.surfaceContainerLow,
                    surfaceContainer = base.surfaceContainer,
                    surfaceContainerHigh = base.surfaceContainerHigh,
                    surfaceContainerHighest = base.surfaceContainerHighest,
                )
            } else {
                if (darkTheme) DarkSystemColorScheme else LightSystemColorScheme
            }
        }
        AccentChoice.GREEN -> if (darkTheme) DarkGreenColorScheme else LightGreenColorScheme
        AccentChoice.GOLD -> if (darkTheme) DarkGoldColorScheme else LightGoldColorScheme
    }
}

@Composable
private fun resolveStageColors(accent: AccentChoice): TilawaStageColors {
    val (stageAccent, stageOnAccent) = when (accent) {
        AccentChoice.GREEN -> Color(0xFF3FBF8F) to Color(0xFF06100C)
        AccentChoice.GOLD -> Color(0xFFD8B463) to Color(0xFF211705)
        AccentChoice.SYSTEM -> {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                val dynamicDark = dynamicDarkColorScheme(LocalContext.current)
                dynamicDark.primary to dynamicDark.onPrimary
            } else {
                Color(0xFFA8C8FF) to Color(0xFF0A305F)
            }
        }
    }
    return TilawaStageColors(
        stageAccent = stageAccent,
        stageOnAccent = stageOnAccent,
        stageGlow = stageAccent.copy(alpha = 0.30f),
    )
}

fun artworkAccentArgb(context: android.content.Context, accent: AccentChoice): Int = when (accent) {
    AccentChoice.GREEN -> Color(0xFF3FBF8F).toArgb()
    AccentChoice.GOLD -> Color(0xFFD8B463).toArgb()
    AccentChoice.SYSTEM -> {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            dynamicDarkColorScheme(context).primary.toArgb()
        } else {
            Color(0xFFA8C8FF).toArgb()
        }
    }
}
