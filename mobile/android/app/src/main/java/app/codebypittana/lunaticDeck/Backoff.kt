package app.codebypittana.lunaticDeck

/** How long the offline screen waits before asking the PC again: doubles from 2 s up to 1 min. */
object Backoff {
    const val FIRST_MS = 2_000L
    const val MAX_MS = 60_000L

    fun delayMs(attempt: Int): Long {
        var delay = FIRST_MS
        repeat(attempt.coerceIn(0, 32)) {
            delay *= 2
            if (delay >= MAX_MS) return MAX_MS
        }
        return delay
    }
}
