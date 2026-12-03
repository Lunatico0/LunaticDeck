package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class PcTest {
    @Test
    fun theAdvertisedNameIsTheOneFromMdns() {
        assertEquals("PC-ESCRITORIO", Pc("PC-ESCRITORIO", "192.168.0.24", 8193).advertisedName)
    }

    @Test
    fun aPcTypedByHandHasNoAdvertisedName() {
        assertEquals("", Pc("192.168.0.24", "192.168.0.24", 8193).advertisedName)
        assertEquals("", Pc("pc.local", "PC.local", 8193).advertisedName)
    }
}
