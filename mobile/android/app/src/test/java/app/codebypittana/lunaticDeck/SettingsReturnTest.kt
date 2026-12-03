package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class SettingsReturnTest {
    private val before = AppSettings()

    @Test
    fun nothingChangedDoesNothing() {
        assertEquals(SettingsReturn.Action.NOTHING, SettingsReturn.decide(before, AppSettings(), "es-AR"))
    }

    @Test
    fun aNewLanguageReloadsTheDeck() {
        assertEquals(SettingsReturn.Action.RELOAD, SettingsReturn.decide(before, before.copy(language = "en"), "es-AR"))
    }

    @Test
    fun theLanguageWinsWhenOtherSettingsChangedToo() {
        val after = before.copy(language = "en", vibration = false, dimAfterSeconds = 60)
        assertEquals(SettingsReturn.Action.RELOAD, SettingsReturn.decide(before, after, "es-AR"))
    }

    @Test
    fun pinningTheLanguageTheSystemAlreadyHasIsNotAChangeOfLanguage() {
        assertEquals(SettingsReturn.Action.NOTHING, SettingsReturn.decide(before, before.copy(language = "es"), "es-AR"))
    }

    @Test
    fun anyOtherChangeNotifiesThePage() {
        listOf(
            before.copy(vibration = false),
            before.copy(brightnessPercent = 50),
            before.copy(dimAfterSeconds = 900),
            before.copy(screensaver = false),
        ).forEach { assertEquals(it.toString(), SettingsReturn.Action.NOTIFY, SettingsReturn.decide(before, it, "es-AR")) }
    }

    @Test
    fun theNotifyScriptDispatchesTheAgreedEvent() {
        assertEquals("window.dispatchEvent(new Event('lunaticdeck-native-settings'))", SettingsReturn.NOTIFY_SCRIPT)
    }
}
