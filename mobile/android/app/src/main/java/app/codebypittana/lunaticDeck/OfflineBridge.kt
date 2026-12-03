package app.codebypittana.lunaticDeck

import android.webkit.JavascriptInterface

/**
 * `window.LunaticDeckOffline`, used only by the local offline page. The shell retries the PC by itself
 * and opens the deck when it answers, so the page only shows the texts and offers to change PC.
 */
class OfflineBridge(private val shell: Shell) {
    interface Shell {
        fun runIfOfflinePage(action: () -> Unit)
        fun onOfflinePageNow(): Boolean
        fun offlineStrings(): String
        fun switchHost()
    }

    @JavascriptInterface
    fun strings(): String = if (shell.onOfflinePageNow()) shell.offlineStrings() else "{}"

    @JavascriptInterface
    fun switchHost() {
        shell.runIfOfflinePage { shell.switchHost() }
    }
}
