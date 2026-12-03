package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class UpdateUrlPolicyTest {
    @Test
    fun theManifestUrlIsAllowed() {
        assertTrue(UpdateUrlPolicy.isAllowed(UpdateUrlPolicy.MANIFEST_URL))
    }

    @Test
    fun followsGithubsCurrentReleaseAssetHost() {
        assertTrue(UpdateUrlPolicy.isAllowed("https://release-assets.githubusercontent.com/github-production-release-asset/1?sp=r"))
        assertEquals(
            "https://release-assets.githubusercontent.com/asset?sig=1",
            UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", "https://release-assets.githubusercontent.com/asset?sig=1"),
        )
    }

    @Test
    fun allowsHttpsOnGithubAndItsDownloadHost() {
        assertTrue(UpdateUrlPolicy.isAllowed("https://github.com/Lunatico0/LunaticDeck/releases/download/v0.2.0/app.apk"))
        assertTrue(UpdateUrlPolicy.isAllowed("https://objects.githubusercontent.com/github-production-release-asset/1?x=y"))
        assertTrue(UpdateUrlPolicy.isAllowed("HTTPS://GitHub.com/a.apk"))
        assertTrue(UpdateUrlPolicy.isAllowed("https://github.com:443/a.apk"))
    }

    @Test
    fun refusesPlainHttpAndOtherSchemes() {
        listOf("http://github.com/a.apk", "ftp://github.com/a.apk", "file:///sdcard/a.apk", "content://x/a.apk", "javascript:alert(1)")
            .forEach { assertFalse(it, UpdateUrlPolicy.isAllowed(it)) }
    }

    @Test
    fun refusesOtherHostsEvenWhenTheyLookAlike() {
        listOf(
            "https://github.com.evil.com/a.apk", "https://evilgithub.com/a.apk", "https://raw.githubusercontent.com/a.apk",
            "https://api.github.com/a.apk", "https://github.com@evil.com/a.apk", "https://evil.com@github.com/a.apk",
            "https://github.com:8443/a.apk", "https://192.168.0.24/a.apk", "", "not a url", "//github.com/a.apk",
        ).forEach { assertFalse(it, UpdateUrlPolicy.isAllowed(it)) }
        assertFalse(UpdateUrlPolicy.isAllowed(null))
    }

    @Test
    fun followsAnAbsoluteRedirectToAnAllowedHost() {
        assertEquals(
            "https://objects.githubusercontent.com/asset?sig=1",
            UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", "https://objects.githubusercontent.com/asset?sig=1"),
        )
    }

    @Test
    fun resolvesARelativeRedirectAgainstTheCurrentUrl() {
        assertEquals(
            "https://github.com/Lunatico0/LunaticDeck/releases/download/v0.2.0/android.json",
            UpdateUrlPolicy.redirectTarget(
                "https://github.com/Lunatico0/LunaticDeck/releases/latest/download/android.json",
                "/Lunatico0/LunaticDeck/releases/download/v0.2.0/android.json",
            ),
        )
    }

    @Test
    fun refusesARedirectThatLeavesTheAllowedHostsOrHttps() {
        assertNull(UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", "https://evil.com/a.apk"))
        assertNull(UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", "http://objects.githubusercontent.com/a.apk"))
        assertNull(UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", "//evil.com/a.apk"))
        assertNull(UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", null))
        assertNull(UpdateUrlPolicy.redirectTarget("https://github.com/a.apk", ""))
        assertNull(UpdateUrlPolicy.redirectTarget("https://evil.com/a.apk", "/a.apk"))
    }

    @Test
    fun capsTheNumberOfRedirects() {
        assertTrue(UpdateUrlPolicy.MAX_REDIRECTS in 1..10)
    }
}
