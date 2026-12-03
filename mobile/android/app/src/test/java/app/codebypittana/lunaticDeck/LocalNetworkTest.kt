package app.codebypittana.lunaticDeck

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LocalNetworkTest {
    @Test
    fun acceptsTheFourPrivateAndLinkLocalRanges() {
        listOf(
            "10.0.0.1", "10.255.255.254",
            "172.16.0.1", "172.31.255.255",
            "192.168.0.24", "192.168.255.1",
            "169.254.10.20",
        ).forEach { assertTrue(it, LocalNetwork.isLocalHost(it)) }
    }

    @Test
    fun rejectsAddressesOutsideTheLocalRanges() {
        listOf(
            "8.8.8.8", "172.15.255.255", "172.32.0.1", "192.169.0.1", "169.253.0.1",
            "127.0.0.1", "0.0.0.0", "255.255.255.255", "11.0.0.1",
        ).forEach { assertFalse(it, LocalNetwork.isLocalHost(it)) }
    }

    @Test
    fun rejectsMalformedIpv4() {
        listOf(
            "", "192.168.0", "192.168.0.1.5", "192.168.0.256", "192.168.0.-1", "192.168..1",
            "192.168.0.1 ", " 192.168.0.1", "192.168.0.x", "+10.0.0.1", "10.0.0.1/8",
        ).forEach { assertFalse(it, LocalNetwork.isLocalHost(it)) }
    }

    @Test
    fun rejectsLeadingZerosBecauseChromiumReadsThemAsOctal() {
        assertFalse(LocalNetwork.isLocalHost("010.0.0.1"))
        assertFalse(LocalNetwork.isLocalHost("192.168.010.1"))
        assertTrue(LocalNetwork.isLocalHost("10.0.0.0"))
    }

    @Test
    fun acceptsMdnsLocalNames() {
        listOf("pc-escritorio.local", "PC-ESCRITORIO.local", "a.b.local", "notebook.LOCAL")
            .forEach { assertTrue(it, LocalNetwork.isLocalHost(it)) }
    }

    @Test
    fun rejectsNamesThatAreNotValidLocalNames() {
        listOf(
            "local", ".local", "pc.local.", "pc.local.evil.com", "evil.com", "pc_x.local", "-pc.local",
            "pc-.local", "pc..local", "pc escritorio.local", "localhost", "a".repeat(64) + ".local",
        ).forEach { assertFalse(it, LocalNetwork.isLocalHost(it)) }
    }

    @Test
    fun rejectsIpv6EvenWhenLinkLocal() {
        assertFalse(LocalNetwork.isLocalHost("fe80::1"))
        assertFalse(LocalNetwork.isLocalHost("[fe80::1]"))
        assertFalse(LocalNetwork.isLocalHost("fd00::1"))
    }
}
