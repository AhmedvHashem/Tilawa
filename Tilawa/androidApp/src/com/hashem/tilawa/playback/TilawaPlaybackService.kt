package com.hashem.tilawa.playback

import android.app.PendingIntent
import android.content.Intent
import android.os.Process
import androidx.annotation.OptIn
import androidx.annotation.VisibleForTesting
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.ForwardingSimpleBasePlayer
import androidx.media3.common.Player
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.session.DefaultMediaNotificationProvider
import androidx.media3.session.MediaSession
import androidx.media3.session.MediaSessionService
import com.google.common.util.concurrent.Futures
import com.google.common.util.concurrent.ListenableFuture
import com.hashem.tilawa.MainActivity
import com.hashem.tilawa.R
import com.hashem.tilawa.app.TilawaApplication

/**
 * Application-level Media3 [MediaSessionService] owning [ExoPlayer] and the OS
 * media session, notification controls, audio focus, and noisy-route handling.
 */
@OptIn(UnstableApi::class)
class TilawaPlaybackService : MediaSessionService() {
    private var player: ExoPlayer? = null
    private var forwardingPlayer: TilawaForwardingPlayer? = null
    private var mediaSession: MediaSession? = null

    private val sessionCallback = object : MediaSession.Callback {
        override fun onConnect(
            session: MediaSession,
            controller: MediaSession.ControllerInfo,
        ): MediaSession.ConnectionResult {
            val allowed = controller.packageName == packageName ||
                controller.uid == Process.myUid() ||
                controller.isTrusted ||
                session.isMediaNotificationController(controller) ||
                session.isAutomotiveController(controller) ||
                session.isAutoCompanionController(controller)
            return if (allowed) {
                super.onConnect(session, controller)
            } else {
                MediaSession.ConnectionResult.reject()
            }
        }
    }

    override fun onCreate() {
        super.onCreate()
        val notificationProvider = DefaultMediaNotificationProvider.Builder(this)
            .build()
            .apply {
                setSmallIcon(R.drawable.ic_notification)
            }
        setMediaNotificationProvider(notificationProvider)
        ensureSessionCreated()
        activeInstanceForTest = this
    }

    private fun ensureSessionCreated(): MediaSession {
        mediaSession?.let { return it }
        val dependencies = (application as TilawaApplication).dependencies

        val audioAttributes = AudioAttributes.Builder()
            .setUsage(C.USAGE_MEDIA)
            .setContentType(C.AUDIO_CONTENT_TYPE_SPEECH)
            .build()

        val exoPlayer = ExoPlayer.Builder(this)
            // Saved surahs come out of the downloads cache; everything else streams.
            .setMediaSourceFactory(DefaultMediaSourceFactory(dependencies.downloads.playbackDataSource()))
            .setAudioAttributes(audioAttributes, true)
            .setHandleAudioBecomingNoisy(true)
            .setWakeMode(C.WAKE_MODE_NETWORK)
            .build()

        val wrapper = TilawaForwardingPlayer(
            wrapped = exoPlayer,
            pendingAutoplay = { dependencies.nowPlaying.state.value.run { if (isLoading) pendingAutoplay else null } },
            onPendingAutoplay = dependencies.nowPlaying::setPendingAutoplay,
            isAppController = {
                val caller = mediaSession?.controllerForCurrentRequest
                caller?.uid == Process.myUid() && caller.connectionHints.getBoolean(APP_CONTROLLER)
            },
            onNext = { dependencies.nowPlaying.nextSurah() },
            onPrevious = { dependencies.nowPlaying.previousSurah() },
            hasNext = { dependencies.nowPlaying.state.value.hasNextSurah },
            hasPrevious = { dependencies.nowPlaying.state.value.current != null },
        )

        dependencies.playbackController.setCommandNotifier { wrapper.notifyCommandsChanged() }

        val sessionActivity = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
                putExtra(MainActivity.EXTRA_OPEN_NOW_PLAYING, true)
            },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )

        player = exoPlayer
        forwardingPlayer = wrapper
        val session = MediaSession.Builder(this, wrapper)
            .setCallback(sessionCallback)
            .setSessionActivity(sessionActivity)
            .build()
        mediaSession = session
        return session
    }

    override fun onGetSession(controllerInfo: MediaSession.ControllerInfo): MediaSession = ensureSessionCreated()

    override fun onTaskRemoved(rootIntent: Intent?) {
        val dependencies = (application as TilawaApplication).dependencies
        dependencies.nowPlaying.saveSessionAndFlush()
        val currentPlayer = player
        if (currentPlayer == null ||
            !currentPlayer.playWhenReady ||
            currentPlayer.mediaItemCount == 0 ||
            currentPlayer.playbackState == Player.STATE_ENDED
        ) {
            dependencies.playbackController.release()
            stopSelf()
        }
    }

    override fun onDestroy() {
        if (activeInstanceForTest === this) {
            activeInstanceForTest = null
        }
        val dependencies = (application as TilawaApplication).dependencies
        dependencies.nowPlaying.saveSessionAndFlush()
        dependencies.playbackController.setCommandNotifier(null)
        mediaSession?.release()
        mediaSession = null
        forwardingPlayer = null
        player?.release()
        player = null
        super.onDestroy()
    }

    @VisibleForTesting
    internal fun simulateTeardownForTest() {
        mediaSession?.release()
        mediaSession = null
        forwardingPlayer = null
        player?.release()
        player = null
        stopSelf()
    }

    companion object {
        internal const val APP_CONTROLLER = "com.hashem.tilawa.APP_CONTROLLER"

        @VisibleForTesting
        @Volatile
        internal var activeInstanceForTest: TilawaPlaybackService? = null
    }
}

