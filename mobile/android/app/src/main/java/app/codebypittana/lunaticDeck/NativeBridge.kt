package app.codebypittana.lunaticDeck

import android.webkit.JavascriptInterface

/**
 * `window.LunaticDeckNative`, the bridge the web client uses when it exists. Calls arrive on the
 * WebView's JavaBridge thread. Every action goes through [Shell.runIfBridgeAllowed], which hops to the
 * main thread and drops the call unless the page is the paired PC or the local Find PCs page. Getters
 * answer any other page with the defaults, never with what is stored, and never throw: the web client
 * falls back to "never dim" when one is missing or fails.
 */
class NativeBridge(private val shell: Shell) {
    interface Shell {
        fun runIfBridgeAllowed(action: () -> Unit)
        fun bridgeAllowedNow(): Boolean
        fun vibrate(ms: Long)
        fun setDimmed(dimmed: Boolean)
        fun switchHost()
        fun openSettings()

        /** Safe to call from any thread. */
        fun currentSettings(): AppSettings
        fun pairedPc(): Pc?
        fun systemLanguageTag(): String
    }

    @JavascriptInterface
    fun vibrate(ms: Double) {
        val enabled = answer(AppSettings().vibration) { it.vibration }
        val length = BridgeLimits.vibrationMs(ms, enabled) ?: return
        shell.runIfBridgeAllowed { shell.vibrate(length) }
    }

    @JavascriptInterface
    fun setDimmed(dimmed: Boolean) {
        shell.runIfBridgeAllowed { shell.setDimmed(dimmed) }
    }

    @JavascriptInterface
    fun switchHost() {
        shell.runIfBridgeAllowed { shell.switchHost() }
    }

    @JavascriptInterface
    fun openSettings() {
        shell.runIfBridgeAllowed { shell.openSettings() }
    }

    @JavascriptInterface
    fun appVersion(): String = if (shell.bridgeAllowedNow()) BuildConfig.VERSION_NAME else ""

    /** The name mDNS gave the paired PC, or empty for a PC typed by hand. */
    @JavascriptInterface
    fun pcName(): String = try {
        if (shell.bridgeAllowedNow()) shell.pairedPc()?.advertisedName.orEmpty() else ""
    } catch (_: RuntimeException) {
        ""
    }

    /** "es" or "en": the language picked in Settings, or the system's when none was picked. */
    @JavascriptInterface
    fun language(): String {
        val systemTag = try {
            shell.systemLanguageTag()
        } catch (_: RuntimeException) {
            ""
        }
        return AppLanguage.effective(answer(null) { it.language }, systemTag)
    }

    /** 60, 300, 900 or 0 for never. */
    @JavascriptInterface
    fun dimAfterSeconds(): Int = answer(AppSettings().dimAfterSeconds) { it.dimAfterSeconds }

    @JavascriptInterface
    fun screensaverEnabled(): Boolean = answer(AppSettings().screensaver) { it.screensaver }

    private inline fun <T> answer(default: T, read: (AppSettings) -> T): T = try {
        if (shell.bridgeAllowedNow()) read(shell.currentSettings()) else default
    } catch (_: RuntimeException) {
        default
    }
}
