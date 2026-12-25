package com.hashem.tilawa.data

import com.hashem.tilawa.data.local.LocalQuranTextSource
import com.hashem.tilawa.data.remote.Mp3QuranApi
import io.ktor.client.HttpClient
import io.ktor.client.engine.mock.MockEngine
import io.ktor.client.engine.mock.respond
import io.ktor.client.plugins.contentnegotiation.ContentNegotiation
import io.ktor.http.ContentType
import io.ktor.http.HttpHeaders
import io.ktor.http.HttpStatusCode
import io.ktor.http.headersOf
import io.ktor.serialization.kotlinx.json.json
import kotlinx.serialization.json.Json

internal data class MockRoute(
    val pathSuffix: String,
    val querySubstring: String? = null,
    val responseJson: String,
    val status: HttpStatusCode = HttpStatusCode.OK,
    var failuresRemaining: Int = 0,
    var failure: Throwable? = null,
    var attempts: Int = 0,
)

internal fun createRepository(
    routes: List<MockRoute>,
    customTextSource: LocalQuranTextSource? = null,
    customDownloadStore: DownloadStore? = null,
): QuranRepositoryImpl {
    val http = HttpClient(
        MockEngine { request ->
            val path = request.url.encodedPath
            val query = request.url.encodedQuery
            val matched = routes.firstOrNull { route ->
                path.endsWith(route.pathSuffix) &&
                    (route.querySubstring == null || query.contains(route.querySubstring))
            } ?: error("No route matching: $path?$query")
            matched.attempts++
            matched.failure?.let { throw it }
            if (matched.failuresRemaining > 0) {
                matched.failuresRemaining--
                error("offline")
            }
            respond(
                matched.responseJson,
                status = matched.status,
                headers = headersOf(HttpHeaders.ContentType, ContentType.Application.Json.toString()),
            )
        }
    ) {
        install(ContentNegotiation) {
            json(Json {
                ignoreUnknownKeys = true
                coerceInputValues = true
            })
        }
    }
    return QuranRepositoryImpl(
        api = Mp3QuranApi(http),
        localTextSource = customTextSource ?: LocalQuranTextSource(),
        downloadStore = customDownloadStore ?: InMemoryDownloadStore(),
    )
}
