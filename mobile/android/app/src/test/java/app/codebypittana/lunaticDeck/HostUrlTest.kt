package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class HostUrlTest {
    @Test
    fun buildsTheRootUrlOfALocalPc() {
        assertEquals("http://192.168.0.24:8193/", HostUrl.of(Pc("PC-ESCRITORIO", "192.168.0.24", 8193)))
    }

    @Test
    fun lowercasesLocalNames() {
        assertEquals("http://pc-escritorio.local:7193/", HostUrl.of(Pc("PC", "PC-Escritorio.local", 7193)))
    }

    @Test
    fun refusesAPcOutsideTheLocalNetwork() {
        assertNull(HostUrl.of(Pc("x", "8.8.8.8", 8193)))
        assertNull(HostUrl.of(Pc("x", "evil.com", 8193)))
    }

    @Test
    fun refusesAPortOutOfRange() {
        assertNull(HostUrl.of(Pc("x", "192.168.0.24", 0)))
        assertNull(HostUrl.of(Pc("x", "192.168.0.24", 65536)))
        assertEquals("http://192.168.0.24:65535/", HostUrl.of(Pc("x", "192.168.0.24", 65535)))
    }
}
