package app.codebypittana.lunaticDeck

/**
 * The `android.json` published with each release: `{"version":"x.y.z","url":"https://...apk","sha256":"hex"}`.
 * Parsed by hand because the platform's org.json is not available to JVM unit tests. Only a flat
 * object is accepted; extra string, number, boolean or null fields are ignored.
 */
data class UpdateManifest(val version: String, val url: String, val sha256: String) {
    companion object {
        fun parse(json: String): UpdateManifest? {
            val fields = FlatJson.parseObject(json) ?: return null
            val version = fields["version"] ?: return null
            val url = fields["url"] ?: return null
            val sha256 = fields["sha256"] ?: return null
            if (SemVer.parse(version) == null) return null
            if (!UpdateUrlPolicy.isAllowed(url)) return null
            if (!Sha256.isHex(sha256)) return null
            return UpdateManifest(version, url, sha256.lowercase())
        }
    }
}

/** A minimal reader for one flat JSON object. Returns only the string values. */
internal object FlatJson {
    fun parseObject(text: String): Map<String, String>? = try {
        Reader(text).readObject()
    } catch (_: IllegalStateException) {
        null
    }

    private class Reader(private val text: String) {
        private var at = 0

        fun readObject(): Map<String, String> {
            val out = LinkedHashMap<String, String>()
            skipSpace()
            expect('{')
            skipSpace()
            if (peek() == '}') {
                at++
            } else {
                while (true) {
                    skipSpace()
                    val key = readString()
                    skipSpace()
                    expect(':')
                    skipSpace()
                    readValue()?.let { out[key] = it }
                    skipSpace()
                    when (next()) {
                        ',' -> continue
                        '}' -> break
                        else -> fail()
                    }
                }
            }
            skipSpace()
            if (at != text.length) fail()
            return out
        }

        /** A string value, or null for a number, boolean or null. Objects and arrays are refused. */
        private fun readValue(): String? = when (peek()) {
            '"' -> readString()
            't' -> { literal("true"); null }
            'f' -> { literal("false"); null }
            'n' -> { literal("null"); null }
            else -> { readNumber(); null }
        }

        private fun readString(): String {
            expect('"')
            val out = StringBuilder()
            while (true) {
                val ch = next()
                when {
                    ch == '"' -> return out.toString()
                    ch == '\\' -> out.append(readEscape())
                    ch < ' ' -> fail()
                    else -> out.append(ch)
                }
            }
        }

        private fun readEscape(): Char = when (next()) {
            '"' -> '"'
            '\\' -> '\\'
            '/' -> '/'
            'b' -> '\b'
            'f' -> '\u000c'
            'n' -> '\n'
            'r' -> '\r'
            't' -> '\t'
            'u' -> {
                if (at + 4 > text.length) fail()
                val code = text.substring(at, at + 4).toIntOrNull(16) ?: fail()
                at += 4
                code.toChar()
            }
            else -> fail()
        }

        private fun readNumber() {
            val start = at
            while (at < text.length && text[at] in "+-0123456789.eE") at++
            if (start == at || text.substring(start, at).toDoubleOrNull() == null) fail()
        }

        private fun literal(word: String) {
            if (!text.startsWith(word, at)) fail()
            at += word.length
        }

        private fun skipSpace() {
            while (at < text.length && text[at] in " \t\r\n") at++
        }

        private fun peek(): Char = if (at < text.length) text[at] else fail()

        private fun next(): Char = if (at < text.length) text[at++] else fail()

        private fun expect(ch: Char) {
            if (next() != ch) fail()
        }

        private fun fail(): Nothing = throw IllegalStateException("Not a flat JSON object")
    }
}
