package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class ManualEntryTest {
    private fun valid(host: String, port: Int) = ManualEntryResult.Valid(Pc(host, host, port))
    private fun invalid(error: ManualEntryError) = ManualEntryResult.Invalid(error)

    @Test
    fun parsesAnAddressAndAPort() {
        assertEquals(valid("192.168.0.24", 8193), ManualEntry.parse("192.168.0.24", "8193"))
    }

    @Test
    fun trimsSpacesAroundBothFields() {
        assertEquals(valid("192.168.0.24", 7193), ManualEntry.parse("  192.168.0.24 ", " 7193 "))
    }

    @Test
    fun takesThePortFromTheAddressWhenThePortFieldIsEmpty() {
        assertEquals(valid("192.168.0.24", 7193), ManualEntry.parse("192.168.0.24:7193", ""))
    }

    @Test
    fun usesTheDefaultPortWhenNoneIsGiven() {
        assertEquals(valid("192.168.0.24", ManualEntry.DEFAULT_PORT), ManualEntry.parse("192.168.0.24", ""))
    }

    @Test
    fun acceptsAPastedUrl() {
        assertEquals(valid("192.168.0.24", 7193), ManualEntry.parse("http://192.168.0.24:7193/", ""))
    }

    @Test
    fun acceptsALocalNameAndLowercasesIt() {
        assertEquals(valid("pc-escritorio.local", 8193), ManualEntry.parse("PC-Escritorio.local", "8193"))
    }

    @Test
    fun reportsAnInvalidAddress() {
        assertEquals(invalid(ManualEntryError.ADDRESS_INVALID), ManualEntry.parse("", "8193"))
        assertEquals(invalid(ManualEntryError.ADDRESS_INVALID), ManualEntry.parse("192.168.0", "8193"))
        assertEquals(invalid(ManualEntryError.ADDRESS_INVALID), ManualEntry.parse("192.168.0.300", "8193"))
        assertEquals(invalid(ManualEntryError.ADDRESS_INVALID), ManualEntry.parse("https://192.168.0.24", "8193"))
    }

    @Test
    fun reportsAnAddressOutsideTheLocalNetwork() {
        assertEquals(invalid(ManualEntryError.ADDRESS_NOT_LOCAL), ManualEntry.parse("8.8.8.8", "8193"))
        assertEquals(invalid(ManualEntryError.ADDRESS_NOT_LOCAL), ManualEntry.parse("example.com", "8193"))
    }

    @Test
    fun reportsAnInvalidPort() {
        listOf("0", "65536", "-1", "abc", "81 93", "8193.5").forEach {
            assertEquals(it, invalid(ManualEntryError.PORT_INVALID), ManualEntry.parse("192.168.0.24", it))
        }
        assertEquals(invalid(ManualEntryError.PORT_INVALID), ManualEntry.parse("192.168.0.24:99999", ""))
    }

    @Test
    fun theAddressErrorWinsOverThePortError() {
        assertEquals(invalid(ManualEntryError.ADDRESS_INVALID), ManualEntry.parse("nope", "0"))
    }
}
