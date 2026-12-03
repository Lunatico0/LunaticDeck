package app.codebypittana.lunaticDeck

/**
 * Decides whether a host belongs to the local network. network_security_config cannot scope cleartext
 * traffic to IP ranges, so this check is what keeps the WebView on LAN addresses.
 *
 * Local means an IPv4 literal in 10/8, 172.16/12, 192.168/16 or 169.254/16, or an mDNS name under
 * `.local`. IPv6 is refused: the host only advertises IPv4 addresses.
 */
object LocalNetwork {
    private val LABEL = Regex("^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")
    private const val MAX_NAME_LENGTH = 253

    fun isLocalHost(host: String): Boolean {
        val octets = parseIpv4(host)
        if (octets != null) return isLocalIpv4(octets)
        return isLocalName(host)
    }

    /**
     * Strict dotted quad. Leading zeros are refused because Chromium reads them as octal, so
     * `192.168.010.1` would pass this check and then load another address.
     */
    fun parseIpv4(text: String): IntArray? {
        val parts = text.split('.')
        if (parts.size != 4) return null
        val octets = IntArray(4)
        for ((index, part) in parts.withIndex()) {
            if (part.isEmpty() || part.length > 3 || !part.all { it in '0'..'9' }) return null
            if (part.length > 1 && part[0] == '0') return null
            val value = part.toInt()
            if (value > 255) return null
            octets[index] = value
        }
        return octets
    }

    private fun isLocalIpv4(o: IntArray): Boolean =
        o[0] == 10 ||
            (o[0] == 172 && o[1] in 16..31) ||
            (o[0] == 192 && o[1] == 168) ||
            (o[0] == 169 && o[1] == 254)

    private fun isLocalName(host: String): Boolean {
        if (host.length > MAX_NAME_LENGTH) return false
        val labels = host.lowercase().split('.')
        if (labels.size < 2 || labels.last() != "local") return false
        return labels.dropLast(1).all { LABEL.matches(it) }
    }
}
