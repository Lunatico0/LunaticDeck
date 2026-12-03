package app.codebypittana.lunaticDeck

import java.io.ByteArrayOutputStream
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL
import javax.net.ssl.HttpsURLConnection

/**
 * Reads `android.json` from the latest GitHub release and downloads the APK it names. Blocking: every
 * method runs off the main thread. Redirects are followed by hand so each hop passes
 * [UpdateUrlPolicy] again, and the APK is hashed while it downloads so nothing unverified is kept.
 */
class Updater(private val cacheDir: File, private val currentVersion: String) {
    sealed class Check {
        data class Newer(val manifest: UpdateManifest) : Check()
        data object UpToDate : Check()

        /** No network, a private repository, a missing release or a manifest that does not validate. */
        data object Failed : Check()
    }

    sealed class Download {
        data class Verified(val apk: File) : Download()
        data object Failed : Download()
        data object HashMismatch : Download()
    }

    fun check(): Check {
        val body = fetch(UpdateUrlPolicy.MANIFEST_URL) { readCapped(it, MAX_MANIFEST_BYTES) } ?: return Check.Failed
        val manifest = UpdateManifest.parse(body.toString(Charsets.UTF_8)) ?: return Check.Failed
        return if (SemVer.isNewer(manifest.version, currentVersion)) Check.Newer(manifest) else Check.UpToDate
    }

    fun download(manifest: UpdateManifest): Download {
        val apk = File(cacheDir, APK_NAME)
        apk.delete()
        val digest = Sha256.newDigest()
        val written = fetch(manifest.url) { input ->
            FileOutputStream(apk).use { output ->
                val buffer = ByteArray(BUFFER)
                var total = 0L
                while (true) {
                    val read = input.read(buffer)
                    if (read < 0) break
                    total += read
                    if (total > MAX_APK_BYTES) throw IOException("The APK is larger than allowed")
                    digest.update(buffer, 0, read)
                    output.write(buffer, 0, read)
                }
                output.fd.sync()
                total
            }
        }
        if (written == null || written == 0L) {
            apk.delete()
            return Download.Failed
        }
        if (!Sha256.matches(digest.digest(), manifest.sha256)) {
            apk.delete()
            return Download.HashMismatch
        }
        return Download.Verified(apk)
    }

    fun discardDownload() {
        File(cacheDir, APK_NAME).delete()
    }

    /** Follows up to [UpdateUrlPolicy.MAX_REDIRECTS] checked redirects and reads a 200 body, or null. */
    private fun <T> fetch(startUrl: String, read: (InputStream) -> T): T? {
        var url = startUrl
        repeat(UpdateUrlPolicy.MAX_REDIRECTS + 1) {
            if (!UpdateUrlPolicy.isAllowed(url)) return null
            var connection: HttpsURLConnection? = null
            try {
                connection = URL(url).openConnection() as? HttpsURLConnection ?: return null
                connection.instanceFollowRedirects = false
                connection.connectTimeout = CONNECT_TIMEOUT_MS
                connection.readTimeout = READ_TIMEOUT_MS
                connection.useCaches = false
                connection.setRequestProperty("User-Agent", "LunaticDeck-Android/$currentVersion")
                when (connection.responseCode) {
                    HttpURLConnection.HTTP_OK -> return connection.inputStream.use(read)
                    in REDIRECTS -> url = UpdateUrlPolicy.redirectTarget(url, connection.getHeaderField("Location")) ?: return null
                    else -> return null
                }
            } catch (_: IOException) {
                return null
            } catch (_: SecurityException) {
                return null
            } finally {
                connection?.disconnect()
            }
        }
        return null
    }

    private fun readCapped(input: InputStream, max: Int): ByteArray {
        val out = ByteArrayOutputStream()
        val buffer = ByteArray(BUFFER)
        while (true) {
            val read = input.read(buffer)
            if (read < 0) break
            if (out.size() + read > max) throw IOException("The manifest is larger than allowed")
            out.write(buffer, 0, read)
        }
        return out.toByteArray()
    }

    private companion object {
        const val APK_NAME = "update.apk"
        const val MAX_MANIFEST_BYTES = 16 * 1024
        const val MAX_APK_BYTES = 64L * 1024 * 1024
        const val BUFFER = 64 * 1024
        const val CONNECT_TIMEOUT_MS = 10_000
        const val READ_TIMEOUT_MS = 20_000
        val REDIRECTS = setOf(301, 302, 303, 307, 308)
    }
}
