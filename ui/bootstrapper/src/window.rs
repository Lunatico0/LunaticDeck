use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Mutex, MutexGuard, OnceLock};
use std::time::{Duration, Instant};

use tauri::image::Image;
use tauri::menu::{
    CheckMenuItem, CheckMenuItemBuilder, IconMenuItemBuilder, Menu, MenuBuilder, MenuItemBuilder,
    SubmenuBuilder,
};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::utils::platform::Target;
use tauri::{AppHandle, Manager, WebviewUrl, WebviewWindowBuilder, Wry};
use tauri_plugin_dialog::{DialogExt, MessageDialogKind};

use crate::bridge;
use crate::host;
use crate::localization::{self, keys};
use crate::logging;
use crate::tray_badge::{self, BadgeStyle};
use crate::tray_state::{
    self, Labels, MenuEntry, MenuGate, RefreshGate, RefreshGeneration, TrayState, TrayTheme,
};
use crate::update_state::CheckTrigger;
use crate::update_window::{self, ManualCheckFeedback};
use crate::updater;

pub const MAIN_WINDOW: &str = "main";

static MAIN_WINDOW_LOADED: AtomicBool = AtomicBool::new(false);

static CAPABILITY_ORIGIN: Mutex<Option<String>> = Mutex::new(None);

static SUPPRESS_REVEAL: AtomicBool = AtomicBool::new(false);

const SHELL_BRIDGE_SCRIPT: &str = include_str!("shell-bridge.js");
const EXTERNAL_LINKS_SCRIPT: &str = include_str!("external-links.js");
const DISABLE_CONTEXT_MENU_SCRIPT: &str = include_str!("disable-context-menu.js");

pub(crate) const MIN_WINDOW_WIDTH: f64 = 900.0;
pub(crate) const MIN_WINDOW_HEIGHT: f64 = 640.0;

// Checked at compile time rather than in a test: these are constant relationships, so a build on
// any platform fails outright if one is broken. A minimum above the default would open the window
// larger than `inner_size` asks for.
const _: () = assert!(MIN_WINDOW_WIDTH <= 1280.0);
const _: () = assert!(MIN_WINDOW_HEIGHT <= 800.0);
const _: () = assert!(MIN_WINDOW_WIDTH >= 220.0 + 400.0);

#[cfg(target_os = "macos")]
const UI_ROOT_FONT_SIZE: f64 = 16.0;

#[cfg(target_os = "macos")]
const STATUS_BAR_HEIGHT_REM: f64 = 3.25;

#[cfg(target_os = "macos")]
const STATUS_BAR_HEIGHT: f64 = STATUS_BAR_HEIGHT_REM * UI_ROOT_FONT_SIZE;

#[cfg(target_os = "macos")]
const WINDOW_BUTTON_SIZE: f64 = 14.0;

#[cfg(target_os = "macos")]
const WINDOW_BUTTON_CONTAINER_OFFSET: f64 = 9.0;

fn should_disable_context_menu(packaged: bool, devtools_requested: bool) -> bool {
    packaged && !devtools_requested
}

#[cfg(target_os = "macos")]
fn traffic_light_position(title_bar_height: f64) -> tauri::LogicalPosition<f64> {
    let top = (title_bar_height - WINDOW_BUTTON_SIZE) / 2.0;
    tauri::LogicalPosition::new(top, top + WINDOW_BUTTON_CONTAINER_OFFSET)
}

const VERSION_QUERY: &percent_encoding::AsciiSet =
    &percent_encoding::NON_ALPHANUMERIC.remove(b'.').remove(b'-');

fn packaged_window_url(port: u16, version: &str, code: Option<&str>) -> String {
    let version = percent_encoding::utf8_percent_encode(version, VERSION_QUERY);
    match code {
        Some(code) => {
            format!("http://127.0.0.1:{port}/api/auth/loopback-session?code={code}&v={version}")
        }
        None => format!("http://127.0.0.1:{port}/admin?v={version}"),
    }
}

pub fn main_window_url(app: &AppHandle) -> Option<String> {
    if host::is_packaged() {
        // The bootstrapper assigned this loopback port to the host, so the UI
        // is same-origin with the API and the origin survives restarts (the
        // port is persisted). There is deliberately no fallback to the public
        // listener: it never trusts the desktop UI, so loading from it shows
        // an unauthorized window instead of failing loudly.
        let port = app.state::<std::sync::Arc<host::HostState>>().ui_port()?;
        // Must be the baked release version, not package_info().version: on a
        // beta RPM the latter is the mapped version, so two different beta
        // builds would cache-bust to the same URL and WebKitGTK could serve the
        // pre-upgrade /admin document after the upgrade (issue #271).
        Some(packaged_window_url(
            port,
            &updater::current_version(app),
            crate::loopback_secret::fresh_session_code().as_deref(),
        ))
    } else {
        Some(
            app.config()
                .build
                .dev_url
                .as_ref()
                .map(|url| url.to_string())
                .unwrap_or_else(|| "http://localhost:4200".to_string()),
        )
    }
}

pub fn is_main_window_loaded() -> bool {
    MAIN_WINDOW_LOADED.load(Ordering::SeqCst)
}

pub fn mark_main_window_loaded() {
    MAIN_WINDOW_LOADED.store(true, Ordering::SeqCst);
}

pub fn start_in_background(app: &AppHandle) {
    #[cfg(target_os = "macos")]
    let _ = app.set_activation_policy(tauri::ActivationPolicy::Accessory);
    #[cfg(not(target_os = "macos"))]
    let _ = app;
}

