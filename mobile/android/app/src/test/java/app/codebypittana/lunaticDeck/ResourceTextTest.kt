package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class ResourceTextTest {
    private val raw = mapOf(1 to "%1\$d found", 2 to "Back to the list")

    // Same as Android's Resources.getString(id, vararg): it always formats.
    private val formatted = { id: Int, args: Array<out Any> -> String.format(raw.getValue(id), *args) }
    private val plain = { id: Int -> raw.getValue(id) }

    @Test
    fun keepsThePlaceholderWhenNoArgumentIsPassed() {
        assertEquals("%1\$d found", ResourceText.resolve(1, emptyArray(), plain, formatted))
    }

    @Test
    fun formatsWhenArgumentsArePassed() {
        assertEquals("3 found", ResourceText.resolve(1, arrayOf(3), plain, formatted))
    }

    @Test
    fun readsAPlainString() {
        assertEquals("Back to the list", ResourceText.resolve(2, emptyArray(), plain, formatted))
    }
}
