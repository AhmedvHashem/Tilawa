package com.hashem.tilawa.data.remote

import io.ktor.client.HttpClient
import io.ktor.client.HttpClientConfig
import io.ktor.client.plugins.HttpTimeout
import io.ktor.client.plugins.contentnegotiation.ContentNegotiation
import io.ktor.client.request.get
import io.ktor.client.statement.bodyAsBytes
import io.ktor.http.isSuccess
import io.ktor.serialization.kotlinx.json.json
import com.hashem.tilawa.data.local.Document
import kotlin.coroutines.cancellation.CancellationException
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/**
 * Transport for mp3quran.net API v3. Speaks DTOs only — no domain types here.
 */
internal class Mp3QuranApi(
    private val http: HttpClient,
    /** Where the last good catalog responses are kept, by name. Null keeps none. */
    private val saved: ((String) -> Document)? = null,
) {

    suspend fun reciters(language: String = "eng"): List<Mp3QuranReciterDto> =
        get<Mp3QuranRecitersDto>("reciters", "language" to language, keptAs = "reciters-$language").reciters

    suspend fun riwayat(language: String = "eng"): List<Mp3QuranRiwayahDto> =
        get<Mp3QuranRiwayatDto>("riwayat", "language" to language, keptAs = "riwayat-$language").riwayat

    suspend fun timedReads(): List<Mp3QuranTimedReadDto> =
        get("ayat_timing/reads", keptAs = "timed-reads")

    suspend fun timing(surahId: Int, readId: Int): List<Mp3QuranAyahTimingDto> =
        get("ayat_timing", "surah" to surahId.toString(), "read" to readId.toString())

    /**
     * A response named by [keptAs] is kept once it parses and stands in when a later request fails,
     * so the catalog opens without a connection and downloaded surahs stay reachable.
     */
    private suspend inline fun <reified T> get(
        path: String,
        vararg parameters: Pair<String, String>,
        keptAs: String? = null,
    ): T {
        val kept = keptAs?.let { name -> saved?.invoke(name) }
        return try {
            val response = http.get("$BASE/$path") {
                parameters.forEach { (name, value) -> url.parameters.append(name, value) }
            }
            check(response.status.isSuccess()) { "MP3Quran returned HTTP ${response.status.value}" }
            // Not bodyAsText: on Windows and Linux it never returns when a character lands across two buffers.
            val text = response.bodyAsBytes().decodeToString()
            // The catalog rarely changes, and most launches would only write the same copy again.
            JSON.decodeFromString<T>(text).also { if (kept?.read() != text) kept?.write(text) }
        } catch (cancelled: CancellationException) {
            throw cancelled
        } catch (failure: Exception) {
            kept?.read()?.let { runCatching { JSON.decodeFromString<T>(it) }.getOrNull() } ?: throw failure
        }
    }

    companion object {
        private const val BASE = "https://www.mp3quran.net/api/v3"
        private const val REQUEST_TIMEOUT_MS = 15_000L
        private val JSON = Json {
            ignoreUnknownKeys = true
            coerceInputValues = true
        }

        // No expectSuccess: it reads an error's body as text, which can hang as above. The status is checked instead.
        fun defaultClient() = HttpClient { configure() }

        fun HttpClientConfig<*>.configure() {
            install(HttpTimeout) {
                requestTimeoutMillis = REQUEST_TIMEOUT_MS
                connectTimeoutMillis = REQUEST_TIMEOUT_MS
                socketTimeoutMillis = REQUEST_TIMEOUT_MS
            }
            install(ContentNegotiation) { json(JSON) }
        }
    }
}

@Serializable
internal data class Mp3QuranRecitersDto(
    // Required, so an answer without the list never replaces the kept catalog.
    val reciters: List<Mp3QuranReciterDto>,
)

@Serializable
internal data class Mp3QuranReciterDto(
    val id: Int,
    val name: String,
    val letter: String? = null,
    val moshaf: List<Mp3QuranMoshafDto> = emptyList(),
)

@Serializable
internal data class Mp3QuranMoshafDto(
    val id: Int,
    val name: String,
    @SerialName("rewaya_id") val rewayaId: Int? = null,
    val server: String,
    @SerialName("surah_total") val surahTotal: Int = 0,
    @SerialName("moshaf_type") val moshafType: Int = 0,
    @SerialName("surah_list") val surahList: String = "",
)

@Serializable
internal data class Mp3QuranRiwayatDto(
    val riwayat: List<Mp3QuranRiwayahDto> = emptyList(),
)

@Serializable
internal data class Mp3QuranRiwayahDto(
    val id: Int,
    val name: String,
)

@Serializable
internal data class Mp3QuranTimedReadDto(
    val id: Int,
    val name: String? = null,
    val rewaya: String? = null,
    @SerialName("folder_url") val folderUrl: String? = null,
    @SerialName("soar_count") val soarCount: Int? = null,
    @SerialName("soar_link") val soarLink: String? = null,
)

@Serializable
internal data class Mp3QuranAyahTimingDto(
    val ayah: Int,
    @SerialName("start_time") val startTime: Long,
    @SerialName("end_time") val endTime: Long,
    val polygon: String? = null,
    val page: String? = null,
)
