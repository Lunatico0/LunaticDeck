package app.codebypittana.lunaticDeck

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class OfflinePolicyTest {
    private val pc = Pc("PC-ESCRITORIO", "192.168.0.24", 8193)

    @Test
    fun showsOfflineWhenTheDeckTheShellOpenedDoesNotAnswer() {
        assertTrue(OfflinePolicy.showOffline(isMainFrame = true, url = "http://192.168.0.24:8193/", pc = pc, awaitingDeck = true))
    }

    @Test
    fun leavesADeckThatWasAlreadyOpenToTheWebClient() {
        assertFalse(OfflinePolicy.showOffline(isMainFrame = true, url = "http://192.168.0.24:8193/", pc = pc, awaitingDeck = false))
    }

    @Test
    fun ignoresSubresourcesAndOtherPages() {
        assertFalse(OfflinePolicy.showOffline(isMainFrame = false, url = "http://192.168.0.24:8193/app.js", pc = pc, awaitingDeck = true))
        assertFalse(OfflinePolicy.showOffline(isMainFrame = true, url = "http://192.168.0.25:8193/", pc = pc, awaitingDeck = true))
        assertFalse(OfflinePolicy.showOffline(isMainFrame = true, url = OriginPolicy.DISCOVER_URL, pc = pc, awaitingDeck = true))
        assertFalse(OfflinePolicy.showOffline(isMainFrame = true, url = "http://192.168.0.24:8193/", pc = null, awaitingDeck = true))
    }
}
