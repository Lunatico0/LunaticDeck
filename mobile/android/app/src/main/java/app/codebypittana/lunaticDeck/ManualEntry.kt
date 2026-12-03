package app.codebypittana.lunaticDeck

sealed interface ManualEntryResult {
    data class Valid(val pc: Pc) : ManualEntryResult
    data class Invalid(val error: ManualEntryError) : ManualEntryResult
}

enum class ManualEntryError { ADDRESS_INVALID, ADDRESS_NOT_LOCAL, PORT_INVALID }

/** Parses the fallback form of Find PCs: an address and a port typed by hand. */
object ManualEntry {
    /** The host's public port in a production build (Directory.Build.props, BuildDefaultPublicPort). */
    const val DEFAULT_PORT = 8193

    private const val HTTP_PREFIX = "http://"
    private val HOST_SHAPE = Regex("^[A-Za-z0-9.-]+$")
    private val DIGITS = Regex("^[0-9]{1,5}$")

    fun parse(address: String, port: String): ManualEntryResult {
        var host = address.trim()
        var portText = port.trim()

        if (host.startsWith(HTTP_PREFIX, ignoreCase = true)) host = host.substring(HTTP_PREFIX.length)
        host = host.trimEnd('/')

        val colon = host.lastIndexOf(':')
        if (colon >= 0) {
            val embeddedPort = host.substring(colon + 1)
            host = host.substring(0, colon)
            if (portText.isEmpty()) portText = embeddedPort
        }

        if (!HOST_SHAPE.matches(host) || !looksLikeHost(host)) return ManualEntryResult.Invalid(ManualEntryError.ADDRESS_INVALID)
        if (!LocalNetwork.isLocalHost(host)) return ManualEntryResult.Invalid(ManualEntryError.ADDRESS_NOT_LOCAL)

        val portValue = if (portText.isEmpty()) DEFAULT_PORT else parsePort(portText)
            ?: return ManualEntryResult.Invalid(ManualEntryError.PORT_INVALID)

        val normalized = host.lowercase()
        return ManualEntryResult.Valid(Pc(normalized, normalized, portValue))
    }

    /** A dotted quad must be a valid one; anything with letters must at least have a dot. */
    private fun looksLikeHost(host: String): Boolean {
        val numeric = host.all { it.isDigit() || it == '.' }
        return if (numeric) LocalNetwork.parseIpv4(host) != null else host.contains('.')
    }

    private fun parsePort(text: String): Int? {
        if (!DIGITS.matches(text)) return null
        return text.toInt().takeIf { it in HostUrl.PORTS }
    }
}
