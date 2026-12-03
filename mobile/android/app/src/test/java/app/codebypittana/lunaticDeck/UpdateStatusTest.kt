package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class UpdateStatusTest {
    @Test
    fun startsIdleWithoutAKnownNewerVersion() {
        assertEquals(UpdateStatus(UpdateStatus.Phase.IDLE), UpdateStatus.initial(null, "0.1.0"))
    }

    @Test
    fun startsWithTheNewerVersionTheAutomaticCheckFound() {
        assertEquals(UpdateStatus(UpdateStatus.Phase.AVAILABLE, "0.2.0"), UpdateStatus.initial("0.2.0", "0.1.0"))
    }

    @Test
    fun aStoredVersionThatIsAlreadyInstalledIsNotAnUpdate() {
        assertEquals(UpdateStatus(UpdateStatus.Phase.IDLE), UpdateStatus.initial("0.2.0", "0.2.0"))
        assertEquals(UpdateStatus(UpdateStatus.Phase.IDLE), UpdateStatus.initial("0.1.0", "0.2.0"))
    }

    @Test
    fun offersTheInstallOnlyWithAVersionToInstall() {
        assertEquals(UpdateStatus.Button.INSTALL, UpdateStatus(UpdateStatus.Phase.AVAILABLE, "0.2.0").button)
        assertEquals(UpdateStatus.Button.INSTALL, UpdateStatus(UpdateStatus.Phase.DOWNLOAD_FAILED, "0.2.0").button)
        assertEquals(UpdateStatus.Button.INSTALL, UpdateStatus(UpdateStatus.Phase.INSTALL_FAILED, "0.2.0").button)
        assertEquals(UpdateStatus.Button.CHECK, UpdateStatus(UpdateStatus.Phase.AVAILABLE, null).button)
    }

    @Test
    fun aHashMismatchAsksForAFreshCheck() {
        assertEquals(UpdateStatus.Button.CHECK, UpdateStatus(UpdateStatus.Phase.VERIFY_FAILED, "0.2.0").button)
    }

    @Test
    fun noButtonWhileWorking() {
        listOf(UpdateStatus.Phase.CHECKING, UpdateStatus.Phase.DOWNLOADING, UpdateStatus.Phase.CONFIRMING).forEach {
            val status = UpdateStatus(it, "0.2.0")
            assertEquals(it.name, UpdateStatus.Button.NONE, status.button)
            assertTrue(it.name, status.busy)
        }
    }

    @Test
    fun theCheckButtonOtherwise() {
        listOf(UpdateStatus.Phase.IDLE, UpdateStatus.Phase.UP_TO_DATE, UpdateStatus.Phase.CHECK_FAILED).forEach {
            val status = UpdateStatus(it)
            assertEquals(it.name, UpdateStatus.Button.CHECK, status.button)
            assertFalse(it.name, status.busy)
        }
    }
}