pub fn create_main_window(app: &AppHandle) {
    let Some(raw_url) = main_window_url(app) else {
        show_error_dialog(
            app,
            &localization::t(keys::ERRORS_COULD_NOT_START_TITLE),
            &localization::t(keys::ERRORS_HOST_PORT_NOT_RESOLVED),
        );
        return;
    };
    let url: tauri::Url = match raw_url.parse() {
        Ok(url) => url,
        Err(error) => {
            logging::error(&format!("[window] invalid UI url: {error}"));
            return;
        }
    };

    SUPPRESS_REVEAL.store(false, Ordering::SeqCst);
    ensure_main_window_capability(app, &url);

    let devtools_requested = std::env::var("MACRODECK_DEVTOOLS")
        .map(|v| v == "1")
        .unwrap_or(false);

    let mut builder = WebviewWindowBuilder::new(app, MAIN_WINDOW, WebviewUrl::External(url))
        .title("LunaticDeck")
        .inner_size(1280.0, 800.0)
        .min_inner_size(MIN_WINDOW_WIDTH, MIN_WINDOW_HEIGHT)
        .center()
        .visible(false)
        .zoom_hotkeys_enabled(false)
        .initialization_script(SHELL_BRIDGE_SCRIPT)
        .initialization_script(EXTERNAL_LINKS_SCRIPT);
    builder = crate::portable::with_webview_data(builder);

    if should_disable_context_menu(host::is_packaged(), devtools_requested) {
        builder = builder.initialization_script(DISABLE_CONTEXT_MENU_SCRIPT);
    }

    #[cfg(target_os = "macos")]
    let builder = builder
        .title_bar_style(tauri::TitleBarStyle::Overlay)
        .hidden_title(true)
        .traffic_light_position(traffic_light_position(STATUS_BAR_HEIGHT));

    let window = match builder.build() {
        Ok(window) => window,
        Err(error) => {
            logging::error(&format!("[window] could not create main window: {error}"));
            return;
        }
    };
    crate::wayland_titlebar::release_titlebar_buttons(&window);

    // While the window is still hidden: restores the saved geometry corrected
    // for the current display configuration (not maximized - see `reveal`).
    //
    // Handed to the main thread rather than run here, because this function is
    // driven from the async startup task and every window getter the restore
    // needs marshals to the main thread. See window_state.rs for the startup
    // deadlock this ordering exists to avoid.
    dispatch_to_main_thread(app, "restore the saved window geometry", {
        let window = window.clone();
        move || crate::window_state::restore_geometry(&window)
    });

    if devtools_requested {
        window.open_devtools();
    }

    {
        let app = app.clone();
        let window = window.clone();
        tauri::async_runtime::spawn(async move {
            tokio::time::sleep(std::time::Duration::from_secs(4)).await;
            dispatch_to_main_thread(&app, "reveal the main window", move || {
                if !window.is_visible().unwrap_or(true) {
                    reveal(&window);
                }
            });
        });
    }

    let app = app.clone();
    let label = window.label().to_string();
    window.clone().on_window_event(move |event| match event {
        tauri::WindowEvent::CloseRequested { .. } => crate::window_state::flush(&app),
        tauri::WindowEvent::Destroyed => {
            MAIN_WINDOW_LOADED.store(false, Ordering::SeqCst);
            // Only when the user asked for it (issue #378). Minimizing never
            // reaches this arm, so it keeps the dock icon. show_main_window puts
            // the policy back before it shows the next window.
            #[cfg(target_os = "macos")]
            if crate::dock_icon::is_enabled(&app) {
                let _ = app.set_activation_policy(tauri::ActivationPolicy::Accessory);
            }
        }
        tauri::WindowEvent::DragDrop(drag) => {
            if let Some(window) = app.get_webview_window(&label) {
                bridge::forward_drag_drop(&window, drag);
            }
        }
        tauri::WindowEvent::Moved(_) | tauri::WindowEvent::Resized(_) => {
            if let Some(window) = app.get_webview_window(&label) {
                crate::window_state::record_normal_bounds(&window);
            }
        }
        _ => {}
    });
}

// The packaged UI is served from a runtime-assigned loopback port, and a recovered host may come
// back on a different one, so each new origin gets its own grant.
fn ensure_main_window_capability(app: &AppHandle, url: &tauri::Url) {
    if !host::is_packaged() {
        return;
    }
    let Ok(mut registered) = CAPABILITY_ORIGIN.lock() else {
        return;
    };
    let origin = format!("http://{}", url.authority());
    if registered.as_deref() == Some(origin.as_str()) {
        return;
    }

    let capability = tauri::ipc::CapabilityBuilder::new("main-window-runtime")
        .local(false)
        .remote(origin.clone())
        .window(MAIN_WINDOW)
        .permission("core:default")
        .permission("core:window:allow-start-dragging")
        .permission("allow-get-host-port")
        .permission("allow-get-shell-info")
        .permission("allow-get-cursor-position")
        .permission("allow-open-external")
        .permission("allow-show-open-dialog")
        .permission("allow-pick-screen-color")
        .permission("allow-save-file")
        .permission("allow-save-backup")
        .permission("allow-take-opened-files")
        .permission("allow-take-deep-links")
        .permission("allow-take-menu-action")
        .permission("allow-set-hotkey-capture")
        .permission("allow-check-for-update")
        .permission("allow-get-update-state")
        .permission("allow-request-update-check")
        .permission("allow-cancel-update-download")
        .permission("allow-get-update-channel")
        .permission("allow-set-update-channel")
        .permission("allow-get-update-mode")
        .permission("allow-set-update-mode")
        .permission("allow-get-post-update-changelog")
        .permission("allow-dismiss-post-update-changelog")
        .permission("allow-get-hide-dock-icon")
        .permission("allow-set-hide-dock-icon")
        .permission("allow-set-appearance")
        .permission("allow-reauthenticate")
        .permission("allow-report-ui-connection")
        .permission("core:event:allow-listen")
        .permission("core:event:allow-unlisten");
    if let Err(error) = app.add_capability(capability) {
        logging::error(&format!(
            "[window] could not register IPC capability for {origin}: {error}"
        ));
    }

    // install_update is Windows/macOS only: Linux is notification-only and
    // never installs an update itself (issue #271), so the grant is scoped
    // to a second capability instead of the shared one above.
    let in_app_update = tauri::ipc::CapabilityBuilder::new("main-window-runtime-in-app-update")
        .local(false)
        .remote(origin.clone())
        .window(MAIN_WINDOW)
        .platforms([Target::Windows, Target::MacOS])
        .permission("allow-install-update");
    if let Err(error) = app.add_capability(in_app_update) {
        logging::error(&format!(
            "[window] could not register in-app-update IPC capability for {origin}: {error}"
        ));
    }

    *registered = Some(origin);
}

