package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class BridgeLimitsTest {
    @Test
    fun keepsAShortVibration() {
        assertEquals(15L, BridgeLimits.vibrationMs(15.0))
        assertEquals(15L, BridgeLimits.vibrationMs(15.7))
    }

    @Test
    fun capsALongVibration() {
        assertEquals(BridgeLimits.MAX_VIBRATION_MS, BridgeLimits.vibrationMs(5000.0))
        assertEquals(BridgeLimits.MAX_VIBRATION_MS, BridgeLimits.vibrationMs(Double.POSITIVE_INFINITY))
    }

    @Test
    fun aFractionOfAMillisecondStillVibrates() {
        assertEquals(1L, BridgeLimits.vibrationMs(0.4))
    }

    @Test
    fun ignoresZeroNegativeAndNotANumber() {
        assertNull(BridgeLimits.vibrationMs(0.0))
        assertNull(BridgeLimits.vibrationMs(-20.0))
        assertNull(BridgeLimits.vibrationMs(Double.NaN))
    }

    @Test
    fun vibratesOnlyWhenTheSettingIsOn() {
        assertEquals(15L, BridgeLimits.vibrationMs(15.0, enabled = true))
        assertNull(BridgeLimits.vibrationMs(15.0, enabled = false))
        assertNull(BridgeLimits.vibrationMs(0.0, enabled = true))
    }

    @Test
    fun dimsTheWindowAndRestoresTheSliderBrightness() {
        assertEquals(BridgeLimits.DIMMED_BRIGHTNESS, BridgeLimits.windowBrightness(true, 70), 0f)
        assertEquals(0.7f, BridgeLimits.windowBrightness(false, 70), 0.0001f)
        assertEquals(1f, BridgeLimits.windowBrightness(false, 100), 0f)
    }

    @Test
    fun theRestoredBrightnessNeverGoesBelowTheSliderMinimum() {
        assertEquals(AppSettings.MIN_BRIGHTNESS / 100f, BridgeLimits.windowBrightness(false, 0), 0.0001f)
        assertEquals(1f, BridgeLimits.windowBrightness(false, 400), 0f)
    }
}
