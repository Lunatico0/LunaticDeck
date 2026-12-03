package app.codebypittana.lunaticDeck

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class OriginPolicyTest {
    private val pc = Pc("PC-ESCRITORIO", "192.168.0.24", 8193)

    @Test
    fun theDiscoverAssetIsAlwaysAllowed() {
        assertTrue(OriginPolicy.bridgeAllowed(OriginPolicy.DISCOVER_URL, null))
        assertTrue(OriginPolicy.bridgeAllowed(OriginPolicy.DISCOVER_URL, pc))
        assertTrue(OriginPolicy.bridgeAllowed(OriginPolicy.DISCOVER_URL + "#manual", null))
        assertTrue(OriginPolicy.isDiscoverPage(OriginPolicy.DISCOVER_URL + "?x=1"))
    }

    @Test
    fun otherLocalFilesAreNotTheDiscoverPage() {
        assertFalse(OriginPolicy.isDiscoverPage("file:///android_asset/discover/other.html"))
        assertFalse(OriginPolicy.isDiscoverPage("file:///android_asset/discover/../discover/index.html/.."))
        assertFalse(OriginPolicy.isDiscoverPage("file:///sdcard/discover/index.html"))
        assertFalse(OriginPolicy.isDiscoverPage("file://evil/android_asset/discover/index.html"))
        assertFalse(OriginPolicy.isDiscoverPage("http://192.168.0.24:8193/android_asset/discover/index.html"))
    }

    @Test
    fun anyPageOfThePairedPcIsAllowed() {
        assertTrue(OriginPolicy.bridgeAllowed("http://192.168.0.24:8193/", pc))
        assertTrue(OriginPolicy.bridgeAllowed("http://192.168.0.24:8193/deck?profile=1#top", pc))
        assertTrue(OriginPolicy.navigationAllowed("http://192.168.0.24:8193/setup", pc))
    }

    @Test
    fun matchesLocalNamesIgnoringCase() {
        val named = Pc("PC", "pc-escritorio.local", 8193)
        assertTrue(OriginPolicy.isPairedPcPage("http://PC-Escritorio.local:8193/", named))
    }

    @Test
    fun theDefaultHttpPortCounts() {
        val onPort80 = Pc("PC", "192.168.0.24", 80)
        assertTrue(OriginPolicy.isPairedPcPage("http://192.168.0.24/", onPort80))
        assertFalse(OriginPolicy.isPairedPcPage("http://192.168.0.24/", pc))
    }

    @Test
    fun anotherHostPortOrSchemeIsRefused() {
        listOf(
            "http://192.168.0.25:8193/", "http://192.168.0.24:8194/", "https://192.168.0.24:8193/",
            "ws://192.168.0.24:8193/", "http://evil.com/", "https://example.com/?u=http://192.168.0.24:8193/",
            "javascript:alert(1)", "data:text/html,hi", "about:blank", "", "not a url",
        ).forEach {
            assertFalse(it, OriginPolicy.bridgeAllowed(it, pc))
            assertFalse(it, OriginPolicy.navigationAllowed(it, pc))
        }
    }

    @Test
    fun userInfoCannotDisguiseAnotherHost() {
        assertFalse(OriginPolicy.bridgeAllowed("http://192.168.0.24:8193@evil.com/", pc))
        assertFalse(OriginPolicy.bridgeAllowed("http://evil@192.168.0.24:8193/", pc))
    }

    @Test
    fun withoutAPairedPcOnlyTheDiscoverPageIsAllowed() {
        assertFalse(OriginPolicy.bridgeAllowed("http://192.168.0.24:8193/", null))
        assertFalse(OriginPolicy.bridgeAllowed(null, null))
        assertFalse(OriginPolicy.navigationAllowed(null, pc))
    }

    @Test
    fun theSettingsAndOfflineAssetsAreTheirOwnPages() {
        assertTrue(OriginPolicy.isSettingsPage(OriginPolicy.SETTINGS_URL))
        assertTrue(OriginPolicy.isOfflinePage(OriginPolicy.OFFLINE_URL))
        assertFalse(OriginPolicy.isSettingsPage(OriginPolicy.DISCOVER_URL))
        assertFalse(OriginPolicy.isOfflinePage(OriginPolicy.SETTINGS_URL))
        assertFalse(OriginPolicy.isDiscoverPage(OriginPolicy.OFFLINE_URL))
        assertFalse(OriginPolicy.isSettingsPage("file://evil/android_asset/settings/index.html"))
        assertFalse(OriginPolicy.isSettingsPage("http://192.168.0.24:8193/android_asset/settings/index.html"))
        assertFalse(OriginPolicy.isOfflinePage("file:///sdcard/offline/index.html"))
    }

    @Test
    fun theDeckViewMayShowTheOfflinePageButNotSettings() {
        assertTrue(OriginPolicy.navigationAllowed(OriginPolicy.OFFLINE_URL, pc))
        assertFalse(OriginPolicy.navigationAllowed(OriginPolicy.SETTINGS_URL, pc))
    }

    @Test
    fun theDeckBridgeDoesNotAnswerTheSettingsOrOfflinePages() {
        assertFalse(OriginPolicy.bridgeAllowed(OriginPolicy.SETTINGS_URL, pc))
        assertFalse(OriginPolicy.bridgeAllowed(OriginPolicy.OFFLINE_URL, pc))
    }

    @Test
    fun aPairedPcOutsideTheLocalNetworkIsNeverAllowed() {
        val remote = Pc("x", "8.8.8.8", 80)
        assertFalse(OriginPolicy.bridgeAllowed("http://8.8.8.8/", remote))
        assertFalse(OriginPolicy.navigationAllowed("http://8.8.8.8/", remote))
    }
}