pub fn reload_main_window(app: &AppHandle) {
    let Some(window) = app.get_webview_window(MAIN_WINDOW) else {
        return;
    };
    let Some(url) = main_window_url(app).and_then(|raw| raw.parse::<tauri::Url>().ok()) else {
        return;
    };
    ensure_main_window_capability(app, &url);
    SUPPRESS_REVEAL.store(true, Ordering::SeqCst);
    if let Err(error) = window.navigate(url) {
        SUPPRESS_REVEAL.store(false, Ordering::SeqCst);
        logging::error(&format!(
            "[window] could not reload the main window: {error}"
        ));
    }
}

pub fn take_suppress_reveal() -> bool {
    SUPPRESS_REVEAL.swap(false, Ordering::SeqCst)
}

pub(crate) fn dispatch_to_main_thread(
    app: &AppHandle,
    what: &str,
    work: impl FnOnce() + Send + 'static,
) {
    if let Err(error) = app.run_on_main_thread(work) {
        logging::error(&format!("[window] could not {what}: {error}"));
    }
}

pub fn reveal(window: &tauri::WebviewWindow) {
    crate::window_state::restore_maximized(window);
    let _ = window.show();
    let _ = window.set_focus();
}

pub fn show_main_window(app: &AppHandle) {
    #[cfg(target_os = "macos")]
    let _ = app.set_activation_policy(tauri::ActivationPolicy::Regular);

    if crate::host_error_window::focus(app) {
        return;
    }
    if let Some(window) = app.get_webview_window(MAIN_WINDOW) {
        let _ = window.show();
        let _ = window.unminimize();
        let _ = window.set_focus();
    } else if app
        .state::<std::sync::Arc<crate::host::HostState>>()
        .ready
        .load(Ordering::SeqCst)
    {
        create_main_window(app);
    }
}

const TRAY_ID: &str = "main";
const TRAY_TOOLTIP: &str = "LunaticDeck";
const MENU_BADGE_SIZE: u32 = 32;
const TRAY_ICON_SIZE: u32 = 32;

// macOS gets a flat black silhouette because it is used as a template image:
// the system recolours it for the menu bar's appearance and for the selected
// state, which a coloured icon would not follow. Windows takes the icon's
// foreground artwork instead of the simplified glyph the other two use: its
// glow and gradients are what keep the keys solid in the notification area.
const TRAY_ICON: &[u8] = if cfg!(target_os = "macos") {
    include_bytes!("../icons/tray-icon-macos.png")
} else if cfg!(windows) {
    include_bytes!("../icons/tray-icon-win.png")
} else {
    include_bytes!("../icons/tray-icon.png")
};

static TRAY_UPDATE_VERSION: Mutex<Option<String>> = Mutex::new(None);
static TRAY_STATE: Mutex<Option<TrayState>> = Mutex::new(None);
static TRAY_GATE: Mutex<Option<RefreshGate>> = Mutex::new(None);
static TRAY_THEME: Mutex<TrayTheme> = Mutex::new(TrayTheme::Default);
static TRAY_EPOCH: OnceLock<Instant> = OnceLock::new();
static TRAY_GENERATION: Mutex<Option<RefreshGeneration>> = Mutex::new(None);
static TRAY_MENU_GATE: Mutex<Option<MenuGate>> = Mutex::new(None);
/// The pause item of the menu set on the tray, and the one on screen when the menu last opened:
/// the click toggles that one, and a deferred swap can replace the first before the click is
/// handled.
static TRAY_PAUSE_ITEM: Mutex<Option<CheckMenuItem<Wry>>> = Mutex::new(None);
static TRAY_SHOWN_PAUSE_ITEM: Mutex<Option<CheckMenuItem<Wry>>> = Mutex::new(None);

fn lock<T>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(|e| e.into_inner())
}

fn now_ms() -> u64 {
    u64::try_from(TRAY_EPOCH.get_or_init(Instant::now).elapsed().as_millis()).unwrap_or(u64::MAX)
}

fn tray_labels() -> Labels {
    Labels {
        header: TRAY_TOOLTIP.to_string(),
        no_phone: localization::t(keys::TRAY_NO_PHONE),
        host_unreachable: localization::t(keys::TRAY_HOST_UNREACHABLE),
        phone_connected: Box::new(|name| {
            localization::t_args(keys::TRAY_PHONE_CONNECTED, &[("name", name)])
        }),
        open_editor: localization::t(keys::TRAY_OPEN_EDITOR),
        pair_phone: localization::t(keys::TRAY_PAIR_PHONE),
        active_profile: localization::t(keys::TRAY_ACTIVE_PROFILE),
        pause: localization::t(keys::TRAY_PAUSE_DECK),
        check_updates: localization::t(keys::TRAY_CHECK_UPDATES),
        quit: localization::t(keys::TRAY_QUIT),
        update_to: Box::new(|version| {
            localization::t_args(keys::TRAY_UPDATE_TO, &[("version", version)])
        }),
    }
}

type TrayMenu = (Menu<Wry>, Option<CheckMenuItem<Wry>>);

