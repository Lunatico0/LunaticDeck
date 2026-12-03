package app.codebypittana.lunaticDeck

import android.webkit.JavascriptInterface

/**
 * `window.LunaticDeckSettings`, used only by the local Settings page in its own WebView over the deck.
 * Answers nothing on any other page. Setters hop to the main thread; the shell saves the change and
 * pushes the new state back with `window.LunaticSettings.render(state)`.
 */
class SettingsBridge(private val shell: Shell) {
    interface Shell {
        fun runIfSettingsPage(action: () -> Unit)
        fun onSettingsPageNow(): Boolean
        fun settingsStrings(): String
        fun settingsState(): String
        fun changeSettings(change: (AppSettings) -> AppSettings)
        fun previewBrightness(percent: Int)
        fun settingsSwitchHost()
        fun checkUpdates()
        fun installUpdate()
        fun closeSettings()
    }

    @JavascriptInterface
    fun strings(): String = if (shell.onSettingsPageNow()) shell.settingsStrings() else "{}"

    @JavascriptInterface
    fun state(): String = if (shell.onSettingsPageNow()) shell.settingsState() else "{}"

    @JavascriptInterface
    fun setVibration(on: Boolean) {
        shell.runIfSettingsPage { shell.changeSettings { it.copy(vibration = on) } }
    }

    /** Every move of the slider previews the brightness; it is saved when the finger lifts. */
    @JavascriptInterface
    fun previewBrightness(percent: Int) {
        shell.runIfSettingsPage { shell.previewBrightness(AppSettings.brightness(percent)) }
    }

    @JavascriptInterface
    fun setBrightness(percent: Int) {
        shell.runIfSettingsPage { shell.changeSettings { it.copy(brightnessPercent = AppSettings.brightness(percent)) } }
    }

    @JavascriptInterface
    fun setDimAfter(seconds: Int) {
        val choice = AppSettings.dimAfter(seconds) ?: return
        shell.runIfSettingsPage { shell.changeSettings { it.copy(dimAfterSeconds = choice) } }
    }

    @JavascriptInterface
    fun setScreensaver(on: Boolean) {
        shell.runIfSettingsPage { shell.changeSettings { it.copy(screensaver = on) } }
    }

    @JavascriptInterface
    fun setLanguage(language: String?) {
        val choice = AppLanguage.choice(language) ?: return
        shell.runIfSettingsPage { shell.changeSettings { it.copy(language = choice) } }
    }

    @JavascriptInterface
    fun switchHost() {
        shell.runIfSettingsPage { shell.settingsSwitchHost() }
    }

    @JavascriptInterface
    fun checkUpdates() {
        shell.runIfSettingsPage { shell.checkUpdates() }
    }

    @JavascriptInterface
    fun installUpdate() {
        shell.runIfSettingsPage { shell.installUpdate() }
    }

    @JavascriptInterface
    fun back() {
        shell.runIfSettingsPage { shell.closeSettings() }
    }
}
