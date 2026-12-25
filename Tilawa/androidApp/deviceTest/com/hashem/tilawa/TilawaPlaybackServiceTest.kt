package com.hashem.tilawa

import android.content.ComponentName
import androidx.annotation.OptIn
import androidx.core.content.ContextCompat
import androidx.media3.common.MediaItem
import androidx.media3.common.Player
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.google.common.truth.Truth.assertThat
import com.google.common.util.concurrent.ListenableFuture
import com.hashem.tilawa.app.TilawaApplication
import com.hashem.tilawa.playback.PlaybackMetadata
import com.hashem.tilawa.playback.PlaybackState
import com.hashem.tilawa.playback.TilawaForwardingPlayer
import com.hashem.tilawa.playback.TilawaPlaybackService
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import org.junit.After
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File
import java.io.FileOutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

@RunWith(AndroidJUnit4::class)
class TilawaPlaybackServiceTest {

    private var externalControllerFuture: ListenableFuture<MediaController>? = null
    private var externalController: MediaController? = null
    private var silenceFile: File? = null

    @After
    fun tearDown() {
        val app = ApplicationProvider.getApplicationContext<TilawaApplication>()
        InstrumentationRegistry.getInstrumentation().runOnMainSync {
            app.dependencies.playbackController.clear()
            externalController?.release()
            externalController = null
            externalControllerFuture?.let { MediaController.releaseFuture(it) }
            externalControllerFuture = null
        }
        silenceFile?.delete()
    }

    @Test
    fun mediaSessionServicePlaysPausesResumesSeeksAndEndsViaMediaController() = runBlocking {
        val app = ApplicationProvider.getApplicationContext<TilawaApplication>()
        val controller = app.dependencies.playbackController
        val wavFile = createSilentWav(File(app.cacheDir, "service_lifecycle_test.wav"), seconds = 6)
        silenceFile = wavFile

        val sessionToken = SessionToken(app, ComponentName(app, TilawaPlaybackService::class.java))
        val connected = CompletableDeferred<MediaController>()
        withContext(Dispatchers.Main) {
            val future = MediaController.Builder(app, sessionToken).buildAsync()
            externalControllerFuture = future
            future.addListener(
                {
                    connected.complete(future.get())
                },
                ContextCompat.getMainExecutor(app),
            )
        }
        val mediaController = withTimeout(10_000L) { connected.await() }
        externalController = mediaController

        controller.load(
            url = wavFile.toURI().toString(),
            metadata = PlaybackMetadata(
                chapterId = 1,
                title = "Al-Fatihah",
                artist = "Test Reciter",
                album = "Ḥafṣ ʿan ʿĀṣim · Murattal",
            ),
            startAtMs = 0L,
            autoplay = true,
        )

        // Wait for real ExoPlayer inside TilawaPlaybackService to report Playing
        waitUntil(10_000L) {
            controller.state.value is PlaybackState.Playing &&
                controller.clock.value.durationMs >= 5_000L
        }

        val snapshotTitle = withContext(Dispatchers.Main) {
            assertThat(mediaController.isPlaying).isTrue()
            mediaController.mediaMetadata.title?.toString()
        }
        assertThat(snapshotTitle).isEqualTo("Al-Fatihah")

        // External system pause -> controller observes real Paused state
        withContext(Dispatchers.Main) { mediaController.pause() }
        waitUntil(5_000L) { controller.state.value is PlaybackState.Paused }

        // External system play -> controller observes real Playing state
        withContext(Dispatchers.Main) { mediaController.play() }
        waitUntil(5_000L) { controller.state.value is PlaybackState.Playing }

        // Seek near end and observe natural completion
        val duration = controller.clock.value.durationMs
        controller.seekTo((duration - 350L).coerceAtLeast(0L))
        waitUntil(5_000L) { controller.state.value is PlaybackState.Ended }
        withContext(Dispatchers.Main) {
            assertThat(mediaController.playbackState).isEqualTo(Player.STATE_ENDED)
        }
    }

    @Test
    fun controllerReconnectsAndPlaysAfterServiceTeardownDisconnect() = runBlocking {
        val app = ApplicationProvider.getApplicationContext<TilawaApplication>()
        val controller = app.dependencies.playbackController
        val wavFile = createSilentWav(File(app.cacheDir, "service_disconnect_test.wav"), seconds = 6)
        silenceFile = wavFile

        controller.load(
            url = wavFile.toURI().toString(),
            metadata = PlaybackMetadata(
                chapterId = 1,
                title = "Al-Fatihah",
                artist = "Test Reciter",
                album = "Ḥafṣ ʿan ʿĀṣim · Murattal",
            ),
            startAtMs = 0L,
            autoplay = true,
        )

        waitUntil(10_000L) {
            controller.state.value is PlaybackState.Playing && controller.isConnectedForTest
        }

        // Pause and tear down the live MediaSessionService while PlaybackController stays alive
        controller.pause()
        waitUntil(5_000L) { controller.state.value is PlaybackState.Paused }

        withContext(Dispatchers.Main) {
            TilawaPlaybackService.activeInstanceForTest?.simulateTeardownForTest()
        }
        waitUntil(5_000L) { !controller.isConnectedForTest }

        // Calling play() on the same PlaybackController must reconnect to a fresh service and play
        controller.play()
        waitUntil(10_000L) {
            controller.state.value is PlaybackState.Playing && controller.isConnectedForTest
        }
    }

