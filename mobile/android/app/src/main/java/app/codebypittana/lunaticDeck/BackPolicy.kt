package app.codebypittana.lunaticDeck

/**
 * What Back does. With history, the page goes back. Without it, the app never closes: as the launcher
 * (dock mode) there is nothing behind it to go to, so Back does nothing; otherwise the task moves to the
 * back and the deck stays loaded, as Android 12 and later do for a root activity.
 */
object BackPolicy {
    enum class Action { GO_BACK, STAY, MOVE_TO_BACK }

    fun decide(canGoBack: Boolean, isDefaultHome: Boolean): Action = when {
        canGoBack -> Action.GO_BACK
        isDefaultHome -> Action.STAY
        else -> Action.MOVE_TO_BACK
    }
}