/// The native menu, and its pause item so a click can read what the user saw.
fn tray_menu(
    app: &AppHandle,
    state: &TrayState,
    update_version: Option<&str>,
) -> tauri::Result<TrayMenu> {
    let mut pause = None;
    let mut menu = MenuBuilder::new(app);
    for entry in tray_state::build_menu(state, &tray_labels(), update_version) {
        menu = match entry {
            MenuEntry::Separator => menu.separator(),
            MenuEntry::Label { text } => {
                let label = MenuItemBuilder::new(text).enabled(false).build(app)?;
                menu.item(&label)
            }
            MenuEntry::Action { id, text, enabled } => {
                menu.item(&MenuItemBuilder::with_id(id, text).enabled(enabled).build(app)?)
            }
            MenuEntry::Update { id, text } => {
                let update = IconMenuItemBuilder::with_id(id, text)
                    .icon(Image::new_owned(
                        tray_badge::badge_image(MENU_BADGE_SIZE),
                        MENU_BADGE_SIZE,
                        MENU_BADGE_SIZE,
                    ))
                    .build(app)?;
                menu.item(&update)
            }
            MenuEntry::Check {
                id,
                text,
                checked,
                enabled,
            } => {
                let is_pause = id == tray_state::ID_PAUSE;
                let item = CheckMenuItemBuilder::with_id(id, text)
                    .checked(checked)
                    .enabled(enabled)
                    .build(app)?;
                let menu = menu.item(&item);
                if is_pause {
                    pause = Some(item);
                }
                menu
            }
            MenuEntry::Submenu {
                text,
                enabled,
                items,
            } => {
                let mut submenu = SubmenuBuilder::new(app, text).enabled(enabled);
                for profile in items {
                    let item = CheckMenuItemBuilder::with_id(profile.id, profile.text)
                        .checked(profile.checked)
                        .build(app)?;
                    submenu = submenu.item(&item);
                }
                menu.item(&submenu.build()?)
            }
        };
    }
    Ok((menu.build()?, pause))
}

fn system_theme() -> TrayTheme {
    #[cfg(windows)]
    {
        tray_state::theme_from_registry(tray_state::read_system_uses_light_theme())
    }
    #[cfg(not(windows))]
    {
        TrayTheme::Default
    }
}

fn base_tray_image(theme: TrayTheme) -> tauri::Result<Image<'static>> {
    let ico: Option<&'static [u8]> = match theme {
        TrayTheme::Dark => Some(include_bytes!("../icons/tray-dark.ico")),
        TrayTheme::Light => Some(include_bytes!("../icons/tray-light.ico")),
        TrayTheme::Default => None,
    };
    let png = ico.and_then(|ico| tray_state::png_frame(ico, TRAY_ICON_SIZE));
    Image::from_bytes(png.unwrap_or(TRAY_ICON))
}

fn tray_icon_for(theme: TrayTheme, update_available: bool) -> tauri::Result<Image<'static>> {
    let base = base_tray_image(theme)?;
    if !update_available {
        return Ok(base);
    }
    let style = if cfg!(target_os = "macos") {
        BadgeStyle::Template
    } else {
        BadgeStyle::Colour
    };
    let rgba = tray_badge::with_update_badge(base.rgba(), base.width(), base.height(), style);
    Ok(Image::new_owned(rgba, base.width(), base.height()))
}

/// Swaps in a menu built from the latest state. While the menu is open the swap waits: the tray
/// window's subclass runs it again once the menu closes.
fn rebuild_tray_menu(app: &AppHandle) {
    dispatch_to_main_thread(app, "update the tray menu", {
        let app = app.clone();
        move || {
            if !lock(&TRAY_MENU_GATE)
                .get_or_insert_with(MenuGate::default)
                .offer()
            {
                return;
            }
            let Some(tray) = app.tray_by_id(TRAY_ID) else {
                return;
            };
            let state = lock(&TRAY_STATE).clone().unwrap_or_else(TrayState::offline);
            let version = lock(&TRAY_UPDATE_VERSION).clone();
            match tray_menu(&app, &state, version.as_deref()) {
                Ok((menu, pause)) => {
                    if tray.set_menu(Some(menu)).is_ok() {
                        *lock(&TRAY_PAUSE_ITEM) = pause;
                    }
                }
                Err(error) => {
                    logging::error(&format!("[tray] could not rebuild the menu: {error}"))
                }
            }
        }
    });
}

fn apply_tray_icon(app: &AppHandle, theme: TrayTheme, update_available: bool) {
    dispatch_to_main_thread(app, "update the tray icon", {
        let app = app.clone();
        move || {
            let Some(tray) = app.tray_by_id(TRAY_ID) else {
                return;
            };
            // Plain set_icon drops the template flag on macOS, and the menu bar then
            // stops recolouring the icon for light, dark and the highlighted state.
            let result = tray_icon_for(theme, update_available).and_then(|icon| {
                tray.set_icon_with_as_template(Some(icon), cfg!(target_os = "macos"))
            });
            if let Err(error) = result {
                logging::error(&format!("[tray] could not update the icon: {error}"));
            }
        }
    });
}

/// Re-reads the taskbar theme and swaps the icon only when it changed.
fn sync_tray_theme(app: &AppHandle) {
    let theme = system_theme();
    {
        let mut current = lock(&TRAY_THEME);
        if *current == theme {
            return;
        }
        *current = theme;
    }
    let update_available = lock(&TRAY_UPDATE_VERSION).is_some();
    apply_tray_icon(app, theme, update_available);
}

async fn reload_tray_state(app: &AppHandle) {
    let generation = lock(&TRAY_GENERATION)
        .get_or_insert_with(RefreshGeneration::default)
        .begin();
    let state = host::fetch_tray_state(app)
        .await
        .unwrap_or_else(TrayState::offline);
    {
        let mut refresh = lock(&TRAY_GENERATION);
        if !refresh
            .get_or_insert_with(RefreshGeneration::default)
            .accept(generation)
        {
            return;
        }
        *lock(&TRAY_STATE) = Some(state);
    }
    rebuild_tray_menu(app);
}

/// Hover refresh, throttled so a mouse sweeping over the icon costs nothing.
fn refresh_tray_throttled(app: &AppHandle) {
    let allowed = lock(&TRAY_GATE)
        .get_or_insert_with(RefreshGate::default)
        .allow(now_ms());
    if !allowed {
        return;
    }
    let app = app.clone();
    tauri::async_runtime::spawn(async move { reload_tray_state(&app).await });
}

