package app.codebypittana.lunaticDeck

import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL

/** Asks the paired PC whether it answers. Blocking: call it off the main thread. */
object HostProbe {
    private const val TIMEOUT_MS = 3_000

    fun answers(pc: Pc): Boolean {
        val url = HostUrl.of(pc) ?: return false
        var connection: HttpURLConnection? = null
        return try {
            connection = (URL(url).openConnection() as HttpURLConnection).apply {
                connectTimeout = TIMEOUT_MS
                readTimeout = TIMEOUT_MS
                instanceFollowRedirects = false
                useCaches = false
                requestMethod = "GET"
            }
            connection.responseCode in 200..499
        } catch (_: IOException) {
            false
        } finally {
            connection?.disconnect()
        }
    }
}
