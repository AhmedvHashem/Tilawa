package com.hashem.tilawa.playback

import kotlinx.coroutines.flow.StateFlow

sealed interface PlaybackState {
    data object Idle : PlaybackState
    data object Preparing : PlaybackState
    data object Buffering : PlaybackState
    data object Playing : PlaybackState
    data object Paused : PlaybackState
    data object Ended : PlaybackState
    data class Failed(val message: String, val errorCode: String? = null) : PlaybackState

    val isPlaying: Boolean get() = this is Playing
    val isActive: Boolean get() = this is Playing || this is Buffering
    val isLoadingIndicator: Boolean get() = this is Preparing || this is Buffering
}

data class PlaybackMetadata(
    val chapterId: Int,
    val title: String,
    val artist: String,
    val album: String,
    val artworkPng: ByteArray? = null,
) {
    override fun equals(other: Any?): Boolean {
        if (this === other) return true
        if (other !is PlaybackMetadata) return false
        return chapterId == other.chapterId &&
            title == other.title &&
            artist == other.artist &&
            album == other.album &&
            artworkPng.contentEquals(other.artworkPng)
    }

    override fun hashCode(): Int {
        var result = chapterId
        result = 31 * result + title.hashCode()
        result = 31 * result + artist.hashCode()
        result = 31 * result + album.hashCode()
        result = 31 * result + (artworkPng?.contentHashCode() ?: 0)
        return result
    }
}

data class PlaybackClockState(
    val elapsedMs: Long = 0L,
    val durationMs: Long = 0L,
    val ayah: Int? = null,
    /** The āyah whose recitation started last, for the reader. It lasts through the silence after an āyah. */
    val recited: Int? = null,
)

/**
 * Abstraction over the native audio engine / Media3 controller so [NowPlaying]
 * can be unit-tested without an Android Looper or bound service.
 */
interface PlaybackEngine {
    val state: StateFlow<PlaybackState>
    val clock: StateFlow<PlaybackClockState>
    var onFinish: (() -> Unit)?

    fun load(url: String?, metadata: PlaybackMetadata?, startAtMs: Long = 0L, autoplay: Boolean = false)
    fun updateMetadata(metadata: PlaybackMetadata)
    fun play()
    fun pause()
    fun toggle()
    fun seekTo(positionMs: Long)
    fun restart()
    fun clear()
    fun updateAyah(ayah: Int?)
    fun notifyQueueCommandsChanged()
}
