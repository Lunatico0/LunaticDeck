package app.codebypittana.lunaticDeck

import java.net.URI
import java.net.URISyntaxException

/**
 * Where the updater may download from: HTTPS on GitHub and the host GitHub serves release assets
 * from, on the default port and without user info. Every redirect is resolved and checked again, so a
 * hop can never leave these hosts or drop to HTTP.
 */
object UpdateUrlPolicy {
    const val MANIFEST_URL = "https://github.com/Lunatico0/LunaticDeck/releases/latest/download/android.json"
    const val MAX_REDIRECTS = 5

    // GitHub serves release assets from release-assets today; objects stays for older redirects.
    private val ALLOWED_HOSTS = setOf(
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
    )
    private const val HTTPS_PORT = 443

    fun isAllowed(url: String?): Boolean {
        val uri = parse(url) ?: return false
        if (!uri.scheme.equals("https", ignoreCase = true)) return false
        if (uri.rawUserInfo != null) return false
        if (uri.port != -1 && uri.port != HTTPS_PORT) return false
        val host = uri.host?.lowercase() ?: return false
        return host in ALLOWED_HOSTS
    }

    /** The absolute URL a redirect points to, or null when it may not be followed. */
    fun redirectTarget(current: String, location: String?): String? {
        if (!isAllowed(current) || location.isNullOrBlank()) return null
        val target = try {
            URI(current).resolve(location.trim()).toString()
        } catch (_: IllegalArgumentException) {
            return null
        }
        return target.takeIf { isAllowed(it) }
    }

    private fun parse(url: String?): URI? {
        if (url.isNullOrEmpty()) return null
        return try {
            URI(url).takeIf { it.isAbsolute && !it.isOpaque }
        } catch (_: URISyntaxException) {
            null
        }
    }
}