    @OptIn(UnstableApi::class)
    @Test
    fun forwardingPlayerExposesDynamicQueueCommandsAndRoutesNextPrevious() = runBlocking {
        val app = ApplicationProvider.getApplicationContext<TilawaApplication>()
        var nextCalls = 0
        var prevCalls = 0
        var nextAvailable = false
        var prevAvailable = false
        val notifiedCommands = mutableListOf<Player.Commands>()

        withContext(Dispatchers.Main) {
            val exo = ExoPlayer.Builder(app).build()
            try {
                val forwarding = TilawaForwardingPlayer(
                    wrapped = exo,
                    pendingAutoplay = { null },
                    onPendingAutoplay = { error("No pending load") },
                    isAppController = { false },
                    onNext = { nextCalls += 1 },
                    onPrevious = { prevCalls += 1 },
                    hasNext = { nextAvailable },
                    hasPrevious = { prevAvailable },
                )
                val listener = object : Player.Listener {
                    override fun onAvailableCommandsChanged(availableCommands: Player.Commands) {
                        notifiedCommands += availableCommands
                    }
                }
                forwarding.addListener(listener)

                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_NEXT)).isFalse()
                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_PREVIOUS)).isFalse()

                nextAvailable = true
                prevAvailable = true
                forwarding.notifyCommandsChanged()

                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_NEXT)).isTrue()
                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_NEXT_MEDIA_ITEM)).isTrue()
                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_PREVIOUS)).isTrue()
                assertThat(forwarding.isCommandAvailable(Player.COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM)).isTrue()
                assertThat(notifiedCommands).isNotEmpty()
                assertThat(notifiedCommands.last().contains(Player.COMMAND_SEEK_TO_NEXT)).isTrue()
                assertThat(notifiedCommands.last().contains(Player.COMMAND_SEEK_TO_PREVIOUS)).isTrue()

                forwarding.seekToNext()
                forwarding.seekToNextMediaItem()
                forwarding.seekToPrevious()
                forwarding.seekToPreviousMediaItem()
                assertThat(nextCalls).isEqualTo(2)
                assertThat(prevCalls).isEqualTo(2)

                forwarding.removeListener(listener)
            } finally {
                exo.release()
            }
        }
    }

    @OptIn(UnstableApi::class)
    @Test
    fun transportCommandsDuringResolutionLeaveRetainedItemPaused() = runBlocking {
        val app = ApplicationProvider.getApplicationContext<TilawaApplication>()
        withContext(Dispatchers.Main) {
            val exo = ExoPlayer.Builder(app).build()
            try {
                exo.setMediaItem(MediaItem.fromUri("https://example.invalid/old.mp3"))
                exo.playWhenReady = true
                var pending: Boolean? = true
                var internalCommand = true
                val forwarding = TilawaForwardingPlayer(
                    wrapped = exo,
                    pendingAutoplay = { pending },
                    onPendingAutoplay = { pending = it },
                    isAppController = { internalCommand },
                    onNext = {},
                    onPrevious = {},
                    hasNext = { false },
                    hasPrevious = { false },
                )
                forwarding.pause()
                assertThat(exo.playWhenReady).isFalse()
                assertThat(pending).isTrue()
                assertThat(forwarding.playbackState).isEqualTo(Player.STATE_BUFFERING)
                assertThat(forwarding.playWhenReady).isTrue()

                internalCommand = false
                forwarding.pause()
                assertThat(pending).isFalse()
                forwarding.play()
                assertThat(pending).isTrue()
                assertThat(exo.playWhenReady).isFalse()
                forwarding.pause()
                assertThat(forwarding.playWhenReady).isFalse()
                assertThat(pending).isFalse()

                pending = null
                forwarding.notifyCommandsChanged()
                forwarding.play()
                assertThat(exo.playWhenReady).isTrue()
            } finally {
                exo.release()
            }
        }
    }

    private suspend fun waitUntil(timeoutMs: Long, predicate: () -> Boolean) {
        withTimeout(timeoutMs) {
            while (!predicate()) {
                kotlinx.coroutines.delay(50L)
            }
        }
    }

    private fun createSilentWav(target: File, seconds: Int): File {
        val sampleRate = 8000
        val numSamples = sampleRate * seconds
        val dataSize = numSamples * 2
        val header = ByteBuffer.allocate(44).order(ByteOrder.LITTLE_ENDIAN).apply {
            put("RIFF".toByteArray(Charsets.US_ASCII))
            putInt(36 + dataSize)
            put("WAVE".toByteArray(Charsets.US_ASCII))
            put("fmt ".toByteArray(Charsets.US_ASCII))
            putInt(16) // PCM chunk size
            putShort(1) // PCM format
            putShort(1) // Mono
            putInt(sampleRate)
            putInt(sampleRate * 2) // Byte rate
            putShort(2) // Block align
            putShort(16) // Bits per sample
            put("data".toByteArray(Charsets.US_ASCII))
            putInt(dataSize)
        }.array()

        FileOutputStream(target).use { out ->
            out.write(header)
            out.write(ByteArray(dataSize))
        }
        return target
    }
}
