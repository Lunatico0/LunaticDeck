package app.codebypittana.lunaticDeck

import org.junit.Assert.assertEquals
import org.junit.Test

class BackPolicyTest {
    @Test
    fun goesBackWhenThePageHasHistory() {
        assertEquals(BackPolicy.Action.GO_BACK, BackPolicy.decide(canGoBack = true, isDefaultHome = true))
        assertEquals(BackPolicy.Action.GO_BACK, BackPolicy.decide(canGoBack = true, isDefaultHome = false))
    }

    @Test
    fun staysWhenItIsTheLauncherInDockMode() {
        assertEquals(BackPolicy.Action.STAY, BackPolicy.decide(canGoBack = false, isDefaultHome = true))
    }

    @Test
    fun movesToTheBackWithoutClosingWhenItIsNotTheLauncher() {
        assertEquals(BackPolicy.Action.MOVE_TO_BACK, BackPolicy.decide(canGoBack = false, isDefaultHome = false))
    }
}
