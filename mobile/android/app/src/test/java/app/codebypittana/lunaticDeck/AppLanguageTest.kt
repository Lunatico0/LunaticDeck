package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AppLanguageTest {
    @Test
    fun anySpanishSystemLanguageIsSpanish() {
        listOf("es", "es-AR", "es_ES", "ES-mx", "es-419").forEach { assertEquals(it, "es", AppLanguage.fromSystem(it)) }
    }

    @Test
    fun everythingElseIsEnglish() {
        listOf("en", "en-US", "pt-BR", "de", "est", "e", "", "und").forEach { assertEquals(it, "en", AppLanguage.fromSystem(it)) }
    }

    @Test
    fun aStoredChoiceWinsOverTheSystem() {
        assertEquals("en", AppLanguage.effective("en", "es-AR"))
        assertEquals("es", AppLanguage.effective("es", "en-US"))
    }

    @Test
    fun withoutAStoredChoiceItFollowsTheSystem() {
        assertEquals("es", AppLanguage.effective(null, "es-AR"))
        assertEquals("en", AppLanguage.effective(null, "fr-FR"))
    }

    @Test
    fun anUnknownStoredChoiceIsIgnored() {
        assertEquals("es", AppLanguage.effective("fr", "es-AR"))
        assertNull(AppLanguage.choice("fr"))
        assertNull(AppLanguage.choice(null))
        assertEquals("en", AppLanguage.choice("en"))
    }
}
