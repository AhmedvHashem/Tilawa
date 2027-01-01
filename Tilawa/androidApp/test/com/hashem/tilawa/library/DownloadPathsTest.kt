package com.hashem.tilawa.library

import com.google.common.truth.Truth.assertThat
import org.junit.Test

class DownloadPathsTest {
    private val key = TrackKey("mp3quran.net", 123, 2)

    @Test
    fun savedNamesAreIdsAndAHashAndReadBackToTheirSurah() {
        val path = DownloadPaths.relativePath(key, "https://server.example/reciter-name/")!!
        assertThat(path).matches("audio/v1/mp3quran\\.net/123/[0-9a-f]{64}/002\\.mp3")
        assertThat(path).doesNotContain("reciter")
        assertThat(DownloadPaths.key(path)).isEqualTo(key)
        assertThat(DownloadPaths.relativePath(key, "another revision")).isNotEqualTo(path)
        assertThat(DownloadPaths.relativePath(key.copy(provider = "import:1"), "r")).isNull()
        assertThat(DownloadPaths.key("audio/v2/mp3quran.net/123/abc/002.mp3")).isNull()
        assertThat(DownloadPaths.key("../../databases/library.db")).isNull()
    }

    @Test
    fun playbackUrlsKeepStreamsAndMarkSavedCopies() {
        assertThat(DownloadPaths.playbackUrl("https://a.example/001.mp3")).isEqualTo("https://a.example/001.mp3")
        assertThat(DownloadPaths.playbackUrl("audio/v1/p/1/h/001.mp3")).isEqualTo("tilawa-saved:///audio/v1/p/1/h/001.mp3")
        assertThat(DownloadPaths.savedPath("tilawa-saved", "/audio/v1/p/1/h/001.mp3")).isEqualTo("audio/v1/p/1/h/001.mp3")
        assertThat(DownloadPaths.savedPath("https", "/001.mp3")).isNull()
    }

    @Test
    fun onlyAudioHeadersPass() {
        assertThat(DownloadPaths.isAudio("ID3\u0004".toByteArray(), 4)).isTrue()
        assertThat(DownloadPaths.isAudio(byteArrayOf(0xFF.toByte(), 0xFB.toByte(), 0x90.toByte()), 3)).isTrue()
        assertThat(DownloadPaths.isAudio("<!DOCTYPE html>".toByteArray(), 15)).isFalse()
        assertThat(DownloadPaths.isAudio("ID3".toByteArray(), 2)).isFalse()
    }
}
