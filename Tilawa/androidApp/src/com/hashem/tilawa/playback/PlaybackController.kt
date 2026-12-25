package com.hashem.tilawa.playback

import android.content.ComponentName
import android.content.Context
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import androidx.annotation.VisibleForTesting
import androidx.core.content.ContextCompat
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import com.google.common.util.concurrent.ListenableFuture
import com.hashem.tilawa.R
import com.hashem.tilawa.platform.Diagnostics
import com.hashem.tilawa.platform.FirstAudioTimer
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/**
 * Connects the UI and [NowPlaying] to [TilawaPlaybackService] via Media3 [MediaController].
 * Never constructs [ExoPlayer] directly; observed Media3 player state is the sole playback truth.
 */
class PlaybackController(
    private val context: Context,
    private val scope: CoroutineScope,
    private val firstAudioTimerFactory: () -> FirstAudioTimer = ::FirstAudioTimer,
) : PlaybackEngine {

    private data class PendingLoad(
        val url: String,
        val metadata: PlaybackMetadata?,
        val startAtMs: Long,
        val autoplay: Boolean,
    )

    private val mainHandler = Handler(Looper.getMainLooper())
    private val _state = MutableStateFlow<PlaybackState>(PlaybackState.Idle)
    override val state: StateFlow<PlaybackState> = _state.asStateFlow()

    private val _clock = MutableStateFlow(PlaybackClockState())
    override val clock: StateFlow<PlaybackClockState> = _clock.asStateFlow()

    override var onFinish: (() -> Unit)? = null

    private var controllerFuture: ListenableFuture<MediaController>? = null
    private var controller: MediaController? = null
    private var pendingLoad: PendingLoad? = null
    private var lastLoad: PendingLoad? = null
    private var pendingPlayAfterConnect = false
    private var commandNotifier: (() -> Unit)? = null
    private var firstAudioTimer: FirstAudioTimer? = null
    private var awaitingFirstAudio = false
    private var clockPollingJob: Job? = null
    private var itemGeneration = 0L
    private var finishedGeneration = -1L

    @VisibleForTesting
    internal val isConnectedForTest: Boolean
        get() = controller?.isConnected == true

    private val controllerListener = object : MediaController.Listener {
        override fun onDisconnected(controller: MediaController) {
            runOnMain {
                handleDisconnected(controller)
            }
        }
    }

    private val listener = object : Player.Listener {
        override fun onPlaybackStateChanged(playbackState: Int) {
            refreshFromPlayer()
        }

        override fun onIsPlayingChanged(isPlaying: Boolean) {
            refreshFromPlayer()
        }

        override fun onPlayWhenReadyChanged(playWhenReady: Boolean, reason: Int) {
            refreshFromPlayer()
        }

        override fun onPlaybackSuppressionReasonChanged(playbackSuppressionReason: Int) {
            refreshFromPlayer()
        }

        override fun onPlayerError(error: PlaybackException) {
            Diagnostics.logPlaybackFailure(error.errorCodeName)
            firstAudioTimer = null
            stopClockPolling()
            _state.value = PlaybackState.Failed(
                message = failureMessage(error),
                errorCode = error.errorCodeName,
            )
        }

        override fun onPositionDiscontinuity(
            oldPosition: Player.PositionInfo,
            newPosition: Player.PositionInfo,
            reason: Int,
        ) {
            updateClockFromPlayer()
        }
    }

    fun setCommandNotifier(notifier: (() -> Unit)?) {
        runOnMain {
            commandNotifier = notifier
            notifier?.invoke()
        }
    }

    @VisibleForTesting
    internal fun attachControllerForTest(testController: MediaController) {
        controller = testController
        testController.addListener(listener)
    }

    fun release() {
        runOnMain {
            stopClockPolling()
            firstAudioTimer = null
            awaitingFirstAudio = false
            controller?.removeListener(listener)
            controller = null
            controllerFuture?.let { MediaController.releaseFuture(it) }
            controllerFuture = null
            if (_state.value.isActive || _state.value is PlaybackState.Preparing) {
                _state.value = if (lastLoad != null) PlaybackState.Paused else PlaybackState.Idle
            }
        }
    }

    override fun load(
        url: String?,
        metadata: PlaybackMetadata?,
        startAtMs: Long,
        autoplay: Boolean,
    ) {
        runOnMain {
            itemGeneration += 1
            finishedGeneration = -1L
            firstAudioTimer = null
            stopClockPolling()
            _clock.value = PlaybackClockState(
                elapsedMs = startAtMs.coerceAtLeast(0L),
                durationMs = 0L,
                ayah = null,
            )

            if (url.isNullOrBlank()) {
                awaitingFirstAudio = false
                pendingLoad = null
                lastLoad = null
                pendingPlayAfterConnect = false
                activeControllerOrCleanup()?.let {
                    it.stop()
                    it.clearMediaItems()
                }
                _state.value = PlaybackState.Idle
                commandNotifier?.invoke()
                return@runOnMain
            }

            awaitingFirstAudio = true
            val request = PendingLoad(
                url = url,
                metadata = metadata,
                startAtMs = startAtMs.coerceAtLeast(0L),
                autoplay = autoplay,
            )
            lastLoad = request
            val activeController = activeControllerOrCleanup()
            if (activeController == null) {
                pendingLoad = request
                pendingPlayAfterConnect = false
                _state.value = PlaybackState.Preparing
                ensureConnected()
                return@runOnMain
            }

            applyLoad(activeController, request)
        }
    }

    override fun updateMetadata(metadata: PlaybackMetadata) {
        runOnMain {
            pendingLoad = pendingLoad?.copy(metadata = metadata)
            lastLoad = lastLoad?.copy(metadata = metadata)
            val activeController = activeControllerOrCleanup()
            if (activeController == null) {
                if (pendingLoad != null) {
                    ensureConnected()
                }
                return@runOnMain
            }
            if (activeController.mediaItemCount == 0) return@runOnMain
            val currentItem = activeController.currentMediaItem ?: return@runOnMain
            val index = activeController.currentMediaItemIndex
            if (index !in 0 until activeController.mediaItemCount) return@runOnMain
            if (!activeController.isCommandAvailable(Player.COMMAND_CHANGE_MEDIA_ITEMS)) return@runOnMain
            val updatedItem = currentItem.buildUpon()
                .setMediaMetadata(buildMediaMetadata(metadata))
                .build()
            activeController.replaceMediaItem(index, updatedItem)
        }
    }

    override fun play() {
        runOnMain {
            val activeController = activeControllerOrCleanup()
            if (activeController == null) {
                val baseLoad = pendingLoad ?: lastLoad?.copy(
                    startAtMs = _clock.value.elapsedMs.coerceAtLeast(0L),
                )
                pendingLoad = baseLoad?.copy(autoplay = true)
                pendingPlayAfterConnect = true
                if (pendingLoad != null) {
                    _state.value = PlaybackState.Preparing
                }
                ensureConnected()
                return@runOnMain
            }
            if (activeController.mediaItemCount == 0) {
                val reload = lastLoad?.copy(
                    startAtMs = _clock.value.elapsedMs.coerceAtLeast(0L),
                    autoplay = true,
                ) ?: return@runOnMain
                applyLoad(activeController, reload)
                return@runOnMain
            }
            if (activeController.playerError != null) {
                activeController.prepare()
            }
            if (activeController.playbackState == Player.STATE_ENDED) {
                finishedGeneration = -1L
                activeController.seekTo(0L)
            }
            if (awaitingFirstAudio) {
                firstAudioTimer = firstAudioTimerFactory()
                awaitingFirstAudio = false
            }
            activeController.play()
        }
    }

    override fun pause() {
        runOnMain {
            pendingLoad = pendingLoad?.copy(autoplay = false)
            lastLoad = lastLoad?.copy(autoplay = false)
            pendingPlayAfterConnect = false
            firstAudioTimer = null
            val activeController = activeControllerOrCleanup()
            if (activeController == null) {
                if (_state.value.isActive || _state.value is PlaybackState.Preparing) {
                    _state.value = PlaybackState.Paused
                }
                if (pendingLoad != null) {
                    ensureConnected()
                }
                return@runOnMain
            }
            activeController.pause()
        }
    }

    override fun toggle() {
        if (_state.value.isActive) pause() else play()
    }

    override fun seekTo(positionMs: Long) {
        runOnMain {
            val target = positionMs.coerceAtLeast(0L)
            val activeController = activeControllerOrCleanup()
            if (activeController == null) {
                pendingLoad = (pendingLoad ?: lastLoad)?.copy(startAtMs = target)
                lastLoad = lastLoad?.copy(startAtMs = target)
                _clock.value = _clock.value.copy(elapsedMs = target)
                if (pendingLoad != null) {
                    ensureConnected()
                }
                return@runOnMain
            }
            val duration = activeController.duration.takeIf { it > 0L } ?: _clock.value.durationMs
            val clamped = if (duration > 0L) target.coerceIn(0L, duration) else target
            if (finishedGeneration == itemGeneration && (duration <= 0L || clamped < duration)) {
                finishedGeneration = -1L
            }
            lastLoad = lastLoad?.copy(startAtMs = clamped)
            activeController.seekTo(clamped)
            _clock.value = _clock.value.copy(elapsedMs = clamped)
        }
    }

    override fun restart() {
        seekTo(0L)
    }

    override fun clear() {
        load(url = null, metadata = null, startAtMs = 0L, autoplay = false)
    }

    override fun updateAyah(ayah: Int?) {
        val current = _clock.value
        if (current.ayah != ayah) {
            _clock.value = current.copy(ayah = ayah)
        }
    }

    override fun notifyQueueCommandsChanged() {
        runOnMain {
            commandNotifier?.invoke()
        }
    }

    private fun activeControllerOrCleanup(): MediaController? {
        val existing = controller ?: return null
        if (existing.isConnected) return existing
        handleDisconnected(existing)
        return null
    }

    private fun handleDisconnected(disconnected: MediaController) {
        if (controller !== disconnected) return
        stopClockPolling()
        firstAudioTimer = null
        disconnected.removeListener(listener)
        controller = null
        controllerFuture?.let { MediaController.releaseFuture(it) }
        controllerFuture = null
        if (_state.value.isActive || _state.value is PlaybackState.Preparing) {
            _state.value = if (lastLoad != null) PlaybackState.Paused else PlaybackState.Idle
        }
    }

    private fun ensureConnected() {
        if (activeControllerOrCleanup() != null || controllerFuture != null) return
        val sessionToken = SessionToken(
            context,
            ComponentName(context, TilawaPlaybackService::class.java),
        )
        val future = MediaController.Builder(context, sessionToken)
            .setConnectionHints(Bundle().apply { putBoolean(TilawaPlaybackService.APP_CONTROLLER, true) })
            .setListener(controllerListener)
            .buildAsync()
        controllerFuture = future
        future.addListener(
            {
                if (controllerFuture !== future) {
                    try {
                        future.get().release()
                    } catch (_: Throwable) {
                    }
                    return@addListener
                }
                val connected = runCatching { future.get() }.getOrNull()
                if (connected == null || !connected.isConnected) {
                    controllerFuture = null
                    Diagnostics.logError("MediaController.connect", "ConnectFailed")
                    _state.value = PlaybackState.Failed(context.getString(R.string.error_playback_start))
                    return@addListener
                }
                controller = connected
                connected.addListener(listener)
                commandNotifier?.invoke()

                val queuedLoad = pendingLoad
                pendingLoad = null
                if (queuedLoad != null) {
                    pendingPlayAfterConnect = false
                    applyLoad(connected, queuedLoad)
                } else if (pendingPlayAfterConnect) {
                    pendingPlayAfterConnect = false
                    play()
                } else {
                    refreshFromPlayer()
                }
            },
            ContextCompat.getMainExecutor(context),
        )
    }

    private fun applyLoad(activeController: MediaController, request: PendingLoad) {
        _state.value = PlaybackState.Preparing
        val mediaItem = MediaItem.Builder()
            .setUri(request.url)
            .setMediaMetadata(buildMediaMetadata(request.metadata))
            .build()

        if (request.autoplay && awaitingFirstAudio) {
            firstAudioTimer = firstAudioTimerFactory()
            awaitingFirstAudio = false
        }
        activeController.setMediaItem(mediaItem, request.startAtMs)
        activeController.playWhenReady = request.autoplay
        activeController.prepare()
        commandNotifier?.invoke()
        refreshFromPlayer()
    }

    private fun buildMediaMetadata(metadata: PlaybackMetadata?): MediaMetadata {
        val builder = MediaMetadata.Builder()
        metadata?.let { meta ->
            builder
                .setTitle(meta.title)
                .setArtist(meta.artist)
                .setAlbumTitle(meta.album)
            meta.artworkPng?.let { bytes ->
                builder.setArtworkData(bytes, MediaMetadata.PICTURE_TYPE_FRONT_COVER)
            }
        }
        return builder.build()
    }

    private fun refreshFromPlayer() {
        val activeController = activeControllerOrCleanup() ?: return
        updateClockFromPlayer()

        val error = activeController.playerError
        if (error != null) {
            stopClockPolling()
            _state.value = PlaybackState.Failed(
                message = failureMessage(error),
                errorCode = error.errorCodeName,
            )
            return
        }

        if (activeController.mediaItemCount == 0 || activeController.playbackState == Player.STATE_IDLE) {
            stopClockPolling()
            if (_state.value !is PlaybackState.Failed) {
                _state.value = PlaybackState.Idle
            }
            return
        }

        val nextState = when {
            activeController.playbackState == Player.STATE_ENDED -> PlaybackState.Ended
            activeController.isPlaying -> PlaybackState.Playing
            activeController.playbackSuppressionReason != Player.PLAYBACK_SUPPRESSION_REASON_NONE ->
                PlaybackState.Paused
            activeController.playbackState == Player.STATE_BUFFERING && activeController.playWhenReady ->
                PlaybackState.Buffering
            activeController.playbackState == Player.STATE_BUFFERING ->
                PlaybackState.Preparing
            else -> PlaybackState.Paused
        }

        _state.value = nextState
        if (nextState is PlaybackState.Playing) {
            if (finishedGeneration == itemGeneration) {
                finishedGeneration = -1L
            }
            awaitingFirstAudio = false
            firstAudioTimer?.end()
            firstAudioTimer = null
            startClockPolling()
        } else {
            stopClockPolling()
        }

        if (nextState is PlaybackState.Ended && finishedGeneration != itemGeneration) {
            finishedGeneration = itemGeneration
            onFinish?.invoke()
        }
    }

    private fun updateClockFromPlayer() {
        val activeController = activeControllerOrCleanup() ?: return
        val rawPos = activeController.currentPosition.coerceAtLeast(0L)
        val rawDur = activeController.duration.takeIf { it > 0L } ?: 0L
        val elapsed = if (rawDur > 0L) rawPos.coerceAtMost(rawDur) else rawPos
        val current = _clock.value
        if (current.elapsedMs != elapsed || current.durationMs != rawDur) {
            _clock.value = current.copy(elapsedMs = elapsed, durationMs = rawDur)
        }
    }

    private fun startClockPolling() {
        if (clockPollingJob?.isActive == true) return
        clockPollingJob = scope.launch {
            while (isActive) {
                updateClockFromPlayer()
                delay(200L)
            }
        }
    }

    private fun stopClockPolling() {
        clockPollingJob?.cancel()
        clockPollingJob = null
    }

    private fun failureMessage(error: PlaybackException): String = when (error.errorCode) {
        PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_FAILED,
        PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_TIMEOUT,
        PlaybackException.ERROR_CODE_IO_UNSPECIFIED,
        -> context.getString(R.string.player_failed_banner)
        else -> context.getString(R.string.error_playback_start)
    }

    private fun runOnMain(block: () -> Unit) {
        if (Looper.myLooper() == Looper.getMainLooper()) {
            block()
        } else {
            mainHandler.post(block)
        }
    }
}