/**
 * Exposes Next/Previous surah transport commands via [ForwardingSimpleBasePlayer] so
 * [MediaSession] and external controllers keep accurate available commands across
 * prepare/state updates while routing transport actions through [NowPlaying].
 */
@OptIn(UnstableApi::class)
internal class TilawaForwardingPlayer(
    wrapped: Player,
    private val pendingAutoplay: () -> Boolean?,
    private val onPendingAutoplay: (Boolean) -> Unit,
    private val isAppController: () -> Boolean,
    private val onNext: () -> Unit,
    private val onPrevious: () -> Unit,
    private val hasNext: () -> Boolean,
    private val hasPrevious: () -> Boolean,
) : ForwardingSimpleBasePlayer(wrapped) {

    fun notifyCommandsChanged() {
        invalidateState()
    }

    override fun getState(): State {
        val base = super.getState()
        val commands = base.availableCommands.buildUpon().apply {
            if (hasNext()) {
                add(COMMAND_SEEK_TO_NEXT)
                add(COMMAND_SEEK_TO_NEXT_MEDIA_ITEM)
            } else {
                remove(COMMAND_SEEK_TO_NEXT)
                remove(COMMAND_SEEK_TO_NEXT_MEDIA_ITEM)
            }
            if (hasPrevious()) {
                add(COMMAND_SEEK_TO_PREVIOUS)
                add(COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM)
            } else {
                remove(COMMAND_SEEK_TO_PREVIOUS)
                remove(COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM)
            }
        }.build()
        val state = base.buildUpon().setAvailableCommands(commands)
        // Report the requested transport state without making the retained item play.
        val autoplay = pendingAutoplay()
        if (autoplay != null && !base.timeline.isEmpty && base.playerError == null) {
            state.setPlaybackState(STATE_BUFFERING)
                .setPlayWhenReady(autoplay, PLAY_WHEN_READY_CHANGE_REASON_USER_REQUEST)
        }
        return state.build()
    }

    override fun handleSetPlayWhenReady(playWhenReady: Boolean): ListenableFuture<*> {
        // The app's own transition pause can arrive asynchronously after open().
        if (pendingAutoplay() == null || isAppController()) {
            return super.handleSetPlayWhenReady(playWhenReady)
        }
        onPendingAutoplay(playWhenReady)
        return Futures.immediateVoidFuture()
    }

    override fun handleSeek(
        mediaItemIndex: Int,
        positionMs: Long,
        seekCommand: Int,
    ): ListenableFuture<*> = when (seekCommand) {
        COMMAND_SEEK_TO_NEXT, COMMAND_SEEK_TO_NEXT_MEDIA_ITEM -> {
            onNext()
            Futures.immediateVoidFuture()
        }
        COMMAND_SEEK_TO_PREVIOUS, COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM -> {
            onPrevious()
            Futures.immediateVoidFuture()
        }
        else -> super.handleSeek(mediaItemIndex, positionMs, seekCommand)
    }
}
