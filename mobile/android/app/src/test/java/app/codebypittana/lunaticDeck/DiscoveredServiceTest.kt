package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class DiscoveredServiceTest {
    private fun txt(vararg pairs: Pair<String, String?>): Map<String, ByteArray?> =
        pairs.associate { (key, value) -> key to value?.toByteArray(Charsets.UTF_8) }

    @Test
    fun usesTheFullNameFromTheTxtRecord() {
        val pc = DiscoveredService.toPc("PC-ESCRIT", "192.168.0.24", 8193, txt("name" to "PC-ESCRITORIO", "version" to "1.0"))
        assertEquals(Pc("PC-ESCRITORIO", "192.168.0.24", 8193), pc)
    }

    @Test
    fun decodesTheNameAsUtf8() {
        val pc = DiscoveredService.toPc("x", "192.168.0.24", 8193, txt("name" to "Oficina de Ñandú"))
        assertEquals("Oficina de Ñandú", pc?.name)
    }

    @Test
    fun fallsBackToTheServiceNameWhenTheTxtNameIsMissingOrBlank() {
        assertEquals("NOTEBOOK", DiscoveredService.toPc("NOTEBOOK", "192.168.0.31", 8193, txt())?.name)
        assertEquals("NOTEBOOK", DiscoveredService.toPc("NOTEBOOK", "192.168.0.31", 8193, txt("name" to "  "))?.name)
        assertEquals("NOTEBOOK", DiscoveredService.toPc("NOTEBOOK", "192.168.0.31", 8193, txt("name" to null))?.name)
    }

    @Test
    fun fallsBackToTheAddressWhenThereIsNoName() {
        assertEquals("192.168.0.31", DiscoveredService.toPc(" ", "192.168.0.31", 8193, txt())?.name)
    }

    @Test
    fun dropsAServiceWithoutALocalIpv4Address() {
        assertNull(DiscoveredService.toPc("PC", null, 8193, txt()))
        assertNull(DiscoveredService.toPc("PC", "8.8.8.8", 8193, txt()))
        assertNull(DiscoveredService.toPc("PC", "fe80::1%wlan0", 8193, txt()))
    }

    @Test
    fun dropsAServiceWithAnInvalidPort() {
        assertNull(DiscoveredService.toPc("PC", "192.168.0.24", 0, txt()))
        assertNull(DiscoveredService.toPc("PC", "192.168.0.24", 70000, txt()))
    }
}