/// Loads the host state now, past the hover throttle: used when the host has just come up, so
/// the menu is real before the first hover instead of showing the offline placeholder.
pub fn refresh_tray(app: &AppHandle) {
    lock(&TRAY_GATE)
        .get_or_insert_with(RefreshGate::default)
        .force(now_ms());
    let app = app.clone();
    tauri::async_runtime::spawn(async move { reload_tray_state(&app).await });
}

/// Ticks the clicked profile in the cached state and redraws, so the menu answers the click
/// before the host does. The reload that follows the action replaces it with the real state.
fn show_profile_choice(app: &AppHandle, profile: &str) {
    {
        let mut state = lock(&TRAY_STATE);
        let Some(current) = state.as_mut() else {
            return;
        };
        *current = current.with_active_profile(profile);
    }
    rebuild_tray_menu(app);
}

/// Runs a host call from a menu click, then refreshes the menu so it mirrors what the host kept.
fn run_tray_action<F>(app: &AppHandle, action: F)
where
    F: std::future::Future<Output = bool> + Send + 'static,
{
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        if !action.await {
            logging::warn("[tray] the host did not accept the menu action");
        }
        lock(&TRAY_GATE)
            .get_or_insert_with(RefreshGate::default)
            .force(now_ms());
        reload_tray_state(&app).await;
    });
}

fn open_pair_dialog(app: &AppHandle) {
    show_main_window(app);
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        let deadline = Instant::now() + Duration::from_secs(30);
        while !is_main_window_loaded() {
            if Instant::now() >= deadline {
                return;
            }
            tokio::time::sleep(Duration::from_millis(200)).await;
        }
        let Some(window) = app.get_webview_window(MAIN_WINDOW) else {
            return;
        };
        // A route change inside the editor: navigating the webview would reload the whole app.
        if let Err(error) = window.eval(tray_state::PAIR_SCRIPT) {
            logging::error(&format!("[tray] could not open the pairing dialog: {error}"));
        }
    });
}

/// "Buscar actualizaciones" from the tray: runs the check, then says how it ended.
fn check_updates_from_tray(app: &AppHandle) {
    let app = app.clone();
    tauri::async_runtime::spawn(async move {
        updater::run_check(&app, CheckTrigger::Manual).await;
        // When the automatic check was already running, run_check returned at once: wait for that
        // one to end and answer with its result, so the click is never left without a reply.
        let snapshot = update_window::snapshot_after_check(
            || updater::snapshot(&app),
            update_window::CHECK_POLL,
            update_window::CHECK_WAIT_LIMIT,
        )
        .await;
        match update_window::manual_check_feedback(&snapshot) {
            ManualCheckFeedback::OpenWindow => update_window::show(&app),
            ManualCheckFeedback::Notify(text) => {
                let title = localization::t(keys::TRAY_CHECK_UPDATES);
                if !crate::notifications::show_now(&app, title, text).await {
                    logging::warn("[tray] the system did not show the update check result");
                }
            }
            ManualCheckFeedback::Nothing => {}
        }
    });
}

fn pause_from_tray(app: &AppHandle) {
    let item = lock(&TRAY_SHOWN_PAUSE_ITEM).clone();
    let item = item.or_else(|| lock(&TRAY_PAUSE_ITEM).clone());
    let checked = item.and_then(|item| item.is_checked().ok());
    let cached = lock(&TRAY_STATE).as_ref().is_some_and(|state| state.paused);
    let paused = tray_state::pause_target(checked, cached);
    let handle = app.clone();
    run_tray_action(app, async move {
        host::set_deck_paused(&handle, paused).await
    });
}

fn handle_tray_menu_event(app: &AppHandle, id: &str) {
    match id {
        tray_state::ID_OPEN_EDITOR => show_main_window(app),
        tray_state::ID_PAIR => open_pair_dialog(app),
        tray_state::ID_UPDATE => update_window::show(app),
        tray_state::ID_CHECK_UPDATES => check_updates_from_tray(app),
        tray_state::ID_PAUSE => pause_from_tray(app),
        tray_state::ID_QUIT => crate::request_quit(app),
        other => {
            if let Some(profile) = tray_state::profile_id_from_menu_id(other) {
                let profile = profile.to_string();
                show_profile_choice(app, &profile);
                let handle = app.clone();
                run_tray_action(app, async move {
                    host::set_active_profile(&handle, &profile).await
                });
            }
        }
    }
}

pub fn sync_tray_update(app: &AppHandle, version: Option<&str>) {
    let badge_changed = {
        let mut current = lock(&TRAY_UPDATE_VERSION);
        if current.as_deref() == version {
            return;
        }
        let badge_changed = current.is_some() != version.is_some();
        *current = version.map(str::to_string);
        badge_changed
    };
    let tooltip = match version {
        Some(version) => localization::t_args(
            keys::TRAY_UPDATE_AVAILABLE_TOOLTIP,
            &[("version", version)],
        ),
        None => TRAY_TOOLTIP.to_string(),
    };
    dispatch_to_main_thread(app, "update the tray tooltip", {
        let app = app.clone();
        move || {
            if let Some(tray) = app.tray_by_id(TRAY_ID) {
                let _ = tray.set_tooltip(Some(tooltip));
            }
        }
    });
    rebuild_tray_menu(app);
    if badge_changed {
        apply_tray_icon(app, *lock(&TRAY_THEME), version.is_some());
    }
}

