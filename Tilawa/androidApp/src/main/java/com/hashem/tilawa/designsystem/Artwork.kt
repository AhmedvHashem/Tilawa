package com.hashem.tilawa.designsystem

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas as AndroidCanvas
import android.graphics.LinearGradient as AndroidLinearGradient
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.Path as AndroidPath
import android.graphics.RadialGradient
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import android.util.LruCache
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.RectangleShape
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.asComposePath
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.PlatformTextStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.core.content.res.ResourcesCompat
import androidx.core.graphics.ColorUtils
import com.hashem.tilawa.R
import java.io.ByteArrayOutputStream
import kotlin.math.min

val ReciterArtworkFont = FontFamily(Font(R.font.tilawa_ruqaa_ink_regular))

private val ObsidianTileColor = Color(0xFF121214)
private val GoldLeafTop = Color(0xFFF0DEAE)
private val GoldLeafInk = Color(0xFFE2C88E)
private val GoldLeafBottom = Color(0xFFC9A45C)

/** Shared obsidian radial glow stage backdrop used by reciter tiles, reciter hero, and Now Playing. */
@Composable
fun ObsidianGlowBackdrop(
    modifier: Modifier = Modifier,
    glowColor: Color = TilawaTheme.stage.stageAccent,
    isHeroStage: Boolean = false,
) {
    val isDark = TilawaTheme.isDark
    val centerAlpha = if (isHeroStage) 0.30f else if (isDark) 0.16f else 0.22f
    Canvas(modifier = modifier) {
        if (isHeroStage) {
            drawRect(
                brush = Brush.verticalGradient(
                    colors = listOf(Color(0xFF121315), Color(0xFF070708)),
                )
            )
            drawRect(
                brush = Brush.radialGradient(
                    colors = listOf(glowColor.copy(alpha = centerAlpha), Color.Transparent),
                    center = Offset(size.width / 2f, size.height * 0.24f),
                    radius = maxOf(size.width, size.height) * 0.68f,
                )
            )
        } else {
            drawRect(color = ObsidianTileColor)
            drawRect(
                brush = Brush.radialGradient(
                    colors = listOf(glowColor.copy(alpha = centerAlpha), glowColor.copy(alpha = 0.03f)),
                    center = Offset(size.width / 2f, size.height / 2f),
                    radius = maxOf(size.width, size.height) * 0.72f,
                )
            )
        }
    }
}

/** Calligraphic reciter artwork in Tilawa Ruqaa Ink with gold-leaf foreground over obsidian glow. */
@Composable
fun ReciterArtworkTile(
    artworkName: String,
    modifier: Modifier = Modifier,
    maxFontSize: TextUnit = 46.sp,
    compact: Boolean = false,
    shape: Shape = RectangleShape,
    overlay: @Composable BoxScope.() -> Unit = {},
) {
    val wraps = !compact && artworkName.length > 12 && artworkName.contains(' ')
    val isArabic = artworkName.firstOrNull()?.code in 0x0600..0x06FF
    val maxSp = if (wraps) (maxFontSize.value * 0.74f).sp else maxFontSize
    val minSp = if (compact) 12.sp else 14.sp
    val accent = TilawaTheme.stage.stageAccent

    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .clip(shape)
            .background(ObsidianTileColor)
            .let { base ->
                if (shape != RectangleShape) {
                    base.border(BorderStroke(0.5.dp, accent.copy(alpha = 0.28f)), shape)
                } else {
                    base
                }
            },
    ) {
        ObsidianGlowBackdrop(
            modifier = Modifier
                .fillMaxSize()
                .clearAndSetSemantics {},
            glowColor = accent,
        )
        BasicText(
            text = artworkName,
            maxLines = if (wraps) 2 else 1,
            autoSize = TextAutoSize.StepBased(
                minFontSize = minSp,
                maxFontSize = maxSp,
                stepSize = 1.sp,
            ),
            color = { GoldLeafInk },
            style = TextStyle(
                fontFamily = ReciterArtworkFont,
                textAlign = TextAlign.Center,
                textDirection = if (isArabic) TextDirection.Rtl else TextDirection.Ltr,
                lineHeight = if (wraps) 1.1.em else TextUnit.Unspecified,
                platformStyle = PlatformTextStyle(includeFontPadding = false),
            ),
            modifier = Modifier
                .padding(horizontal = if (compact) 6.dp else 14.dp, vertical = 8.dp)
                .offset(y = if (compact) (-2).dp else (-4).dp)
                .clearAndSetSemantics {},
        )
        overlay()
    }
}

/**
 * Vector outlines and OS Now Playing artwork rendered from bundled `surah_name_v4.ttf`.
 * Optically centers every surah glyph by its true ink bounds and disables RTL mirroring.
 */
object SurahCalligraphy {
    private const val FONT_SIZE_PX = 100f
    private val lock = Any()
    private var cachedTypeface: Typeface? = null
    private val glyphCache = HashMap<Int, GlyphOutline>()
    private val artworkPngCache = LruCache<String, ByteArray>(32)

