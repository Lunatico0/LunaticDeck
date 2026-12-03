package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class NativeBridgeTest {
    private class FakeShell(
        var allowed: Boolean = true,
        var settings: AppSettings = AppSettings(),
        var pc: Pc? = null,
        var systemTag: String = "es-AR",
    ) : NativeBridge.Shell {
        val vibrations = mutableListOf<Long>()
        var settingsOpened = 0

        override fun runIfBridgeAllowed(action: () -> Unit) {
            if (allowed) action()
        }

        override fun bridgeAllowedNow(): Boolean = allowed
        override fun vibrate(ms: Long) {
            vibrations += ms
        }

        override fun setDimmed(dimmed: Boolean) = Unit
        override fun switchHost() = Unit
        override fun openSettings() {
            settingsOpened++
        }

        override fun currentSettings(): AppSettings = settings
        override fun pairedPc(): Pc? = pc
        override fun systemLanguageTag(): String = systemTag
    }

    @Test
    fun answersTheStoredSettingsToThePairedPc() {
        val shell = FakeShell(
            settings = AppSettings(dimAfterSeconds = 900, screensaver = false, language = AppLanguage.EN),
            pc = Pc("PC-ESCRITORIO", "192.168.0.24", 8193),
        )
        val bridge = NativeBridge(shell)
        assertEquals(900, bridge.dimAfterSeconds())
        assertEquals(false, bridge.screensaverEnabled())
        assertEquals("en", bridge.language())
        assertEquals("PC-ESCRITORIO", bridge.pcName())
    }

    @Test
    fun aPcTypedByHandHasNoName() {
        val bridge = NativeBridge(FakeShell(pc = Pc("192.168.0.24", "192.168.0.24", 8193)))
        assertEquals("", bridge.pcName())
    }

    @Test
    fun withoutAStoredLanguageItFollowsTheSystem() {
        assertEquals("es", NativeBridge(FakeShell(systemTag = "es-AR")).language())
        assertEquals("en", NativeBridge(FakeShell(systemTag = "pt-BR")).language())
    }

    @Test
    fun anyOtherPageGetsTheDefaultsAndNothingStored() {
        val shell = FakeShell(
            allowed = false,
            settings = AppSettings(dimAfterSeconds = 60, screensaver = false, language = AppLanguage.EN),
            pc = Pc("PC-ESCRITORIO", "192.168.0.24", 8193),
            systemTag = "es-AR",
        )
        val bridge = NativeBridge(shell)
        assertEquals(300, bridge.dimAfterSeconds())
        assertEquals(true, bridge.screensaverEnabled())
        assertEquals("es", bridge.language())
        assertEquals("", bridge.pcName())
        assertEquals("", bridge.appVersion())
    }

    @Test
    fun vibratesOnlyWhileTheSettingIsOn() {
        val shell = FakeShell()
        val bridge = NativeBridge(shell)
        bridge.vibrate(15.0)
        shell.settings = AppSettings(vibration = false)
        bridge.vibrate(15.0)
        assertEquals(listOf(15L), shell.vibrations)
    }

    @Test
    fun opensSettingsOnlyFromAnAllowedPage() {
        val shell = FakeShell()
        val bridge = NativeBridge(shell)
        bridge.openSettings()
        shell.allowed = false
        bridge.openSettings()
        assertEquals(1, shell.settingsOpened)
    }

    @Test
    fun theRestGettersNeverThrow() {
        val shell = object : NativeBridge.Shell by FakeShell() {
            override fun currentSettings(): AppSettings = throw IllegalStateException("not ready")
        }
        val bridge = NativeBridge(shell)
        assertEquals(300, bridge.dimAfterSeconds())
        assertTrue(bridge.screensaverEnabled())
    }
}
