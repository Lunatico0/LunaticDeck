package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class PcStoreTest {
    private class MemoryStore : KeyValueStore {
        val values = mutableMapOf<String, String>()
        override fun read(key: String) = values[key]
        override fun write(entries: Map<String, String>) { values.putAll(entries) }
        override fun remove(keys: Collection<String>) { keys.forEach { values.remove(it) } }
    }

    private val memory = MemoryStore()
    private val store = PcStore(memory)

    @Test
    fun readsBackTheSavedPc() {
        store.save(Pc("PC-ESCRITORIO", "192.168.0.24", 8193))
        assertEquals(Pc("PC-ESCRITORIO", "192.168.0.24", 8193), PcStore(memory).load())
    }

    @Test
    fun hasNothingBeforeTheFirstSave() {
        assertNull(store.load())
    }

    @Test
    fun forgetsThePcOnClear() {
        store.save(Pc("PC", "192.168.0.24", 8193))
        store.clear()
        assertNull(store.load())
        assertEquals(emptyMap<String, String>(), memory.values)
    }

    @Test
    fun theLastSaveWins() {
        store.save(Pc("A", "192.168.0.24", 8193))
        store.save(Pc("B", "192.168.0.31", 7193))
        assertEquals(Pc("B", "192.168.0.31", 7193), store.load())
    }

    @Test
    fun ignoresAStoredPcThatIsNotLocalOrHasABadPort() {
        memory.values.putAll(mapOf("pc.name" to "x", "pc.host" to "8.8.8.8", "pc.port" to "8193"))
        assertNull(store.load())
        memory.values.putAll(mapOf("pc.host" to "192.168.0.24", "pc.port" to "nope"))
        assertNull(store.load())
        memory.values["pc.port"] = "0"
        assertNull(store.load())
    }

    @Test
    fun usesTheHostAsNameWhenTheNameIsMissing() {
        memory.values.putAll(mapOf("pc.host" to "192.168.0.24", "pc.port" to "8193"))
        assertEquals(Pc("192.168.0.24", "192.168.0.24", 8193), store.load())
    }
}