pub fn setup_tray(app: &AppHandle) -> tauri::Result<()> {
    let theme = system_theme();
    *lock(&TRAY_THEME) = theme;
    let (menu, pause) = tray_menu(app, &TrayState::offline(), None)?;
    *lock(&TRAY_PAUSE_ITEM) = pause;

    let icon = tray_icon_for(theme, false)?;

    let mut builder = TrayIconBuilder::with_id(TRAY_ID)
        .icon(icon)
        .icon_as_template(cfg!(target_os = "macos"))
        .tooltip(TRAY_TOOLTIP)
        .menu(&menu)
        .on_menu_event(|app, event| handle_tray_menu_event(app, event.id().as_ref()))
        .on_tray_icon_event(|tray, event| match event {
            TrayIconEvent::Enter { .. } => {
                sync_tray_theme(tray.app_handle());
                refresh_tray_throttled(tray.app_handle());
            }
            TrayIconEvent::Click {
                button: MouseButton::Left,
                button_state: MouseButtonState::Up,
                ..
            } if !cfg!(target_os = "macos") => show_main_window(tray.app_handle()),
            _ => {}
        });

    if !cfg!(target_os = "macos") {
        builder = builder.show_menu_on_left_click(false);
    }

    builder.build(app)?;
    refresh_tray(app);
    #[cfg(windows)]
    watch_tray_window(app);
    Ok(())
}

#[cfg(windows)]
static TRAY_APP: OnceLock<AppHandle> = OnceLock::new();

/// Any id that is not muda's: both subclasses live on the same window.
#[cfg(windows)]
const TRAY_SUBCLASS_ID: usize = 0x4c44_5452;

/// Subclasses the tray's hidden window. It owns the popup menu and, being top level, gets the
/// system's setting broadcasts: it tells when the menu opens and closes and when the light or
/// dark mode changes.
#[cfg(windows)]
fn watch_tray_window(app: &AppHandle) {
    use windows::Win32::Foundation::HWND;
    use windows::Win32::UI::Shell::SetWindowSubclass;

    let Some(tray) = app.tray_by_id(TRAY_ID) else {
        return;
    };
    let _ = TRAY_APP.set(app.clone());
    let handle = match tray.with_inner_tray_icon(|inner| inner.window_handle() as isize) {
        Ok(handle) => handle,
        Err(error) => {
            logging::error(&format!("[tray] could not reach the tray window: {error}"));
            return;
        }
    };
    // SAFETY: the handle is the tray icon's own window, which lives as long as the tray icon,
    // and this runs on the thread that created it, as SetWindowSubclass requires.
    let watched = unsafe {
        SetWindowSubclass(
            HWND(handle as *mut _),
            Some(tray_window_proc),
            TRAY_SUBCLASS_ID,
            0,
        )
    };
    if !watched.as_bool() {
        logging::error("[tray] could not watch the tray window");
    }
}

#[cfg(windows)]
unsafe extern "system" fn tray_window_proc(
    hwnd: windows::Win32::Foundation::HWND,
    message: u32,
    wparam: windows::Win32::Foundation::WPARAM,
    lparam: windows::Win32::Foundation::LPARAM,
    _subclass: usize,
    _data: usize,
) -> windows::Win32::Foundation::LRESULT {
    use windows::core::PCWSTR;
    use windows::Win32::UI::Shell::DefSubclassProc;
    use windows::Win32::UI::WindowsAndMessaging::{WM_ENTERMENULOOP, WM_EXITMENULOOP};

    match message {
        WM_ENTERMENULOOP => {
            lock(&TRAY_MENU_GATE)
                .get_or_insert_with(MenuGate::default)
                .opened();
            let shown = lock(&TRAY_PAUSE_ITEM).clone();
            *lock(&TRAY_SHOWN_PAUSE_ITEM) = shown;
        }
        WM_EXITMENULOOP => {
            let pending = lock(&TRAY_MENU_GATE)
                .get_or_insert_with(MenuGate::default)
                .closed();
            if let (true, Some(app)) = (pending, TRAY_APP.get()) {
                rebuild_tray_menu(app);
            }
        }
        _ if message == tray_state::WM_SETTINGCHANGE && lparam.0 != 0 => {
            // SAFETY: for WM_SETTINGCHANGE a non-zero lParam points to a NUL-terminated string
            // the sender owns for the duration of this call.
            let setting = unsafe { PCWSTR(lparam.0 as *const u16).to_string() }.ok();
            if tray_state::is_theme_change(message, setting.as_deref()) {
                if let Some(app) = TRAY_APP.get() {
                    sync_tray_theme(app);
                }
            }
        }
        _ => {}
    }
    // SAFETY: forwards the message, unchanged, to the next procedure in the subclass chain.
    unsafe { DefSubclassProc(hwnd, message, wparam, lparam) }
}

pub fn show_error_dialog(app: &AppHandle, title: &str, message: &str) {
    logging::error(&format!("[dialog] {title}: {message}"));
    app.dialog()
        .message(message)
        .title(title)
        .kind(MessageDialogKind::Error)
        .blocking_show();
}

#[cfg(test)]
mod tests {
    use super::*;

