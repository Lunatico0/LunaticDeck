package app.codebypittana.lunaticDeck

import java.util.Locale

/**
 * The JSON the Find PCs page reads. Written by hand because the platform's org.json is not available
 * to JVM unit tests, and the output is injected into evaluateJavascript, so the JavaScript line
 * separators are escaped too.
 */
object DiscoverJson {
    fun quote(text: String): String {
        val out = StringBuilder(text.length + 2).append('"')
        for (ch in text) {
            when {
                ch == '"' -> out.append("\\\"")
                ch == '\\' -> out.append("\\\\")
                ch == '\n' -> out.append("\\n")
                ch == '\r' -> out.append("\\r")
                ch == '\t' -> out.append("\\t")
                ch < ' ' || ch == '\u2028' || ch == '\u2029' -> out.append(String.format(Locale.ROOT, "\\u%04x", ch.code))
                else -> out.append(ch)
            }
        }
        return out.append('"').toString()
    }

    fun pcs(list: List<Pc>, paired: Pc?): String = list.joinToString(",", "[", "]") { pc ->
        val isPaired = paired != null && pc.key == paired.key
        "{\"key\":${quote(pc.key)},\"name\":${quote(pc.name)},\"host\":${quote(pc.host)},\"port\":${pc.port},\"paired\":$isPaired}"
    }

    fun strings(values: Map<String, String>): String =
        values.entries.joinToString(",", "{", "}") { (key, value) -> "${quote(key)}:${quote(value)}" }

    /** A flat object of strings, integers and booleans, such as the Settings page state. */
    fun values(values: Map<String, Any>): String =
        values.entries.joinToString(",", "{", "}") { (key, value) ->
            val json = when (value) {
                is Boolean, is Int, is Long -> value.toString()
                else -> quote(value.toString())
            }
            "${quote(key)}:$json"
        }
}
