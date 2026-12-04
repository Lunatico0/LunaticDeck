package app.codebypittana.lunaticDeck

import android.annotation.SuppressLint
import android.app.Activity
import android.app.PendingIntent
import android.content.Intent
import android.content.pm.PackageInstaller
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.content.res.Resources
import android.graphics.Bitmap
import android.net.ConnectivityManager
import android.net.Network
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.LocaleList
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.util.Log
import android.view.View
import android.view.ViewGroup
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.CookieManager
import android.webkit.RenderProcessGoneDetail
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.window.OnBackInvokedDispatcher
import java.io.File
import java.io.IOException
import java.util.Locale
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

/**
 * The whole app: one WebView that shows the local Find PCs page, the offline screen or the paired PC's
 * deck, and a second WebView for Settings that opens over the deck so the deck page stays alive. Pure
 * decisions live in [OriginPolicy], [OfflinePolicy], [SettingsReturn], [BackPolicy], [PcStore] and
 * friends; this class only wires them to the platform. All state is touched on the main thread unless
 * a field says otherwise.
 */
class MainActivity : Activity(), NativeBridge.Shell, DiscoveryBridge.Shell, SettingsBridge.Shell, OfflineBridge.Shell {
    private val main = Handler(Looper.getMainLooper())
    private lateinit var store: PcStore
    private lateinit var settingsStore: SettingsStore
    private lateinit var root: FrameLayout
    private lateinit var webView: WebView
    private lateinit var discovery: PcDiscovery
    private lateinit var updater: Updater
    private val probeExecutor: ExecutorService = Executors.newSingleThreadExecutor()
    private val updateExecutor: ExecutorService = Executors.newSingleThreadExecutor()

    /** Read by the JavaBridge threads, written on the main thread. */
    @Volatile private var pc: Pc? = null
    @Volatile private var settings = AppSettings()
    @Volatile private var updateStatus = UpdateStatus(UpdateStatus.Phase.IDLE)
    @Volatile private var updateManifest: UpdateManifest? = null

    /** The last top-level URLs, for synchronous bridge getters that cannot hop to the main thread. */
    @Volatile private var lastUrl: String? = null
    @Volatile private var settingsUrl: String? = null

    private var settingsView: WebView? = null
    private var settingsBefore: AppSettings? = null
    private var previewBrightness: Int? = null
    private var dimRequested = false

    /** True from the moment the shell loads the deck until it shows; a failure then means offline. */
    private var awaitingDeck = false
    private var clearHistoryPending = false
    private var destroyed = false
    private var autoCheckRunning = false

    private var offlineAttempt = 0
    private var probeGeneration = 0
    private var networkCallback: ConnectivityManager.NetworkCallback? = null
    private val retryProbe = Runnable { probeNow() }

