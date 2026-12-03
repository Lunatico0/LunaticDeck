package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream

class Sha256Test {
    /** SHA-256 of the ASCII text "abc", from FIPS 180-2. */
    private val abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"

    @Test
    fun hashesAStream() {
        assertEquals(abc, Sha256.hex(Sha256.of(ByteArrayInputStream("abc".toByteArray()))))
    }

    @Test
    fun matchesTheExpectedHashIgnoringCase() {
        val digest = Sha256.of(ByteArrayInputStream("abc".toByteArray()))
        assertTrue(Sha256.matches(digest, abc))
        assertTrue(Sha256.matches(digest, abc.uppercase()))
    }

    @Test
    fun aChangedFileDoesNotMatch() {
        val digest = Sha256.of(ByteArrayInputStream("abd".toByteArray()))
        assertFalse(Sha256.matches(digest, abc))
    }

    @Test
    fun aMalformedExpectedHashNeverMatches() {
        val digest = Sha256.of(ByteArrayInputStream("abc".toByteArray()))
        assertFalse(Sha256.matches(digest, ""))
        assertFalse(Sha256.matches(digest, abc.dropLast(2)))
        assertFalse(Sha256.matches(digest, abc + "00"))
        assertFalse(Sha256.matches(digest, "z" + abc.drop(1)))
    }

    @Test
    fun checksTheHexShape() {
        assertTrue(Sha256.isHex(abc))
        assertFalse(Sha256.isHex(abc.dropLast(1)))
        assertFalse(Sha256.isHex(" $abc"))
    }
}
