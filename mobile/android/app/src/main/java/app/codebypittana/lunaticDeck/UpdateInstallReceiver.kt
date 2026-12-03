package app.codebypittana.lunaticDeck

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.util.Log

/**
 * Receives the PackageInstaller session status. Not exported: only our own PendingIntent, which the
 * system fills in for us, reaches it, so the confirmation intent it starts always comes from the
 * installer. The activity listens through [listener] while it is alive.
 */
class UpdateInstallReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != ACTION) return
        val status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)
        if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
            val confirm = confirmIntent(intent)
            if (confirm == null) {
                listener?.invoke(false)
                return
            }
            confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            try {
                context.startActivity(confirm)
            } catch (e: RuntimeException) {
                Log.w(TAG, "Could not show the install confirmation", e)
                listener?.invoke(false)
            }
            return
        }
        if (status != PackageInstaller.STATUS_SUCCESS) {
            Log.w(TAG, "Update install failed: $status ${intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE)}")
            listener?.invoke(false)
        }
        // On success the system replaces the app and restarts its process, so there is nothing to do.
    }

    @Suppress("DEPRECATION")
    private fun confirmIntent(intent: Intent): Intent? =
        if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.TIRAMISU) {
            intent.getParcelableExtra(Intent.EXTRA_INTENT, Intent::class.java)
        } else {
            intent.getParcelableExtra(Intent.EXTRA_INTENT)
        }

    companion object {
        const val ACTION = "app.codebypittana.lunaticDeck.UPDATE_INSTALL_STATUS"
        private const val TAG = "LunaticDeckUpdate"

        /** Called on the main thread with false when the install failed or was not confirmed. */
        @Volatile var listener: ((Boolean) -> Unit)? = null
    }
}