    private var localizedLanguage: String? = null
    private var localizedResources: Resources? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val preferences = SharedPreferencesStore(getSharedPreferences(PREFERENCES, MODE_PRIVATE))
        store = PcStore(preferences)
        settingsStore = SettingsStore(preferences)
        settings = settingsStore.load()
        pc = store.load()
        updater = Updater(cacheDir, BuildConfig.VERSION_NAME)
        updateStatus = UpdateStatus.initial(settingsStore.availableVersion(), BuildConfig.VERSION_NAME)
        updateExecutor.execute { updater.discardDownload() }
        UpdateInstallReceiver.listener = { installed -> if (!installed) onInstallFailed() }
        discovery = PcDiscovery(this) { pushPcs(it) }
        root = FrameLayout(this)
        webView = createWebView()
        root.addView(webView, matchParent())
        setContentView(root)
        applyImmersive()
        applyBrightness()
        registerBack()
        open(pc?.let { HostUrl.of(it) } ?: OriginPolicy.DISCOVER_URL)
    }

    override fun onResume() {
        super.onResume()
        webView.onResume()
        settingsView?.onResume()
        applyImmersive()
        if (OriginPolicy.isDiscoverPage(webView.url)) startDiscovery()
        if (OriginPolicy.isOfflinePage(webView.url)) startOfflineRetry()
        checkForUpdatesIfDue()
    }

    override fun onPause() {
        discovery.stop()
        stopOfflineRetry()
        settingsView?.onPause()
        webView.onPause()
        CookieManager.getInstance().flush()
        super.onPause()
    }

    override fun onDestroy() {
        destroyed = true
        UpdateInstallReceiver.listener = null
        discovery.stop()
        stopOfflineRetry()
        probeExecutor.shutdownNow()
        updateExecutor.shutdownNow()
        removeSettingsView()
        webView.removeJavascriptInterface(NATIVE_BRIDGE)
        webView.removeJavascriptInterface(DISCOVERY_BRIDGE)
        webView.removeJavascriptInterface(OFFLINE_BRIDGE)
        webView.destroy()
        super.onDestroy()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) applyImmersive()
    }

    private fun matchParent() = FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)

    @SuppressLint("SetJavaScriptEnabled")
    private fun baseWebView(): WebView {
        val view = WebView(this)
        view.setBackgroundColor(getColor(R.color.ground))
        view.overScrollMode = View.OVER_SCROLL_NEVER
        with(view.settings) {
            javaScriptEnabled = true
            domStorageEnabled = true
            // Local pages are assets, which file:///android_asset reaches without file access.
            allowFileAccess = false
            allowContentAccess = false
        }
        view.setOnApplyWindowInsetsListener { target, insets ->
            applySafePadding(target, insets)
            insets
        }
        return view
    }

    private fun createWebView(): WebView {
        WebView.setWebContentsDebuggingEnabled(BuildConfig.DEBUG)
        val view = baseWebView()
        view.addJavascriptInterface(NativeBridge(this), NATIVE_BRIDGE)
        view.addJavascriptInterface(DiscoveryBridge(this), DISCOVERY_BRIDGE)
        view.addJavascriptInterface(OfflineBridge(this), OFFLINE_BRIDGE)
        view.webViewClient = ShellClient()
        return view
    }

    /** Keeps the page clear of the camera cutout and, when typing an IP, of the keyboard. */
    @Suppress("DEPRECATION")
    private fun applySafePadding(target: View, insets: WindowInsets) {
        val cutout = insets.displayCutout
        val keyboard = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            insets.getInsets(WindowInsets.Type.ime()).bottom
        } else {
            insets.systemWindowInsetBottom
        }
        target.setPadding(
            cutout?.safeInsetLeft ?: 0,
            cutout?.safeInsetTop ?: 0,
            cutout?.safeInsetRight ?: 0,
            maxOf(cutout?.safeInsetBottom ?: 0, keyboard),
        )
    }

    @Suppress("DEPRECATION")
    private fun applyImmersive() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.setDecorFitsSystemWindows(false)
            window.insetsController?.let {
                it.hide(WindowInsets.Type.systemBars())
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        } else {
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or
                View.SYSTEM_UI_FLAG_FULLSCREEN or
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or
                View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
        }
    }

    private fun registerBack() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { handleBack() }
        }
    }

    /** Only reached below Android 13; from 13 on, the callback in [registerBack] handles Back. */
    @Deprecated("Replaced by OnBackInvokedCallback from Android 13")
    override fun onBackPressed() {
        handleBack()
    }

    private fun handleBack() {
        if (settingsView != null) {
            closeSettings()
            return
        }
        when (BackPolicy.decide(webView.canGoBack(), isDefaultHome())) {
            BackPolicy.Action.GO_BACK -> webView.goBack()
            BackPolicy.Action.STAY -> Unit
            BackPolicy.Action.MOVE_TO_BACK -> moveTaskToBack(true)
        }
    }

    private fun isDefaultHome(): Boolean {
        val home = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
        val resolved = packageManager.resolveActivity(home, PackageManager.MATCH_DEFAULT_ONLY)
        return resolved?.activityInfo?.packageName == packageName
    }

    /** Loads a top-level page the shell chose and drops the history, so Back never crosses PCs. */
    private fun open(url: String) {
        clearHistoryPending = true
        awaitingDeck = OriginPolicy.isPairedPcPage(url, pc)
        lastUrl = url
        webView.loadUrl(url)
    }

    private fun pair(chosen: Pc) {
        val url = HostUrl.of(chosen) ?: return
        store.save(chosen)
        pc = chosen
        discovery.stop()
        open(url)
    }

    private fun startDiscovery() {
        discovery.start()
        pushPcs(discovery.pcs)
    }

    private fun pushPcs(list: List<Pc>) {
        if (!OriginPolicy.isDiscoverPage(webView.url)) return
        webView.evaluateJavascript("window.LunaticDiscover&&window.LunaticDiscover.render(${DiscoverJson.pcs(list, pc)})", null)
    }

    private fun setKeepScreenOn(on: Boolean) {
        if (on) {
            window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        } else {
            window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
    }

    /** The deck rests dimmed only while Settings is closed; otherwise the slider value, or its preview. */
    private fun applyBrightness() {
        val attributes = window.attributes
        attributes.screenBrightness = BridgeLimits.windowBrightness(
            dimRequested && settingsView == null,
            previewBrightness ?: settings.brightnessPercent,
        )
        window.attributes = attributes
    }

    // Texts in the language picked in Settings, or the system's.

    private fun systemTag(): String = Resources.getSystem().configuration.locales[0].toLanguageTag()

    @Synchronized
    private fun texts(): Resources {
        val language = AppLanguage.effective(settings.language, systemTag())
        val cached = localizedResources
        if (cached != null && language == localizedLanguage) return cached
        val configuration = Configuration(resources.configuration)
        configuration.setLocales(LocaleList(Locale.forLanguageTag(language)))
        val localized = createConfigurationContext(configuration).resources
        localizedLanguage = language
        localizedResources = localized
        return localized
    }

    private fun text(id: Int, vararg args: Any): String {
        val resources = texts()
        return ResourceText.resolve(id, args, resources::getString) { key, values -> resources.getString(key, *values) }
    }

    // NativeBridge.Shell

    override fun runIfBridgeAllowed(action: () -> Unit) {
        main.post { if (!destroyed && OriginPolicy.bridgeAllowed(webView.url, pc)) action() }
    }

    override fun bridgeAllowedNow(): Boolean = OriginPolicy.bridgeAllowed(lastUrl, pc)

    override fun currentSettings(): AppSettings = settings

    override fun pairedPc(): Pc? = pc

    override fun systemLanguageTag(): String = systemTag()

    @Suppress("DEPRECATION")
    override fun vibrate(ms: Long) {
        val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            getSystemService(VibratorManager::class.java)?.defaultVibrator
        } else {
            getSystemService(Vibrator::class.java)
        }
        if (vibrator?.hasVibrator() != true) return
        vibrator.vibrate(VibrationEffect.createOneShot(ms, VibrationEffect.DEFAULT_AMPLITUDE))
    }

    override fun setDimmed(dimmed: Boolean) {
        dimRequested = dimmed
        applyBrightness()
    }

    override fun switchHost() {
        stopOfflineRetry()
        store.clear()
        pc = null
        dimRequested = false
        applyBrightness()
        setKeepScreenOn(false)
        open(OriginPolicy.DISCOVER_URL)
    }

    override fun openSettings() {
        if (destroyed || settingsView != null) return
        settingsBefore = settings
        val view = baseWebView()
        view.addJavascriptInterface(SettingsBridge(this), SETTINGS_BRIDGE)
        view.webViewClient = SettingsClient()
        settingsView = view
        root.addView(view, matchParent())
        view.requestApplyInsets()
        settingsUrl = OriginPolicy.SETTINGS_URL
        view.loadUrl(OriginPolicy.SETTINGS_URL)
        applyBrightness()
    }

    // DiscoveryBridge.Shell

    override fun runIfDiscoverPage(action: () -> Unit) {
        main.post { if (!destroyed && OriginPolicy.isDiscoverPage(webView.url)) action() }
    }

    override fun onDiscoverPageNow(): Boolean = OriginPolicy.isDiscoverPage(lastUrl)

    override fun discoverStrings(): String = DiscoverJson.strings(
        mapOf(
            "lang" to text(R.string.discover_lang),
            "title" to text(R.string.discover_title),
            "searching" to text(R.string.discover_searching),
            "hint" to text(R.string.discover_hint),
            "foundNone" to text(R.string.discover_found_none),
            "foundOne" to text(R.string.discover_found_one),
            "foundOther" to text(R.string.discover_found_other),
            "addByIp" to text(R.string.discover_add_by_ip),
            "badgePaired" to text(R.string.discover_badge_paired),
            "badgeNew" to text(R.string.discover_badge_new),
            "manualTitle" to text(R.string.manual_title),
            "manualAddress" to text(R.string.manual_address),
            "manualPort" to text(R.string.manual_port),
            "manualConnect" to text(R.string.manual_connect),
            "manualBack" to text(R.string.manual_back),
            "defaultPort" to ManualEntry.DEFAULT_PORT.toString(),
        ),
    )

    override fun discoverReady() {
        startDiscovery()
    }

    override fun chooseDiscovered(key: String) {
        val chosen = discovery.pcs.firstOrNull { it.key == key } ?: return
        pair(chosen)
    }

    override fun chooseManual(pc: Pc) {
        pair(pc)
    }

    override fun manualErrorText(error: ManualEntryError): String = text(
        when (error) {
            ManualEntryError.ADDRESS_INVALID -> R.string.manual_error_address_invalid
            ManualEntryError.ADDRESS_NOT_LOCAL -> R.string.manual_error_address_not_local
            ManualEntryError.PORT_INVALID -> R.string.manual_error_port_invalid
        },
    )

    // OfflineBridge.Shell

    override fun runIfOfflinePage(action: () -> Unit) {
        main.post { if (!destroyed && OriginPolicy.isOfflinePage(webView.url)) action() }
    }

    override fun onOfflinePageNow(): Boolean = OriginPolicy.isOfflinePage(lastUrl)

    override fun offlineStrings(): String = DiscoverJson.strings(
        mapOf(
            "lang" to text(R.string.discover_lang),
            "title" to text(R.string.offline_title),
            "body" to text(R.string.offline_body, pc?.name.orEmpty()),
            "switchPc" to text(R.string.offline_switch_pc),
        ),
    )

    // Offline screen: retry on a growing wait and on every network change, then open the deck.

    private fun startOfflineRetry() {
        if (destroyed || pc == null || !OriginPolicy.isOfflinePage(webView.url)) return
        stopOfflineRetry()
        offlineAttempt = 0
        registerNetworkCallback()
        main.postDelayed(retryProbe, Backoff.delayMs(offlineAttempt))
    }

    private fun stopOfflineRetry() {
        main.removeCallbacks(retryProbe)
        probeGeneration++
        unregisterNetworkCallback()
    }

    private fun probeNow() {
        val target = pc ?: return
        if (destroyed || !OriginPolicy.isOfflinePage(webView.url)) return
        main.removeCallbacks(retryProbe)
        val generation = ++probeGeneration
        probeExecutor.execute {
            val answers = HostProbe.answers(target)
            main.post {
                if (destroyed || generation != probeGeneration || pc != target || !OriginPolicy.isOfflinePage(webView.url)) return@post
                if (answers) {
                    stopOfflineRetry()
                    HostUrl.of(target)?.let { open(it) }
                } else {
                    offlineAttempt++
                    main.postDelayed(retryProbe, Backoff.delayMs(offlineAttempt))
                }
            }
        }
    }

    private fun registerNetworkCallback() {
        if (networkCallback != null) return
        val connectivity = getSystemService(ConnectivityManager::class.java) ?: return
        val callback = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) {
                if (networkCallback !== this) return
                offlineAttempt = 0
                probeNow()
            }
        }
        try {
            connectivity.registerDefaultNetworkCallback(callback, main)
            networkCallback = callback
        } catch (e: RuntimeException) {
            Log.w(TAG, "Could not watch the network; the offline screen keeps retrying on a timer", e)
        }
    }

    private fun unregisterNetworkCallback() {
        val callback = networkCallback ?: return
        networkCallback = null
        try {
            getSystemService(ConnectivityManager::class.java)?.unregisterNetworkCallback(callback)
        } catch (_: RuntimeException) {
            // Already unregistered.
        }
    }

    // SettingsBridge.Shell

    override fun runIfSettingsPage(action: () -> Unit) {
        main.post { if (!destroyed && OriginPolicy.isSettingsPage(settingsView?.url)) action() }
    }

    override fun onSettingsPageNow(): Boolean = OriginPolicy.isSettingsPage(settingsUrl)

    override fun settingsStrings(): String = DiscoverJson.strings(
        mapOf(
            "lang" to text(R.string.discover_lang),
            "title" to text(R.string.settings_title),
            "back" to text(R.string.settings_back),
            "vibration" to text(R.string.settings_vibration),
            "brightness" to text(R.string.settings_brightness),
            "dimAfter" to text(R.string.settings_dim_after),
            "dim1" to text(R.string.settings_dim_1),
            "dim5" to text(R.string.settings_dim_5),
            "dim15" to text(R.string.settings_dim_15),
            "dimNever" to text(R.string.settings_dim_never),
            "screensaver" to text(R.string.settings_screensaver),
            "screensaverHint" to text(R.string.settings_screensaver_hint),
            "pc" to text(R.string.settings_pc),
            "switchPc" to text(R.string.settings_switch_pc),
            "language" to text(R.string.settings_language),
            "languageEs" to text(R.string.language_es),
            "languageEn" to text(R.string.language_en),
            "version" to text(R.string.settings_version),
        ),
    )

    override fun settingsState(): String {
        val current = settings
        val paired = pc
        val status = updateStatus
        val button = status.button
        return DiscoverJson.values(
            linkedMapOf(
                "vibration" to current.vibration,
                "brightness" to (previewBrightness ?: current.brightnessPercent),
                "minBrightness" to AppSettings.MIN_BRIGHTNESS,
                "maxBrightness" to AppSettings.MAX_BRIGHTNESS,
                "dimAfter" to current.dimAfterSeconds,
                "screensaver" to current.screensaver,
                "language" to AppLanguage.effective(current.language, systemTag()),
                "hasPc" to (paired != null),
                "pcLine" to pcLine(paired),
                "version" to BuildConfig.VERSION_NAME,
                "updateText" to updateText(status),
                "updateButton" to button.name.lowercase(Locale.ROOT),
                "updateButtonText" to when (button) {
                    UpdateStatus.Button.CHECK -> text(R.string.update_check)
                    UpdateStatus.Button.INSTALL -> text(R.string.update_install, status.version.orEmpty())
                    UpdateStatus.Button.NONE -> ""
                },
                "updateAvailable" to (button == UpdateStatus.Button.INSTALL),
            ),
        )
    }

    private fun pcLine(paired: Pc?): String {
        if (paired == null) return text(R.string.settings_pc_none)
        val address = if (paired.port == ManualEntry.DEFAULT_PORT) paired.host else paired.key
        val name = paired.advertisedName
        return if (name.isEmpty()) address else "$name · $address"
    }

    private fun updateText(status: UpdateStatus): String = when (status.phase) {
        UpdateStatus.Phase.IDLE -> ""
        UpdateStatus.Phase.CHECKING -> text(R.string.update_checking)
        UpdateStatus.Phase.UP_TO_DATE -> text(R.string.update_up_to_date)
        UpdateStatus.Phase.AVAILABLE -> text(R.string.update_available, status.version.orEmpty())
        UpdateStatus.Phase.CHECK_FAILED -> text(R.string.update_check_failed)
        UpdateStatus.Phase.DOWNLOADING -> text(R.string.update_downloading, status.version.orEmpty())
        UpdateStatus.Phase.DOWNLOAD_FAILED -> text(R.string.update_download_failed)
        UpdateStatus.Phase.VERIFY_FAILED -> text(R.string.update_verify_failed)
        UpdateStatus.Phase.CONFIRMING -> text(R.string.update_confirm)
        UpdateStatus.Phase.INSTALL_FAILED -> text(R.string.update_install_failed)
    }

    override fun changeSettings(change: (AppSettings) -> AppSettings) {
        val before = settings
        val after = change(before)
        previewBrightness = null
        if (after != before) {
            settings = after
            settingsStore.save(after)
        }
        applyBrightness()
        val systemTag = systemTag()
        if (AppLanguage.effective(before.language, systemTag) != AppLanguage.effective(after.language, systemTag)) {
            // The page reads its texts once, so a new language reloads it.
            settingsView?.reload()
        } else {
            pushSettingsState()
        }
    }

    override fun previewBrightness(percent: Int) {
        previewBrightness = percent
        applyBrightness()
    }

    override fun settingsSwitchHost() {
        removeSettingsView()
        switchHost()
    }

    override fun closeSettings() {
        val before = settingsBefore ?: return
        removeSettingsView()
        applyBrightness()
        when (SettingsReturn.decide(before, settings, systemTag())) {
            SettingsReturn.Action.RELOAD -> reloadPage()
            SettingsReturn.Action.NOTIFY -> if (OriginPolicy.isPairedPcPage(webView.url, pc)) {
                webView.evaluateJavascript(SettingsReturn.NOTIFY_SCRIPT, null)
            }
            SettingsReturn.Action.NOTHING -> Unit
        }
    }

    private fun removeSettingsView() {
        val view = settingsView ?: return
        settingsView = null
        settingsUrl = null
        settingsBefore = null
        previewBrightness = null
        root.removeView(view)
        view.removeJavascriptInterface(SETTINGS_BRIDGE)
        view.destroy()
    }

    /** A new language: the deck reads it once at start, and the local pages read their texts once. */
    private fun reloadPage() {
        val url = webView.url
        when {
            OriginPolicy.isPairedPcPage(url, pc) -> {
                awaitingDeck = true
                webView.reload()
            }
            OriginPolicy.isDiscoverPage(url) || OriginPolicy.isOfflinePage(url) -> webView.reload()
        }
    }

    private fun pushSettingsState() {
        val view = settingsView ?: return
        if (!OriginPolicy.isSettingsPage(view.url)) return
        view.evaluateJavascript("window.LunaticSettings&&window.LunaticSettings.render(${settingsState()})", null)
    }

    private fun setUpdateStatus(status: UpdateStatus) {
        updateStatus = status
        pushSettingsState()
    }

    // Updater. Nothing downloads until the user taps the install button in Settings.

    /** At app open, at most once every 24 hours. Only flags a newer version; failures stay silent. */
    private fun checkForUpdatesIfDue() {
        if (autoCheckRunning || updateStatus.busy) return
        if (!UpdateSchedule.isDue(settingsStore.lastUpdateCheckMs(), System.currentTimeMillis())) return
        autoCheckRunning = true
        runUpdateWork({ updater.check() }) { result ->
            autoCheckRunning = false
            recordCheck(result)
            if (updateStatus.busy) return@runUpdateWork
            when (result) {
                is Updater.Check.Newer -> {
                    updateManifest = result.manifest
                    setUpdateStatus(UpdateStatus(UpdateStatus.Phase.AVAILABLE, result.manifest.version))
                }
                Updater.Check.UpToDate -> if (updateStatus.phase == UpdateStatus.Phase.AVAILABLE) setUpdateStatus(UpdateStatus(UpdateStatus.Phase.IDLE))
                Updater.Check.Failed -> Unit
            }
        }
    }

    override fun checkUpdates() {
        if (updateStatus.busy) return
        setUpdateStatus(UpdateStatus(UpdateStatus.Phase.CHECKING))
        runUpdateWork({ updater.check() }) { result ->
            recordCheck(result)
            setUpdateStatus(
                when (result) {
                    is Updater.Check.Newer -> {
                        updateManifest = result.manifest
                        UpdateStatus(UpdateStatus.Phase.AVAILABLE, result.manifest.version)
                    }
                    Updater.Check.UpToDate -> UpdateStatus(UpdateStatus.Phase.UP_TO_DATE)
                    Updater.Check.Failed -> UpdateStatus(UpdateStatus.Phase.CHECK_FAILED)
                },
            )
        }
    }

    private fun recordCheck(result: Updater.Check) {
        val now = System.currentTimeMillis()
        when (result) {
            is Updater.Check.Newer -> settingsStore.recordUpdateCheck(now, result.manifest.version)
            Updater.Check.UpToDate -> settingsStore.recordUpdateCheck(now, null)
            Updater.Check.Failed -> settingsStore.recordFailedUpdateCheck(now)
        }
    }

    override fun installUpdate() {
        val status = updateStatus
        if (status.button != UpdateStatus.Button.INSTALL) return
        val version = status.version ?: return
        setUpdateStatus(UpdateStatus(UpdateStatus.Phase.DOWNLOADING, version))
        val known = updateManifest?.takeIf { it.version == version }
        runUpdateWork({
            // After a restart only the version is stored, so the manifest is read again for its URL and hash.
            val manifest = known ?: (updater.check() as? Updater.Check.Newer)?.manifest
            manifest to manifest?.let { updater.download(it) }
        }) { (manifest, download) ->
            when {
                manifest == null || download == null || download == Updater.Download.Failed ->
                    setUpdateStatus(UpdateStatus(UpdateStatus.Phase.DOWNLOAD_FAILED, version))
                download == Updater.Download.HashMismatch ->
                    setUpdateStatus(UpdateStatus(UpdateStatus.Phase.VERIFY_FAILED, manifest.version))
                download is Updater.Download.Verified -> install(download.apk, manifest.version)
            }
        }
    }

    private fun install(apk: File, version: String) {
        setUpdateStatus(UpdateStatus(UpdateStatus.Phase.CONFIRMING, version))
        runUpdateWork({
            try {
                commitInstallSession(apk)
                true
            } catch (e: IOException) {
                Log.w(TAG, "Could not hand the update to the installer", e)
                false
            } catch (e: RuntimeException) {
                Log.w(TAG, "Could not hand the update to the installer", e)
                false
            }
        }) { handedOver -> if (!handedOver) onInstallFailed() }
    }

    /** Writes the verified APK into a PackageInstaller session; the system then asks the user to confirm. */
    private fun commitInstallSession(apk: File) {
        val installer = packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
        params.setAppPackageName(packageName)
        params.setSize(apk.length())
        val sessionId = installer.createSession(params)
        installer.openSession(sessionId).use { session ->
            try {
                session.openWrite(INSTALL_NAME, 0, apk.length()).use { output ->
                    apk.inputStream().use { it.copyTo(output, COPY_BUFFER) }
                    session.fsync(output)
                }
                val status = Intent(this, UpdateInstallReceiver::class.java).setAction(UpdateInstallReceiver.ACTION)
                val flags = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    // The installer fills in the status extras, so this one has to be mutable.
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE
                } else {
                    PendingIntent.FLAG_UPDATE_CURRENT
                }
                session.commit(PendingIntent.getBroadcast(this, sessionId, status, flags).intentSender)
            } catch (e: IOException) {
                session.abandon()
                throw e
            } catch (e: RuntimeException) {
                session.abandon()
                throw e
            }
        }
    }

    private fun onInstallFailed() {
        if (destroyed) return
        val version = updateStatus.version
        setUpdateStatus(
            if (version != null) UpdateStatus(UpdateStatus.Phase.INSTALL_FAILED, version) else UpdateStatus(UpdateStatus.Phase.IDLE),
        )
        updateExecutor.execute { updater.discardDownload() }
    }

    /** Runs [work] on the updater thread and hands its result back on the main thread. */
    private fun <T> runUpdateWork(work: () -> T, done: (T) -> Unit) {
        if (destroyed) return
        try {
            updateExecutor.execute {
                val result = work()
                main.post { if (!destroyed) done(result) }
            }
        } catch (e: RuntimeException) {
            Log.w(TAG, "The updater is shut down", e)
        }
    }

    private inner class ShellClient : WebViewClient() {
        /** Anything that is not Find PCs, the offline screen or the paired PC is blocked, not handed to a browser. */
        override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
            val url = request.url.toString()
            if (OriginPolicy.navigationAllowed(url, pc)) return false
            Log.w(TAG, "Blocked navigation to $url")
            return true
        }

        override fun onPageStarted(view: WebView, url: String?, favicon: Bitmap?) {
            if (!OriginPolicy.navigationAllowed(url, pc)) {
                // A load that slipped past shouldOverrideUrlLoading still never shows.
                Log.w(TAG, "Stopped a page outside the allowed origins: $url")
                view.stopLoading()
                open(pc?.let { HostUrl.of(it) } ?: OriginPolicy.DISCOVER_URL)
                return
            }
            lastUrl = url
        }

        override fun doUpdateVisitedHistory(view: WebView, url: String?, isReload: Boolean) {
            lastUrl = url
        }

        override fun onPageFinished(view: WebView, url: String?) {
            lastUrl = url
            if (clearHistoryPending) {
                clearHistoryPending = false
                view.clearHistory()
            }
            val onDeck = OriginPolicy.isPairedPcPage(url, pc)
            if (onDeck) awaitingDeck = false
            setKeepScreenOn(onDeck)
            if (!onDeck) setDimmed(false)
            if (OriginPolicy.isDiscoverPage(url)) startDiscovery() else discovery.stop()
            if (OriginPolicy.isOfflinePage(url)) startOfflineRetry() else stopOfflineRetry()
        }

        /**
         * The paired PC did not answer (off, asleep or another network) while the shell was opening the
         * deck: show the offline screen, which retries by itself. Once the deck is open the web client
         * handles a dropped host, so this stays out of it.
         */
        override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
            if (!OfflinePolicy.showOffline(request.isForMainFrame, request.url.toString(), pc, awaitingDeck)) return
            Log.w(TAG, "The paired PC did not answer: ${error.errorCode} ${error.description}")
            awaitingDeck = false
            open(OriginPolicy.OFFLINE_URL)
        }

        /** A crashed or killed renderer would take the app with it; start the activity over instead. */
        override fun onRenderProcessGone(view: WebView, detail: RenderProcessGoneDetail): Boolean {
            Log.w(TAG, "WebView renderer gone, crashed: ${detail.didCrash()}")
            if (!destroyed) recreate()
            return true
        }
    }

    /** The Settings WebView shows its own page and nothing else. */
    private inner class SettingsClient : WebViewClient() {
        override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
            val url = request.url.toString()
            if (OriginPolicy.isSettingsPage(url)) return false
            Log.w(TAG, "Blocked navigation from Settings to $url")
            return true
        }

        override fun onPageStarted(view: WebView, url: String?, favicon: Bitmap?) {
            if (!OriginPolicy.isSettingsPage(url)) {
                Log.w(TAG, "Stopped a page in Settings outside the Settings asset: $url")
                view.stopLoading()
                settingsUrl = null
                return
            }
            settingsUrl = url
        }

        override fun onPageFinished(view: WebView, url: String?) {
            settingsUrl = url
        }

        override fun onRenderProcessGone(view: WebView, detail: RenderProcessGoneDetail): Boolean {
            Log.w(TAG, "Settings renderer gone, crashed: ${detail.didCrash()}")
            if (!destroyed) recreate()
            return true
        }
    }

    private companion object {
        const val TAG = "LunaticDeck"
        const val PREFERENCES = "lunaticdeck"
        const val NATIVE_BRIDGE = "LunaticDeckNative"
        const val DISCOVERY_BRIDGE = "LunaticDeckDiscovery"
        const val OFFLINE_BRIDGE = "LunaticDeckOffline"
        const val SETTINGS_BRIDGE = "LunaticDeckSettings"
        const val INSTALL_NAME = "lunaticdeck.apk"
        const val COPY_BUFFER = 64 * 1024
    }
}
