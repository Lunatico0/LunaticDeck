package app.codebypittana.lunaticDeck

/** The automatic update check runs at most once every 24 hours. */
object UpdateSchedule {
    const val INTERVAL_MS = 24L * 60 * 60 * 1000

    /** A check stamped in the future means the clock moved back, so it does not block a new one. */
    fun isDue(lastCheckMs: Long?, nowMs: Long): Boolean {
        if (lastCheckMs == null || lastCheckMs > nowMs) return true
        return nowMs - lastCheckMs >= INTERVAL_MS
    }
}
