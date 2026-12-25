package com.hashem.tilawa.components

import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import com.hashem.tilawa.R
import com.hashem.tilawa.designsystem.TilawaIcons
import kotlin.math.abs

internal class SurahReorderState(private val list: LazyListState) {
    private var draggedKey by mutableStateOf<String?>(null)
    private var offset by mutableFloatStateOf(0f)
    val dragging get() = draggedKey != null

    @Composable
    fun dragModifier(key: String): Modifier? {
        if (draggedKey != key) return null
        return Modifier.zIndex(1f)
            .graphicsLayer {
                translationY = offset
                shape = RoundedCornerShape(14.dp)
                clip = true
                shadowElevation = 8.dp.toPx()
            }
            .background(MaterialTheme.colorScheme.surfaceContainerHighest)
    }

    // Resolve each step against the latest stored order, even before the list recomposes.
    @Composable
    fun Handle(key: String, move: (Int) -> Boolean) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier.size(48.dp).pointerInput(key, this@SurahReorderState) {
                try {
                    detectVerticalDragGestures(
                        onDragStart = {
                            draggedKey = key
                            offset = 0f
                        },
                        onDragCancel = { draggedKey = null },
                        onDragEnd = { draggedKey = null },
                    ) { change, amount ->
                        change.consume()
                        val height = list.layoutInfo.visibleItemsInfo.firstOrNull { it.key == key }?.size
                            ?: return@detectVerticalDragGestures
                        offset += amount
                        if (abs(offset) > height * 0.55f) {
                            val step = if (offset > 0) 1 else -1
                            if (move(step)) offset -= step * height else offset = 0f
                        }
                    }
                } finally {
                    if (draggedKey == key) draggedKey = null
                }
            },
        ) {
            Icon(
                imageVector = TilawaIcons.DragHandle,
                contentDescription = stringResource(R.string.queue_reorder),
                tint = if (draggedKey == key) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(20.dp),
            )
        }
    }
}
