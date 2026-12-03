package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class DiscoverJsonTest {
    @Test
    fun quotesPlainText() {
        assertEquals("\"PC-ESCRITORIO\"", DiscoverJson.quote("PC-ESCRITORIO"))
    }

    @Test
    fun escapesQuotesBackslashesAndControlCharacters() {
        assertEquals("\"a\\\"b\\\\c\\nd\\u0001\"", DiscoverJson.quote("a\"b\\c\nd\u0001"))
    }

    @Test
    fun writesAnObjectOfStringsNumbersAndBooleans() {
        assertEquals(
            "{\"name\":\"PC \\\"A\\\"\",\"dim\":300,\"on\":true,\"off\":false}",
            DiscoverJson.values(linkedMapOf("name" to "PC \"A\"", "dim" to 300, "on" to true, "off" to false)),
        )
    }

    @Test
    fun escapesTheJavascriptLineSeparators() {
        assertEquals("\"a\\u2028b\\u2029c\"", DiscoverJson.quote("a\u2028b\u2029c"))
    }

    @Test
    fun keepsNonAsciiText() {
        assertEquals("\"Ñandú\"", DiscoverJson.quote("Ñandú"))
    }

    @Test
    fun encodesTheListOfPcs() {
        val json = DiscoverJson.pcs(listOf(Pc("PC \"1\"", "192.168.0.24", 8193), Pc("B", "10.0.0.2", 7193)), null)
        assertEquals(
            "[{\"key\":\"192.168.0.24:8193\",\"name\":\"PC \\\"1\\\"\",\"host\":\"192.168.0.24\",\"port\":8193,\"paired\":false}," +
                "{\"key\":\"10.0.0.2:7193\",\"name\":\"B\",\"host\":\"10.0.0.2\",\"port\":7193,\"paired\":false}]",
            json,
        )
        assertEquals("[]", DiscoverJson.pcs(emptyList(), null))
    }

    @Test
    fun marksOnlyThePcWithTheSavedKeyAsPaired() {
        val saved = Pc("PC 1", "192.168.0.24", 8193)
        val json = DiscoverJson.pcs(listOf(Pc("Renamed", "192.168.0.24", 8193), Pc("B", "10.0.0.2", 7193)), saved)
        assertEquals(
            "[{\"key\":\"192.168.0.24:8193\",\"name\":\"Renamed\",\"host\":\"192.168.0.24\",\"port\":8193,\"paired\":true}," +
                "{\"key\":\"10.0.0.2:7193\",\"name\":\"B\",\"host\":\"10.0.0.2\",\"port\":7193,\"paired\":false}]",
            json,
        )
    }

    @Test
    fun encodesTheStrings() {
        assertEquals("{\"a\":\"x\",\"b\":\"y\\\"\"}", DiscoverJson.strings(linkedMapOf("a" to "x", "b" to "y\"")))
    }
}
