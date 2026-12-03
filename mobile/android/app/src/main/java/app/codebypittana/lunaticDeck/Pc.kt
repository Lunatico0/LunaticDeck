package app.codebypittana.lunaticDeck

/** A PC running the LunaticDeck host, as the phone reaches it on the LAN. */
data class Pc(val name: String, val host: String, val port: Int) {
    val key: String get() = "$host:$port"

    /** The name mDNS gave, or empty for a PC typed by hand, whose name is its address. */
    val advertisedName: String get() = if (name.equals(host, ignoreCase = true)) "" else name
}

object HostUrl {
    val PORTS = 1..65535

    /** The deck's root URL, or null when the PC is not on the local network or the port is invalid. */
    fun of(pc: Pc): String? {
        if (pc.port !in PORTS || !LocalNetwork.isLocalHost(pc.host)) return null
        return "http://${pc.host.lowercase()}:${pc.port}/"
    }
}
