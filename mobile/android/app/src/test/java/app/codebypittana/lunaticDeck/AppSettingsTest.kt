package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class AppSettingsTest {
    private class MemoryStore : KeyValueStore {
        val values = mutableMapOf<String, String>()
        override fun read(key: String) = values[key]
        override fun write(entries: Map<String, String>) { values.putAll(entries) }
        override fun remove(keys: Collection<String>) { keys.forEach { values.remove(it) } }
    }

    private val memory = MemoryStore()
    private val store = SettingsStore(memory)

    @Test
    fun hasTheDefaultsBeforeAnythingIsSaved() {
        val settings = store.load()
        assertTrue(settings.vibration)
        assertEquals(100, settings.brightnessPercent)
        assertEquals(300, settings.dimAfterSeconds)
        assertTrue(settings.screensaver)
        assertNull(settings.language)
        assertEquals(AppSettings(), settings)
    }

    @Test
    fun readsBackWhatWasSaved() {
        val changed = AppSettings(vibration = false, brightnessPercent = 40, dimAfterSeconds = 0, screensaver = false, language = "en")
        store.save(changed)
        assertEquals(changed, SettingsStore(memory).load())
    }

    @Test
    fun onlyTheFourDimChoicesAreKept() {
        listOf(60, 300, 900, 0).forEach {
            store.save(AppSettings(dimAfterSeconds = it))
            assertEquals(it, store.load().dimAfterSeconds)
        }
        assertNull(AppSettings.dimAfter(120))
        memory.values["settings.dimAfterSeconds"] = "120"
        assertEquals(300, store.load().dimAfterSeconds)
    }

    @Test
    fun brightnessStaysInRange() {
        assertEquals(AppSettings.MIN_BRIGHTNESS, AppSettings.brightness(0))
        assertEquals(100, AppSettings.brightness(250))
        assertEquals(55, AppSettings.brightness(55))
        memory.values["settings.brightness"] = "5"
        assertEquals(AppSettings.MIN_BRIGHTNESS, store.load().brightnessPercent)
    }

    @Test
    fun garbageInTheStoreFallsBackToTheDefaults() {
        memory.values.putAll(
            mapOf(
                "settings.vibration" to "maybe", "settings.brightness" to "x", "settings.dimAfterSeconds" to "",
                "settings.screensaver" to "1", "settings.language" to "fr",
            ),
        )
        assertEquals(AppSettings(), store.load())
    }

    @Test
    fun forgettingTheLanguageFollowsTheSystemAgain() {
        store.save(AppSettings(language = "es"))
        store.save(AppSettings(language = null))
        assertNull(store.load().language)
        assertFalse(memory.values.containsKey("settings.language"))
    }

    @Test
    fun remembersTheLastUpdateCheckAndTheVersionFound() {
        assertNull(store.lastUpdateCheckMs())
        assertNull(store.availableVersion())
        store.recordUpdateCheck(1_000L, "0.2.0")
        assertEquals(1_000L, store.lastUpdateCheckMs())
        assertEquals("0.2.0", store.availableVersion())
        store.recordUpdateCheck(2_000L, null)
        assertEquals(2_000L, store.lastUpdateCheckMs())
        assertNull(store.availableVersion())
    }

    @Test
    fun aFailedCheckKeepsTheVersionFoundBefore() {
        store.recordUpdateCheck(1_000L, "0.2.0")
        store.recordFailedUpdateCheck(2_000L)
        assertEquals(2_000L, store.lastUpdateCheckMs())
        assertEquals("0.2.0", store.availableVersion())
    }
}
