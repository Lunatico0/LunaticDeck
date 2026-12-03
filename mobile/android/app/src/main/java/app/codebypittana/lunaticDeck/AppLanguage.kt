package app.codebypittana.lunaticDeck

/** The app speaks Spanish or English. Without a stored choice it follows the system: es* is Spanish. */
object AppLanguage {
    const val ES = "es"
    const val EN = "en"

    /** [systemTag] is a BCP 47 tag or a bare language code, such as `es-AR` or `en`. */
    fun fromSystem(systemTag: String): String {
        val language = systemTag.substringBefore('-').substringBefore('_')
        return if (language.equals(ES, ignoreCase = true)) ES else EN
    }

    /** A stored choice when it is one the app knows, otherwise null (follow the system). */
    fun choice(stored: String?): String? = stored?.takeIf { it == ES || it == EN }

    fun effective(stored: String?, systemTag: String): String = choice(stored) ?: fromSystem(systemTag)
}
