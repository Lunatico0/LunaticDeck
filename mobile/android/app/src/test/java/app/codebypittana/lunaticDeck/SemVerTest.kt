package app.codebypittana.lunaticDeck

import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SemVerTest {
    @Test
    fun aHigherPartIsNewer() {
        assertTrue(SemVer.isNewer("0.1.1", "0.1.0"))
        assertTrue(SemVer.isNewer("0.2.0", "0.1.9"))
        assertTrue(SemVer.isNewer("1.0.0", "0.99.99"))
    }

    @Test
    fun comparesNumbersNotText() {
        assertTrue(SemVer.isNewer("0.10.0", "0.9.0"))
        assertFalse(SemVer.isNewer("0.9.0", "0.10.0"))
    }

    @Test
    fun theSameOrAnOlderVersionIsNotNewer() {
        assertFalse(SemVer.isNewer("0.1.0", "0.1.0"))
        assertFalse(SemVer.isNewer("0.0.9", "0.1.0"))
    }

    @Test
    fun acceptsALeadingV() {
        assertTrue(SemVer.isNewer("v0.2.0", "0.1.0"))
    }

    @Test
    fun anythingThatIsNotXyzIsNeverNewer() {
        listOf("", "1", "1.2", "1.2.3.4", "1.2.x", "01.2.3", "1.2.3-beta", " 1.2.3", "-1.2.3", "99999999999.0.0").forEach {
            assertNull(it, SemVer.parse(it))
            assertFalse(it, SemVer.isNewer(it, "0.1.0"))
        }
        assertFalse(SemVer.isNewer("0.2.0", "not a version"))
    }
}
