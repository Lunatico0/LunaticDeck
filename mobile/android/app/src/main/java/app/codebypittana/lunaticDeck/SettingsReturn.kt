package app.codebypittana.lunaticDeck

/**
 * What the deck needs when Settings closes. A new language reloads the page, since the web client
 * reads language() once at start; any other change dispatches `lunaticdeck-native-settings` so the
 * page reads the getters again without losing its state.
 */
object SettingsReturn {
    enum class Action { NOTHING, RELOAD, NOTIFY }

    const val NOTIFY_SCRIPT = "window.dispatchEvent(new Event('lunaticdeck-native-settings'))"

    fun decide(before: AppSettings, after: AppSettings, systemTag: String): Action {
        val languageBefore = AppLanguage.effective(before.language, systemTag)
        val languageAfter = AppLanguage.effective(after.language, systemTag)
        if (languageBefore != languageAfter) return Action.RELOAD
        return if (before.copy(language = null) == after.copy(language = null)) Action.NOTHING else Action.NOTIFY
    }
}
