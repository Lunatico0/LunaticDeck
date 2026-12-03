package app.codebypittana.lunaticDeck

/**
 * Turns a resolved `_lunaticdeck._tcp` service into a [Pc]. The host advertises the instance name
 * cut to one DNS label and the full name in the TXT record `name` (ServiceAdvertisementPlanner), so
 * the TXT name wins when present.
 */
object DiscoveredService {
    const val SERVICE_TYPE = "_lunaticdeck._tcp"
    private const val NAME_KEY = "name"

    fun toPc(serviceName: String, hostAddress: String?, port: Int, attributes: Map<String, ByteArray?>): Pc? {
        if (hostAddress == null || LocalNetwork.parseIpv4(hostAddress) == null) return null
        if (port !in HostUrl.PORTS || !LocalNetwork.isLocalHost(hostAddress)) return null

        val txtName = attributes[NAME_KEY]?.toString(Charsets.UTF_8)?.trim().orEmpty()
        val name = txtName.ifEmpty { serviceName.trim() }.ifEmpty { hostAddress }
        return Pc(name, hostAddress, port)
    }
}
