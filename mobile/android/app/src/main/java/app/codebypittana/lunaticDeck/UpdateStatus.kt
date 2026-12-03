package app.codebypittana.lunaticDeck

/** Where the updater stands, as Settings shows it, and which button goes next to it. */
data class UpdateStatus(val phase: Phase, val version: String? = null) {
    enum class Phase { IDLE, CHECKING, UP_TO_DATE, AVAILABLE, CHECK_FAILED, DOWNLOADING, DOWNLOAD_FAILED, VERIFY_FAILED, CONFIRMING, INSTALL_FAILED }

    enum class Button { CHECK, INSTALL, NONE }

    val busy: Boolean get() = phase == Phase.CHECKING || phase == Phase.DOWNLOADING || phase == Phase.CONFIRMING

    /** A hash mismatch asks for a fresh check instead of downloading the same file again. */
    val button: Button get() = when (phase) {
        Phase.CHECKING, Phase.DOWNLOADING, Phase.CONFIRMING -> Button.NONE
        Phase.AVAILABLE, Phase.DOWNLOAD_FAILED, Phase.INSTALL_FAILED -> if (version != null) Button.INSTALL else Button.CHECK
        Phase.IDLE, Phase.UP_TO_DATE, Phase.CHECK_FAILED, Phase.VERIFY_FAILED -> Button.CHECK
    }

    companion object {
        /** What Settings shows before any check in this run: the newer version the automatic check found, if any. */
        fun initial(availableVersion: String?, currentVersion: String): UpdateStatus =
            if (availableVersion != null && SemVer.isNewer(availableVersion, currentVersion)) {
                UpdateStatus(Phase.AVAILABLE, availableVersion)
            } else {
                UpdateStatus(Phase.IDLE)
            }
    }
}
