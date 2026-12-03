package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class UpdateManifestTest {
    private val hash = "a".repeat(64)
    private val url = "https://github.com/Lunatico0/LunaticDeck/releases/download/v0.2.0/LunaticDeck.apk"

    @Test
    fun readsAValidManifest() {
        val json = """{"version":"0.2.0","url":"$url","sha256":"$hash"}"""
        assertEquals(UpdateManifest("0.2.0", url, hash), UpdateManifest.parse(json))
    }

    @Test
    fun toleratesWhitespaceExtraFieldsAndUppercaseHash() {
        val json = """
            { "version" : "0.2.0", "notes": "Fixes \"x\" and é", "size": 123, "beta": false, "x": null,
              "url": "$url", "sha256": "${hash.uppercase()}" }
        """
        assertEquals(UpdateManifest("0.2.0", url, hash), UpdateManifest.parse(json))
    }

    @Test
    fun readsEscapedSlashesInTheUrl() {
        val escaped = url.replace("/", "\\/")
        assertEquals(url, UpdateManifest.parse("""{"version":"0.2.0","url":"$escaped","sha256":"$hash"}""")?.url)
    }

    @Test
    fun refusesAMissingOrInvalidField() {
        listOf(
            """{"url":"$url","sha256":"$hash"}""",
            """{"version":"0.2.0","sha256":"$hash"}""",
            """{"version":"0.2.0","url":"$url"}""",
            """{"version":"latest","url":"$url","sha256":"$hash"}""",
            """{"version":"0.2.0","url":"http://github.com/a.apk","sha256":"$hash"}""",
            """{"version":"0.2.0","url":"https://evil.com/a.apk","sha256":"$hash"}""",
            """{"version":"0.2.0","url":"$url","sha256":"${"a".repeat(63)}"}""",
            """{"version":"0.2.0","url":"$url","sha256":"${"g".repeat(64)}"}""",
            """{"version":0.2,"url":"$url","sha256":"$hash"}""",
        ).forEach { assertNull(it, UpdateManifest.parse(it)) }
    }

    @Test
    fun refusesSomethingThatIsNotAFlatJsonObject() {
        listOf(
            "", "null", "[]", "<html>Not Found</html>", """{"version":"0.2.0"""",
            """{"version":"0.2.0","url":"$url","sha256":"$hash"} trailing""",
            """{"version":"0.2.0","url":"$url","sha256":"$hash","nested":{"a":1}}""",
            """{"version":"0.2.0","url":"$url","sha256":"$hash","list":[1]}""",
        ).forEach { assertNull(it, UpdateManifest.parse(it)) }
    }
}