    data class GlyphOutline(
        val androidPath: AndroidPath,
        val composePath: androidx.compose.ui.graphics.Path,
        val bounds: RectF,
    )

    private fun typefaceLocked(context: Context): Typeface? {
        cachedTypeface?.let { return it }
        return runCatching {
            ResourcesCompat.getFont(context, R.font.surah_name_v4)
        }.getOrNull()?.also { cachedTypeface = it }
    }

    fun glyphOutline(context: Context, chapterId: Int): GlyphOutline? {
        if (chapterId !in 1..114) return null
        synchronized(lock) {
            glyphCache[chapterId]?.let { return it }
            val typeface = typefaceLocked(context) ?: return null
            val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
                this.typeface = typeface
                textSize = FONT_SIZE_PX
            }
            val text = String(Character.toChars(0xE000 + chapterId))
            val path = AndroidPath().apply {
                fillType = AndroidPath.FillType.WINDING
            }
            paint.getTextPath(text, 0, text.length, 0f, 0f, path)
            val bounds = RectF()
            path.computeBounds(bounds, true)
            if (bounds.isEmpty || bounds.width() <= 0f || bounds.height() <= 0f) return null
            val entry = GlyphOutline(
                androidPath = path,
                composePath = path.asComposePath(),
                bounds = bounds,
            )
            glyphCache[chapterId] = entry
            return entry
        }
    }

    fun renderArtworkPng(
        context: Context,
        chapterId: Int,
        accentArgb: Int,
        sizePx: Int = 512,
    ): ByteArray? {
        if (chapterId !in 1..114) return null
        val key = "$chapterId-$accentArgb-$sizePx"
        artworkPngCache.get(key)?.let { return it }
        val outline = glyphOutline(context, chapterId) ?: return null

        val bitmap = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
        val canvas = AndroidCanvas(bitmap)
        val side = sizePx.toFloat()

        val obsidian = 0xFF121214.toInt()
        val innerColor = ColorUtils.blendARGB(obsidian, accentArgb, 0.16f)
        val outerColor = ColorUtils.blendARGB(obsidian, accentArgb, 0.03f)
        val bgPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            shader = RadialGradient(
                side / 2f,
                side / 2f,
                side * 0.72f,
                intArrayOf(innerColor, outerColor),
                floatArrayOf(0f, 1f),
                Shader.TileMode.CLAMP,
            )
        }
        canvas.drawRect(0f, 0f, side, side, bgPaint)

        val bounds = outline.bounds
        val scale = min((side * 0.80f) / bounds.width(), (side * 0.62f) / bounds.height())
        val matrix = Matrix().apply {
            postTranslate(-bounds.centerX(), -bounds.centerY())
            postScale(scale, scale)
            postTranslate(side / 2f, side / 2f)
        }
        val fitted = AndroidPath(outline.androidPath).apply {
            transform(matrix)
            fillType = AndroidPath.FillType.WINDING
        }
        val fittedBounds = RectF().also { fitted.computeBounds(it, true) }
        val goldPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.FILL
            shader = AndroidLinearGradient(
                fittedBounds.centerX(),
                fittedBounds.top,
                fittedBounds.centerX(),
                fittedBounds.bottom,
                0xFFF0DEAE.toInt(),
                0xFFC9A45C.toInt(),
                Shader.TileMode.CLAMP,
            )
        }
        canvas.drawPath(fitted, goldPaint)

        val stream = ByteArrayOutputStream()
        bitmap.compress(Bitmap.CompressFormat.PNG, 100, stream)
        bitmap.recycle()
        return stream.toByteArray().also { artworkPngCache.put(key, it) }
    }
}

/**
 * Draws the surah calligraphy glyph optically centered in its box without RTL mirroring.
 */
@Composable
fun SurahCalligraphyGlyph(
    chapterId: Int,
    modifier: Modifier = Modifier,
    widthFill: Float = 0.80f,
    heightFill: Float = 0.62f,
    fallbackText: String? = null,
) {
    val context = LocalContext.current
    val outline = remember(chapterId) { SurahCalligraphy.glyphOutline(context, chapterId) }
    if (outline != null) {
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            Canvas(modifier = modifier.clearAndSetSemantics {}) {
                val bounds = outline.bounds
                val scale = min(
                    (size.width * widthFill) / bounds.width(),
                    (size.height * heightFill) / bounds.height(),
                )
                val centerY = size.height / 2f
                withTransform({
                    translate(left = size.width / 2f, top = centerY)
                    scale(scaleX = scale, scaleY = scale, pivot = Offset.Zero)
                    translate(left = -bounds.centerX(), top = -bounds.centerY())
                }) {
                    drawPath(
                        path = outline.composePath,
                        brush = Brush.verticalGradient(
                            colors = listOf(GoldLeafTop, GoldLeafBottom),
                            startY = bounds.top,
                            endY = bounds.bottom,
                        ),
                    )
                }
            }
        }
    } else if (fallbackText != null) {
        Box(contentAlignment = Alignment.Center, modifier = modifier) {
            Text(
                text = fallbackText,
                style = MaterialTheme.typography.headlineMedium,
                fontWeight = FontWeight.Bold,
                color = GoldLeafTop,
                textAlign = TextAlign.Center,
            )
        }
    }
}

