package app.codebypittana.lunaticDeck

/**
 * When the native offline screen takes over: only for a deck load the shell itself started (app open,
 * a PC just chosen, a reload after Settings) that failed before the deck ever showed. Once the deck is
 * open, a dropped host is the web client's to handle.
 */
object OfflinePolicy {
    fun showOffline(isMainFrame: Boolean, url: String?, pc: Pc?, awaitingDeck: Boolean): Boolean =
        isMainFrame && awaitingDeck && OriginPolicy.isPairedPcPage(url, pc)
}
