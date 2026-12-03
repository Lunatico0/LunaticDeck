package app.codebypittana.lunaticDeck

/** Bounds on what the page may ask the bridge for. */
object BridgeLimits {
    /** A tap is a short buzz; anything longer is capped so a page cannot keep the motor running. */
    const val MAX_VIBRATION_MS = 100L

    /** Window brightness while the deck rests. Low but not zero, which some panels treat as off. */
    const val DIMMED_BRIGHTNESS = 0.05f

    /** The vibration length to use, or null to ignore the request. */
    fun vibrationMs(requested: Double): Long? {
        if (requested.isNaN() || requested <= 0.0) return null
        if (requested >= MAX_VIBRATION_MS) return MAX_VIBRATION_MS
        return requested.toLong().coerceAtLeast(1L)
    }

    /** Same as [vibrationMs], but nothing at all while "Vibrate on tap" is off in Settings. */
    fun vibrationMs(requested: Double, enabled: Boolean): Long? = if (enabled) vibrationMs(requested) else null

    /** Resting dims the window; otherwise it shows the Settings slider value, as a window override. */
    fun windowBrightness(dimmed: Boolean, sliderPercent: Int): Float =
        if (dimmed) DIMMED_BRIGHTNESS else AppSettings.brightness(sliderPercent) / 100f
}
