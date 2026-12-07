package com.hashem.tilawa

import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ElevatedCard
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.PlatformTextStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import com.hashem.tilawa.api.QuranLibrary
import com.hashem.tilawa.domain.model.Reciter
import kotlinx.coroutines.CancellationException

private val ReciterArtworkFont = FontFamily(Font(R.font.tilawa_ruqaa_ink_regular))
private val TilawaLightColors = lightColorScheme(primary = Color(0xFF1B7A5A))
private val TilawaDarkColors = darkColorScheme(primary = Color(0xFF3FBF8F))

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()

        setContent {
            App()
        }
    }
}

@Composable
private fun TilawaTheme(content: @Composable () -> Unit) {
    val darkTheme = isSystemInDarkTheme()
    val colorScheme = when {
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.S -> {
            val context = LocalContext.current
            if (darkTheme) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
        }
        darkTheme -> TilawaDarkColors
        else -> TilawaLightColors
    }
    MaterialTheme(colorScheme = colorScheme, content = content)
}

@OptIn(ExperimentalMaterial3Api::class)
@Preview(showSystemUi = true)
@Composable
fun App() = TilawaTheme {
    Scaffold(
        topBar = {
            TopAppBar(title = { Text("Tilawa") })
        },
        modifier = Modifier.fillMaxSize()
    ) { innerPadding ->
        var reciters by remember { mutableStateOf<List<Reciter>>(emptyList()) }
        var status by remember { mutableStateOf<String?>("Loading reciters…") }
        val library = remember { QuranLibrary() }

        LaunchedEffect(library) {
            try {
                val result = library.reciters()
                if (result.failure != null) {
                    status = result.failure?.message ?: "Could not load reciters"
                } else {
                    reciters = result.reciters
                    status = null
                }
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (error: Exception) {
                status = "Could not load reciters: ${error.message}"
            }
        }

        if (status != null) {
            Column(
                Modifier
                    .fillMaxSize()
                    .padding(innerPadding)
                    .padding(24.dp),
                verticalArrangement = Arrangement.Center,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                if (status?.startsWith("Loading") == true) CircularProgressIndicator()
                Text(status.orEmpty(), modifier = Modifier.padding(top = 16.dp))
            }
        } else {
            LazyVerticalGrid(
                columns = GridCells.Adaptive(minSize = 160.dp),
                contentPadding = PaddingValues(
                    start = 16.dp,
                    top = innerPadding.calculateTopPadding() + 8.dp,
                    end = 16.dp,
                    bottom = innerPadding.calculateBottomPadding() + 16.dp,
                ),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier.fillMaxSize(),
            ) {
                items(reciters, key = { "${it.provider}:${it.id}" }) { reciter ->
                    ReciterCard(reciter)
                }
            }
        }
    }
}

@Composable
private fun ReciterCard(reciter: Reciter) {
    ElevatedCard(
        shape = RoundedCornerShape(12.dp),
        colors = CardDefaults.elevatedCardColors(containerColor = MaterialTheme.colorScheme.surfaceContainerLow),
    ) {
        Column {
            ReciterTile(
                artworkName = reciter.artworkName,
                modifier = Modifier
                    .fillMaxWidth()
                    .aspectRatio(4f / 3f),
            )
            HorizontalDivider(thickness = 0.5.dp, color = MaterialTheme.colorScheme.outlineVariant)
            Column(
                modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                verticalArrangement = Arrangement.spacedBy(2.dp),
            ) {
                Text(
                    text = reciter.name,
                    style = MaterialTheme.typography.titleSmall.copy(fontWeight = FontWeight.SemiBold),
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
                if (reciter.arabicName.isNotBlank()) {
                    Text(
                        text = reciter.arabicName,
                        style = MaterialTheme.typography.bodySmall.copy(textDirection = TextDirection.Rtl),
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                }
            }
        }
    }
}

@Composable
private fun ReciterTile(artworkName: String, modifier: Modifier = Modifier) {
    val accent = MaterialTheme.colorScheme.primary
    val washAlpha = if (isSystemInDarkTheme()) 0.16f else 0.11f
    val wraps = artworkName.length > 12 && artworkName.contains(' ')
    val isArabic = artworkName.firstOrNull()?.code in 0x0600..0x06FF

    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .background(MaterialTheme.colorScheme.surfaceContainerLow)
            .background(accent.copy(alpha = washAlpha))
            .padding(horizontal = 14.dp, vertical = 10.dp)
            .clearAndSetSemantics {},
    ) {
        BasicText(
            text = artworkName,
            maxLines = if (wraps) 2 else 1,
            autoSize = TextAutoSize.StepBased(
                minFontSize = 14.sp,
                maxFontSize = if (wraps) 34.sp else 46.sp,
                stepSize = 1.sp,
            ),
            color = { accent },
            style = TextStyle(
                fontFamily = ReciterArtworkFont,
                textAlign = TextAlign.Center,
                textDirection = if (isArabic) TextDirection.Rtl else TextDirection.Ltr,
                lineHeight = if (wraps) 1.1.em else TextUnit.Unspecified,
                platformStyle = PlatformTextStyle(includeFontPadding = false),
            ),
            modifier = Modifier.offset(y = (-4).dp),
        )
    }
}