    fn production_source() -> &'static str {
        include_str!("window.rs")
            .split("#[cfg(test)]")
            .next()
            .expect("splitting on the test module always yields a first part")
    }

    #[test]
    fn host_down_says_the_service_is_not_responding_not_no_phone() {
        let labels = tray_labels();
        assert_eq!(
            labels.host_unreachable,
            localization::t(keys::TRAY_HOST_UNREACHABLE)
        );
        assert_ne!(labels.host_unreachable, labels.no_phone);
    }

    #[test]
    fn the_up_to_date_tray_icon_is_the_shipped_artwork() {
        let shipped = Image::from_bytes(TRAY_ICON).expect("the tray icon decodes");
        let icon = tray_icon_for(TrayTheme::Default, false).expect("the tray icon builds");
        assert_eq!(icon.rgba(), shipped.rgba());
    }

    #[test]
    fn the_update_badge_only_covers_the_top_right_corner() {
        let shipped = Image::from_bytes(TRAY_ICON).expect("the tray icon decodes");
        let badged = tray_icon_for(TrayTheme::Default, true).expect("the badged tray icon builds");
        let (width, height) = (shipped.width(), shipped.height());
        assert_eq!((badged.width(), badged.height()), (width, height));
        assert_ne!(badged.rgba(), shipped.rgba());
        for (i, (a, b)) in badged
            .rgba()
            .chunks(4)
            .zip(shipped.rgba().chunks(4))
            .enumerate()
        {
            let (x, y) = (i as u32 % width, i as u32 / width);
            if x * 5 < width * 2 || y * 5 >= height * 3 {
                assert_eq!(a, b, "pixel {x},{y} outside the badge corner changed");
            }
        }
    }

    #[test]
    fn the_tray_icon_is_never_replaced_without_its_template_flag() {
        assert!(!production_source().contains(".set_icon("));
        assert!(production_source().contains(".set_icon_with_as_template("));
    }

    #[test]
    fn packaged_window_url_is_cache_busted_by_version() {
        assert_eq!(
            packaged_window_url(51000, "3.0.0-beta.7", None),
            "http://127.0.0.1:51000/admin?v=3.0.0-beta.7"
        );
    }

    #[test]
    fn packaged_window_url_enters_through_the_session_code() {
        assert_eq!(
            packaged_window_url(51000, "3.0.0-beta.7+build.5", Some("1.ab.cd")),
            "http://127.0.0.1:51000/api/auth/loopback-session?code=1.ab.cd&v=3.0.0-beta.7%2Bbuild.5"
        );
    }

    #[test]
    fn packaged_window_url_differs_between_versions() {
        assert_ne!(
            packaged_window_url(51000, "3.0.0-beta.6", None),
            packaged_window_url(51000, "3.0.0-beta.7", None)
        );
    }

    #[test]
    fn packaged_window_url_differs_for_the_same_package_version_across_release_versions() {
        let url_42 = packaged_window_url(
            51000,
            &updater::current_version_for("3.0.0-beta.42", "3.0.0"),
            None,
        );
        let url_43 = packaged_window_url(
            51000,
            &updater::current_version_for("3.0.0-beta.43", "3.0.0"),
            None,
        );
        assert_ne!(url_42, url_43);
    }

    #[test]
    fn packaged_window_url_origin_is_unchanged_by_the_cache_bust() {
        // The query string must not change the origin (scheme://host:port), or
        // localStorage/cookies and the runtime IPC capability would not survive.
        let url: tauri::Url = packaged_window_url(51000, "3.0.0-beta.7", None)
            .parse()
            .unwrap();
        assert_eq!(url.authority(), "127.0.0.1:51000");
    }

    #[cfg(target_os = "macos")]
    #[test]
    fn traffic_lights_are_centered_in_the_status_bar() {
        let position = traffic_light_position(STATUS_BAR_HEIGHT);

        let top = position.y - WINDOW_BUTTON_CONTAINER_OFFSET;
        let bottom = STATUS_BAR_HEIGHT - (top + WINDOW_BUTTON_SIZE);
        assert_eq!(top, bottom);
        assert_eq!(top, 19.0);
    }

    #[cfg(target_os = "macos")]
    #[test]
    fn status_bar_height_matches_the_rendered_bar() {
        assert_eq!(STATUS_BAR_HEIGHT, 52.0);
    }

    #[cfg(target_os = "macos")]
    #[test]
    fn traffic_lights_are_inset_from_the_left_as_far_as_from_the_top() {
        for height in [28.0, 48.0, STATUS_BAR_HEIGHT, 96.0] {
            let position = traffic_light_position(height);

            let top = position.y - WINDOW_BUTTON_CONTAINER_OFFSET;
            assert_eq!(position.x, top, "height {height}");
        }
    }

    #[cfg(target_os = "macos")]
    #[test]
    fn traffic_lights_sit_19pt_into_the_status_bar_corner() {
        let position = traffic_light_position(STATUS_BAR_HEIGHT);

        assert_eq!(position.x, 19.0);
        assert_eq!(position.y, 28.0);
    }

    #[test]
    fn the_window_is_centered_before_it_is_built() {
        let source = production_source();

        let center = source
            .find(".center()")
            .expect("create_main_window must center the window on first launch");
        let build = source
            .find("builder.build()")
            .expect("create_main_window must build the window");
        assert!(
            center < build,
            "centering must happen on the builder, before build() is called"
        );
    }

    #[test]
    fn saved_geometry_is_restored_after_the_window_is_built() {
        let source = production_source();

        let build = source
            .find("builder.build()")
            .expect("create_main_window must build the window");
        let restore = source
            .find("window_state::restore_geometry(&window)")
            .expect("create_main_window must restore the saved geometry");
        assert!(
            build < restore,
            "geometry can only be restored once the window exists"
        );
    }

    #[test]
    fn closing_flushes_the_window_state_before_the_window_is_destroyed() {
        let source = production_source();

        let close_requested = source
            .find("tauri::WindowEvent::CloseRequested")
            .expect("window.rs must handle CloseRequested");
        let flush = source
            .find("window_state::flush(&app)")
            .expect("CloseRequested must flush the window state");
        let destroyed = source
            .find("tauri::WindowEvent::Destroyed")
            .expect("window.rs must handle Destroyed");
        assert!(
            close_requested < destroyed,
            "CloseRequested must be handled before Destroyed, while geometry is still readable"
        );
        assert!(
            close_requested < flush && flush < destroyed,
            "the flush call must live inside the CloseRequested arm"
        );
    }

    #[test]
    fn reveal_applies_the_maximized_state_before_showing_the_window() {
        let source = production_source();

        let reveal = source
            .split("pub fn reveal")
            .nth(1)
            .and_then(|rest| rest.split("pub fn show_main_window").next())
            .expect("window.rs must define reveal before show_main_window");
        let maximize = reveal
            .find("restore_maximized")
            .expect("reveal must restore the maximized state");
        let show = reveal
            .find("window.show()")
            .expect("reveal must show the window");
        assert!(
            maximize < show,
            "the maximized state must be applied before the window is shown"
        );
    }

    #[test]
    fn context_menu_disabled_only_in_packaged_builds() {
        assert!(should_disable_context_menu(true, false));
        assert!(!should_disable_context_menu(false, false));
        assert!(!should_disable_context_menu(true, true));
        assert!(!should_disable_context_menu(false, true));
    }

    #[test]
    fn closing_tears_the_webview_down_instead_of_hiding_it() {
        let source = production_source();

        assert!(
            !source.contains("api.prevent_close()"),
            "closing must not be intercepted, or the WebView stays resident"
        );
        assert!(
            !source.contains("window.hide()"),
            "nothing may hide the main window in place of destroying it"
        );
        assert!(source.contains("tauri::WindowEvent::Destroyed"));
    }

    #[test]
    fn closing_drops_the_dock_icon_only_when_the_preference_is_on() {
        let source = production_source();

        let destroy_handler = source
            .split("tauri::WindowEvent::Destroyed")
            .nth(1)
            .and_then(|rest| rest.split("tauri::WindowEvent::DragDrop").next())
            .expect("window.rs must handle Destroyed before DragDrop");
        let guard = destroy_handler
            .find("crate::dock_icon::is_enabled(&app)")
            .expect("closing must consult the stored preference");
        let accessory = destroy_handler
            .find("tauri::ActivationPolicy::Accessory")
            .expect("closing must be able to drop the dock icon");
        assert!(
            guard < accessory,
            "the dock icon may only be dropped when the preference says so"
        );

        assert_eq!(
            source
                .matches("set_activation_policy(tauri::ActivationPolicy::Accessory)")
                .count(),
            2
        );
    }

    #[test]
    fn destroying_the_window_clears_the_loaded_flag() {
        let source = production_source();

        let destroy_handler = source
            .split("tauri::WindowEvent::Destroyed")
            .nth(1)
            .and_then(|rest| rest.split("tauri::WindowEvent::DragDrop").next())
            .expect("window.rs must handle Destroyed before DragDrop");
        assert!(destroy_handler.contains("MAIN_WINDOW_LOADED.store(false"));
    }

    #[test]
    fn the_loaded_flag_follows_the_page_rather_than_the_window() {
        assert!(!is_main_window_loaded());

        mark_main_window_loaded();
        assert!(is_main_window_loaded());

        MAIN_WINDOW_LOADED.store(false, Ordering::SeqCst);
        assert!(!is_main_window_loaded());
    }

    #[test]
    fn showing_the_window_always_restores_the_dock_icon() {
        let source = production_source();

        let show = source
            .split("pub fn show_main_window")
            .nth(1)
            .expect("window.rs must define show_main_window");
        let restore = show
            .find("set_activation_policy(tauri::ActivationPolicy::Regular)")
            .expect("show_main_window must restore the Regular activation policy");
        let show_call = show
            .find("window.show()")
            .expect("show_main_window must show the window");
        assert!(
            restore < show_call,
            "the policy must be restored before the window is shown"
        );
        assert!(!show[..restore].contains("dock_icon"));
    }

    #[test]
    fn external_links_script_routes_links_to_the_os_browser() {
        // Regression guard for issue #133: the WebView drops every new-window
        // request, so both entry points (window.open and a plain link click) have
        // to end up at the open_external command instead.
        assert!(EXTERNAL_LINKS_SCRIPT.contains("open_external"));
        assert!(EXTERNAL_LINKS_SCRIPT.contains("window.open = function"));
        assert!(EXTERNAL_LINKS_SCRIPT.contains("addEventListener('click'"));
        assert!(EXTERNAL_LINKS_SCRIPT.contains("addEventListener('auxclick'"));
    }

    #[test]
    fn external_links_script_leaves_handled_events_alone() {
        assert!(EXTERNAL_LINKS_SCRIPT.contains("event.defaultPrevented"));
        // Same-origin URLs belong to the app and must not leave the window.
        assert!(EXTERNAL_LINKS_SCRIPT.contains("window.location.origin"));
    }

    #[test]
    fn disable_context_menu_script_cancels_the_native_default() {
        assert!(DISABLE_CONTEXT_MENU_SCRIPT.contains("contextmenu"));
        assert!(DISABLE_CONTEXT_MENU_SCRIPT.contains("preventDefault"));
    }

    fn body_of(source: &str, signature: &str) -> String {
        let source = source.replace("\r\n", "\n");
        let rest = source
            .split(signature)
            .nth(1)
            .unwrap_or_else(|| panic!("window.rs must define {signature}"));
        rest.split("\n}\n").next().unwrap().to_string()
    }

    #[test]
    fn the_tray_loads_the_host_state_as_soon_as_it_is_set_up() {
        let setup = body_of(production_source(), "pub fn setup_tray");
        assert!(
            setup.contains("refresh_tray("),
            "the tray starts from the offline state and must not wait for a hover"
        );
    }

    #[test]
    fn a_refresh_after_startup_is_forced_past_the_hover_throttle() {
        let refresh = body_of(production_source(), "pub fn refresh_tray");
        assert!(refresh.contains("force("));
        assert!(refresh.contains("reload_tray_state("));
    }

    #[test]
    fn picking_a_profile_redraws_the_menu_before_the_host_answers() {
        let handler = body_of(production_source(), "fn handle_tray_menu_event");
        let redraw = handler
            .find("show_profile_choice(")
            .expect("a profile click must redraw the tray menu at once");
        let action = handler
            .find("run_tray_action(")
            .expect("a profile click still asks the host");
        let switch = handler
            .find("set_active_profile")
            .expect("a profile click switches the profile in the host");
        assert!(redraw < action && action < switch);
    }

    #[test]
    fn the_profile_choice_updates_the_cached_state_and_rebuilds() {
        let choice = body_of(production_source(), "fn show_profile_choice");
        assert!(choice.contains("with_active_profile("));
        assert!(choice.contains("rebuild_tray_menu("));
    }
}