/** Calligraphic surah artwork tile matching OS Now Playing thumbnails. */
@Composable
fun SurahArtworkTile(
    chapterId: Int?,
    modifier: Modifier = Modifier,
    size: Dp = 48.dp,
    cornerRadius: Dp = 12.dp,
    /** Applied to the calligraphy alone, so it can hand off to a copy flying elsewhere. */
    glyphModifier: Modifier = Modifier,
) {
    val shape = RoundedCornerShape(cornerRadius)
    val accent = TilawaTheme.stage.stageAccent
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .size(size)
            .clip(shape)
            .background(if (chapterId != null) ObsidianTileColor else MaterialTheme.colorScheme.surfaceContainerHigh)
            .let { base ->
                if (chapterId != null) {
                    base.border(BorderStroke(0.5.dp, accent.copy(alpha = 0.28f)), shape)
                } else {
                    base
                }
            }
            .clearAndSetSemantics {},
    ) {
        if (chapterId != null) {
            ObsidianGlowBackdrop(modifier = Modifier.fillMaxSize(), glowColor = accent)
            SurahCalligraphyGlyph(
                chapterId = chapterId,
                modifier = Modifier.fillMaxSize().then(glyphModifier),
                fallbackText = chapterId.toString(),
            )
        } else {
            Icon(
                imageVector = TilawaIcons.MusicNote,
                contentDescription = null,
                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(size * 0.45f),
            )
        }
    }
}

/** Three accent bars marking the active surah row. */
@Composable
fun PlayingBars(
    modifier: Modifier = Modifier,
    color: Color = MaterialTheme.colorScheme.onPrimary,
) {
    val desc = stringResource(R.string.queue_listening_now)
    Row(
        horizontalArrangement = Arrangement.spacedBy(2.dp),
        verticalAlignment = Alignment.Bottom,
        modifier = modifier
            .height(14.dp)
            .semantics { contentDescription = desc },
    ) {
        listOf(7.dp, 13.dp, 9.dp).forEach { barHeight ->
            Box(
                modifier = Modifier
                    .size(width = 2.5.dp, height = barHeight)
                    .clip(RoundedCornerShape(1.dp))
                    .background(color),
            )
        }
    }
}

@Composable
fun CapabilityTag(
    text: String,
    isAccent: Boolean = true,
    showSyncIcon: Boolean = false,
    modifier: Modifier = Modifier,
) {
    val container = if (isAccent) {
        MaterialTheme.colorScheme.secondaryContainer
    } else {
        MaterialTheme.colorScheme.surfaceContainerHighest
    }
    val content = if (isAccent) {
        MaterialTheme.colorScheme.onSecondaryContainer
    } else {
        MaterialTheme.colorScheme.onSurfaceVariant
    }
    Surface(
        shape = RoundedCornerShape(6.dp),
        color = container,
        contentColor = content,
        modifier = modifier,
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(4.dp),
            modifier = Modifier.padding(horizontal = 7.dp, vertical = 2.dp),
        ) {
            if (showSyncIcon) {
                Icon(
                    imageVector = TilawaIcons.GraphicEq,
                    contentDescription = null,
                    modifier = Modifier.size(12.dp),
                )
            }
            Text(
                text = text,
                style = MaterialTheme.typography.labelSmall,
                fontWeight = FontWeight.SemiBold,
                maxLines = 1,
            )
        }
    }
}

/** Hero ornament tile for Favorites and user collections. */
@Composable
fun OrnamentTile(
    modifier: Modifier = Modifier,
    size: Dp = 96.dp,
    surfaceColor: Color = TilawaTheme.brand.ornamentSurface,
    accentColor: Color = TilawaTheme.brand.ornamentBorder,
    icon: @Composable BoxScope.() -> Unit,
) {
    Surface(
        shape = RoundedCornerShape(20.dp),
        color = surfaceColor,
        border = BorderStroke(1.dp, accentColor.copy(alpha = 0.35f)),
        modifier = modifier
            .size(size)
            .clearAndSetSemantics {},
    ) {
        Box(modifier = Modifier.fillMaxSize()) {
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier.fillMaxSize(),
                content = icon,
            )
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth()
                    .padding(horizontal = 12.dp, vertical = 9.dp),
            ) {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .height(1.dp)
                        .background(accentColor.copy(alpha = 0.4f)),
                )
                Box(
                    modifier = Modifier
                        .size(4.dp)
                        .clip(CircleShape)
                        .background(accentColor.copy(alpha = 0.5f)),
                )
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .height(1.dp)
                        .background(accentColor.copy(alpha = 0.4f)),
                )
            }
        }
    }
}
