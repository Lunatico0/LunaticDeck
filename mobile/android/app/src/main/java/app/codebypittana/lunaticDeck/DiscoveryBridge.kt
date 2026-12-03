package app.codebypittana.lunaticDeck

import android.webkit.JavascriptInterface

/**
 * `window.LunaticDeckDiscovery`, used only by the local Find PCs page. Answers nothing on any other
 * page, the paired PC included.
 */
class DiscoveryBridge(private val shell: Shell) {
    interface Shell {
        fun runIfDiscoverPage(action: () -> Unit)
        fun onDiscoverPageNow(): Boolean
        fun discoverStrings(): String
        fun discoverReady()
        fun chooseDiscovered(key: String)
        fun chooseManual(pc: Pc)
        fun manualErrorText(error: ManualEntryError): String
    }

    @JavascriptInterface
    fun strings(): String = if (shell.onDiscoverPageNow()) shell.discoverStrings() else "{}"

    @JavascriptInterface
    fun ready() {
        shell.runIfDiscoverPage { shell.discoverReady() }
    }

    @JavascriptInterface
    fun choose(key: String?) {
        if (key == null) return
        shell.runIfDiscoverPage { shell.chooseDiscovered(key) }
    }

    /** Returns the error to show, or an empty string when the PC was accepted and is being opened. */
    @JavascriptInterface
    fun addManual(address: String?, port: String?): String {
        if (!shell.onDiscoverPageNow()) return ""
        return when (val result = ManualEntry.parse(address.orEmpty(), port.orEmpty())) {
            is ManualEntryResult.Valid -> {
                shell.runIfDiscoverPage { shell.chooseManual(result.pc) }
                ""
            }
            is ManualEntryResult.Invalid -> shell.manualErrorText(result.error)
        }
    }
}
