package app.codebypittana.lunaticDeck

/** What the native Settings screen stores. [language] null means follow the system. */
data class AppSettings(
    val vibration: Boolean = true,
    val brightnessPercent: Int = 100,
    val dimAfterSeconds: Int = 300,
    val screensaver: Boolean = true,
    val language: String? = null,
) {
    companion object {
        /** 1 min, 5 min, 15 min and never, in the order Settings shows them. */
        val DIM_CHOICES = listOf(60, 300, 900, 0)

        /** The slider never goes below this, so the deck cannot be made unreadable. */
        const val MIN_BRIGHTNESS = 10
        const val MAX_BRIGHTNESS = 100

        fun dimAfter(seconds: Int): Int? = seconds.takeIf { it in DIM_CHOICES }

        fun brightness(percent: Int): Int = percent.coerceIn(MIN_BRIGHTNESS, MAX_BRIGHTNESS)
    }
}

/** Reads and writes [AppSettings] and the updater's bookkeeping. Bad stored values read as defaults. */
class SettingsStore(private val store: KeyValueStore) {
    fun load(): AppSettings {
        val defaults = AppSettings()
        return AppSettings(
            vibration = readBoolean(VIBRATION) ?: defaults.vibration,
            brightnessPercent = store.read(BRIGHTNESS)?.toIntOrNull()?.let { AppSettings.brightness(it) } ?: defaults.brightnessPercent,
            dimAfterSeconds = store.read(DIM_AFTER)?.toIntOrNull()?.let { AppSettings.dimAfter(it) } ?: defaults.dimAfterSeconds,
            screensaver = readBoolean(SCREENSAVER) ?: defaults.screensaver,
            language = AppLanguage.choice(store.read(LANGUAGE)),
        )
    }

    fun save(settings: AppSettings) {
        store.write(
            mapOf(
                VIBRATION to settings.vibration.toString(),
                BRIGHTNESS to AppSettings.brightness(settings.brightnessPercent).toString(),
                DIM_AFTER to (AppSettings.dimAfter(settings.dimAfterSeconds) ?: AppSettings().dimAfterSeconds).toString(),
                SCREENSAVER to settings.screensaver.toString(),
            ),
        )
        val language = AppLanguage.choice(settings.language)
        if (language == null) store.remove(listOf(LANGUAGE)) else store.write(mapOf(LANGUAGE to language))
    }

    fun lastUpdateCheckMs(): Long? = store.read(UPDATE_CHECKED_AT)?.toLongOrNull()

    /** The newer version the last successful check found, or null when the app was up to date. */
    fun availableVersion(): String? = store.read(UPDATE_AVAILABLE)?.takeIf { SemVer.parse(it) != null }

    fun recordUpdateCheck(atMs: Long, availableVersion: String?) {
        store.write(mapOf(UPDATE_CHECKED_AT to atMs.toString()))
        if (availableVersion == null) store.remove(listOf(UPDATE_AVAILABLE)) else store.write(mapOf(UPDATE_AVAILABLE to availableVersion))
    }

    /** A failed check still counts for the 24 hour rule but forgets nothing it knew. */
    fun recordFailedUpdateCheck(atMs: Long) {
        store.write(mapOf(UPDATE_CHECKED_AT to atMs.toString()))
    }

    private fun readBoolean(key: String): Boolean? = when (store.read(key)) {
        "true" -> true
        "false" -> false
        else -> null
    }

    private companion object {
        const val VIBRATION = "settings.vibration"
        const val BRIGHTNESS = "settings.brightness"
        const val DIM_AFTER = "settings.dimAfterSeconds"
        const val SCREENSAVER = "settings.screensaver"
        const val LANGUAGE = "settings.language"
        const val UPDATE_CHECKED_AT = "update.checkedAt"
        const val UPDATE_AVAILABLE = "update.available"
    }
}
