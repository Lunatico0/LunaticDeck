package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class BackoffTest {
    @Test
    fun startsShortAndDoubles() {
        assertEquals(Backoff.FIRST_MS, Backoff.delayMs(0))
        assertEquals(Backoff.FIRST_MS * 2, Backoff.delayMs(1))
        assertEquals(Backoff.FIRST_MS * 4, Backoff.delayMs(2))
    }

    @Test
    fun stopsGrowingAtTheCap() {
        assertEquals(Backoff.MAX_MS, Backoff.delayMs(20))
        assertEquals(Backoff.MAX_MS, Backoff.delayMs(Int.MAX_VALUE))
    }

    @Test
    fun neverShrinksNorPassesTheCapOnTheWay() {
        var previous = 0L
        for (attempt in 0..40) {
            val delay = Backoff.delayMs(attempt)
            assertTrue("attempt $attempt", delay in previous..Backoff.MAX_MS)
            previous = delay
        }
    }

    @Test
    fun aNegativeAttemptIsTheFirstOne() {
        assertEquals(Backoff.FIRST_MS, Backoff.delayMs(-3))
    }
}
