package app.codebypittana.lunaticDeck

/**
 * Plain `major.minor.patch` versions, as versionName and android.json use them. A leading `v` is
 * allowed because release tags carry one; anything else (pre-release suffixes, leading zeros, more or
 * fewer parts) is refused, so a malformed manifest never looks newer.
 */
object SemVer {
    private val SHAPE = Regex("^v?(0|[1-9][0-9]{0,8})\\.(0|[1-9][0-9]{0,8})\\.(0|[1-9][0-9]{0,8})$")

    fun parse(text: String): IntArray? {
        val match = SHAPE.matchEntire(text) ?: return null
        return IntArray(3) { match.groupValues[it + 1].toInt() }
    }

    /** True only when both parse and [candidate] is strictly greater than [current]. */
    fun isNewer(candidate: String, current: String): Boolean {
        val a = parse(candidate) ?: return false
        val b = parse(current) ?: return false
        for (i in 0 until 3) {
            if (a[i] != b[i]) return a[i] > b[i]
        }
        return false
    }
}
