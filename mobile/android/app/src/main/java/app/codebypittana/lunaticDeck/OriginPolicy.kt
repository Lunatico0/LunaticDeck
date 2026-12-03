package app.codebypittana.lunaticDeck

import java.net.URI
import java.net.URISyntaxException

/**
 * The only two places the WebView may show, and the only two pages the native bridge answers: the
 * local Find PCs asset and any page of the paired PC (same scheme, host and port), which must be on
 * the local network.
 */
object OriginPolicy {
    const val DISCOVER_URL = "file:///android_asset/discover/index.html"
    const val SETTINGS_URL = "file:///android_asset/settings/index.html"
    const val OFFLINE_URL = "file:///android_asset/offline/index.html"
    private const val DISCOVER_PATH = "/android_asset/discover/index.html"
    private const val SETTINGS_PATH = "/android_asset/settings/index.html"
    private const val OFFLINE_PATH = "/android_asset/offline/index.html"
    private const val HTTP_DEFAULT_PORT = 80

    fun isDiscoverPage(url: String?): Boolean = isAsset(url, DISCOVER_PATH)

    /** Settings lives in its own WebView over the deck, with its own bridge. */
    fun isSettingsPage(url: String?): Boolean = isAsset(url, SETTINGS_PATH)

    fun isOfflinePage(url: String?): Boolean = isAsset(url, OFFLINE_PATH)

    private fun isAsset(url: String?, path: String): Boolean {
        val uri = parse(url) ?: return false
        return uri.scheme.equals("file", ignoreCase = true) &&
            uri.rawAuthority.isNullOrEmpty() &&
            uri.rawPath == path
    }

    fun isPairedPcPage(url: String?, pc: Pc?): Boolean {
        if (pc == null || HostUrl.of(pc) == null) return false
        val uri = parse(url) ?: return false
        if (!uri.scheme.equals("http", ignoreCase = true) || uri.rawUserInfo != null) return false
        val host = uri.host ?: return false
        val port = if (uri.port == -1) HTTP_DEFAULT_PORT else uri.port
        return host.equals(pc.host, ignoreCase = true) && port == pc.port
    }

    fun bridgeAllowed(url: String?, pc: Pc?): Boolean = isDiscoverPage(url) || isPairedPcPage(url, pc)

    /** What the deck WebView may show. Settings is not here: it opens in its own WebView. */
    fun navigationAllowed(url: String?, pc: Pc?): Boolean =
        isDiscoverPage(url) || isOfflinePage(url) || isPairedPcPage(url, pc)

    private fun parse(url: String?): URI? {
        if (url.isNullOrEmpty()) return null
        return try {
            URI(url).takeIf { it.isAbsolute && !it.isOpaque }
        } catch (_: URISyntaxException) {
            null
        }
    }
}
