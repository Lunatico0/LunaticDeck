package app.codebypittana.lunaticDeck

/**
 * Reads a string resource. Android's getString(id, vararg) always runs String.format, so a string
 * that keeps a placeholder for the page to fill (like "%1$d found") throws when no argument is
 * passed. Without arguments the raw string is returned.
 */
object ResourceText {
    fun resolve(
        id: Int,
        args: Array<out Any>,
        plain: (Int) -> String,
        formatted: (Int, Array<out Any>) -> String,
    ): String = if (args.isEmpty()) plain(id) else formatted(id, args)
}
