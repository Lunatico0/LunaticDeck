package app.codebypittana.lunaticDeck

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.util.Log
import java.net.Inet4Address
import java.net.InetAddress

/**
 * Browses `_lunaticdeck._tcp` with NsdManager while Find PCs is on screen. Resolves one service at a
 * time, because resolveService refuses a second resolution while one is running before Android 14.
 * Every callback is moved to the main thread, where all state lives.
 */
class PcDiscovery(context: Context, private val onChange: (List<Pc>) -> Unit) {
    private val nsd: NsdManager? = context.getSystemService(NsdManager::class.java)
    private val main = Handler(Looper.getMainLooper())
    private val found = LinkedHashMap<String, Pc>()
    private val pending = ArrayDeque<NsdServiceInfo>()
    private var resolving = false
    private var listener: NsdManager.DiscoveryListener? = null

    val pcs: List<Pc> get() = found.values.distinctBy { it.key }

    fun start() {
        val manager = nsd ?: return
        if (listener != null) return
        val discovery = object : NsdManager.DiscoveryListener {
            override fun onDiscoveryStarted(serviceType: String) = Unit
            override fun onDiscoveryStopped(serviceType: String) = Unit

            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                Log.w(TAG, "Discovery failed to start: $errorCode")
                main.post { if (listener === this) listener = null }
            }

            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {
                Log.w(TAG, "Discovery failed to stop: $errorCode")
            }

            override fun onServiceFound(info: NsdServiceInfo) {
                main.post { if (listener === this) enqueue(info) }
            }

            override fun onServiceLost(info: NsdServiceInfo) {
                main.post { if (listener === this) lose(info.serviceName) }
            }
        }
        listener = discovery
        manager.discoverServices(DiscoveredService.SERVICE_TYPE, NsdManager.PROTOCOL_DNS_SD, discovery)
    }

    /** Stops browsing so nothing runs while the deck is open. The list starts over on the next start. */
    fun stop() {
        val discovery = listener ?: return
        listener = null
        pending.clear()
        found.clear()
        try {
            nsd?.stopServiceDiscovery(discovery)
        } catch (_: IllegalArgumentException) {
            // The listener was already unregistered by a failed start.
        }
    }

    private fun enqueue(info: NsdServiceInfo) {
        pending.addLast(info)
        resolveNext()
    }

    @Suppress("DEPRECATION")
    private fun resolveNext() {
        val manager = nsd ?: return
        if (resolving || listener == null) return
        val next = pending.removeFirstOrNull() ?: return
        resolving = true
        manager.resolveService(next, object : NsdManager.ResolveListener {
            override fun onResolveFailed(info: NsdServiceInfo, errorCode: Int) {
                Log.w(TAG, "Could not resolve ${info.serviceName}: $errorCode")
                main.post {
                    resolving = false
                    resolveNext()
                }
            }

            override fun onServiceResolved(info: NsdServiceInfo) {
                main.post {
                    resolving = false
                    if (listener != null) add(info)
                    resolveNext()
                }
            }
        })
    }

    private fun add(info: NsdServiceInfo) {
        val name = info.serviceName.orEmpty()
        val pc = DiscoveredService.toPc(name, ipv4Of(info), info.port, info.attributes.orEmpty()) ?: return
        found[name] = pc
        onChange(pcs)
    }

    private fun lose(serviceName: String?) {
        if (found.remove(serviceName.orEmpty()) != null) onChange(pcs)
    }

    private fun ipv4Of(info: NsdServiceInfo): String? = addressesOf(info)
        .filterIsInstance<Inet4Address>()
        .mapNotNull { it.hostAddress }
        .firstOrNull { LocalNetwork.isLocalHost(it) }

    @Suppress("DEPRECATION")
    private fun addressesOf(info: NsdServiceInfo): List<InetAddress> =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) info.hostAddresses else listOfNotNull(info.host)

    private companion object {
        const val TAG = "PcDiscovery"
    }
}
