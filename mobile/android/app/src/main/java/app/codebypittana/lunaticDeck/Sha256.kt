package app.codebypittana.lunaticDeck

import java.io.InputStream
import java.security.MessageDigest
import java.util.Locale

/** Hashes the downloaded APK and checks it against the manifest before anything is installed. */
object Sha256 {
    private val HEX = Regex("^[0-9a-fA-F]{64}$")
    private const val BUFFER = 64 * 1024

    fun isHex(text: String): Boolean = HEX.matches(text)

    fun newDigest(): MessageDigest = MessageDigest.getInstance("SHA-256")

    fun of(input: InputStream): ByteArray {
        val digest = newDigest()
        val buffer = ByteArray(BUFFER)
        while (true) {
            val read = input.read(buffer)
            if (read < 0) break
            digest.update(buffer, 0, read)
        }
        return digest.digest()
    }

    fun hex(bytes: ByteArray): String = bytes.joinToString("") { String.format(Locale.ROOT, "%02x", it.toInt() and 0xff) }

    /** Constant time, and false for anything that is not 64 hex digits. */
    fun matches(digest: ByteArray, expectedHex: String): Boolean {
        if (!isHex(expectedHex)) return false
        val expected = ByteArray(expectedHex.length / 2) { expectedHex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
        return MessageDigest.isEqual(digest, expected)
    }
}
