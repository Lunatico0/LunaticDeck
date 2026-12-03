package app.codebypittana.lunaticDeck

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class UpdateScheduleTest {
    private val day = 24L * 60 * 60 * 1000
    private val now = 1_800_000_000_000L

    @Test
    fun theFirstCheckIsDue() {
        assertTrue(UpdateSchedule.isDue(null, now))
    }

    @Test
    fun notAgainWithinADay() {
        assertFalse(UpdateSchedule.isDue(now - day + 1, now))
        assertFalse(UpdateSchedule.isDue(now, now))
    }

    @Test
    fun dueOnceADayHasPassed() {
        assertTrue(UpdateSchedule.isDue(now - day, now))
        assertTrue(UpdateSchedule.isDue(now - 3 * day, now))
    }

    @Test
    fun aCheckFromTheFutureMeansTheClockMovedBackSoItIsDue() {
        assertTrue(UpdateSchedule.isDue(now + 60_000, now))
    }
}
