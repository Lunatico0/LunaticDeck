package app.codebypittana.lunaticDeck

/** The few key and value operations [PcStore] needs, so it can be tested without SharedPreferences. */
interface KeyValueStore {
    fun read(key: String): String?
    fun write(entries: Map<String, String>)
    fun remove(keys: Collection<String>)
}

/** Remembers the paired PC so the app opens straight into its deck. */
class PcStore(private val store: KeyValueStore) {
    fun save(pc: Pc) {
        store.write(mapOf(NAME to pc.name, HOST to pc.host, PORT to pc.port.toString()))
    }

    /** The saved PC, or null when there is none or what is stored no longer passes the local check. */
    fun load(): Pc? {
        val host = store.read(HOST) ?: return null
        val port = store.read(PORT)?.toIntOrNull() ?: return null
        val name = store.read(NAME)?.takeIf { it.isNotBlank() } ?: host
        val pc = Pc(name, host, port)
        return if (HostUrl.of(pc) == null) null else pc
    }

    fun clear() {
        store.remove(listOf(NAME, HOST, PORT))
    }

    private companion object {
        const val NAME = "pc.name"
        const val HOST = "pc.host"
        const val PORT = "pc.port"
    }
}
