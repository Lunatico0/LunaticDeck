//! Pure logic behind the native tray menu: the host's tray state, the menu model built from it, the
//! refresh throttle and the icon choice by system theme. No Tauri calls live here, so all of it is
//! unit tested; `window.rs` turns the model into native items.

use serde::Deserialize;

pub const ID_UPDATE: &str = "update";
pub const ID_OPEN_EDITOR: &str = "show";
pub const ID_PAIR: &str = "pair";
pub const ID_PAUSE: &str = "pause";
pub const ID_CHECK_UPDATES: &str = "check-updates";
pub const ID_QUIT: &str = "quit";
pub const ID_PROFILE_PREFIX: &str = "profile:";

pub const REFRESH_THROTTLE_MS: u64 = 5_000;

#[derive(Debug, Clone, PartialEq, Eq, Deserialize)]
pub struct TrayProfile {
    pub id: String,
    pub name: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Deserialize)]
struct TrayPhone {
    name: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "camelCase")]
struct TrayStateWire {
    paused: bool,
    phone: Option<TrayPhone>,
    profiles: Vec<TrayProfile>,
    active_profile_id: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default)]
pub struct TrayState {
    pub paused: bool,
    pub phone_name: Option<String>,
    pub profiles: Vec<TrayProfile>,
    pub active_profile_id: Option<String>,
    /// False only for the state the tray falls back to when the host did not answer.
    pub host_reachable: bool,
}

impl TrayState {
    /// What the menu shows while the host cannot be reached.
    pub fn offline() -> Self {
        Self::default()
    }

    /// The state right after the user picks a profile, before the host has answered: only that one
    /// is the active profile, so the menu never shows two ticks or none.
    pub fn with_active_profile(&self, profile_id: &str) -> Self {
        Self {
            active_profile_id: Some(profile_id.to_string()),
            ..self.clone()
        }
    }

    pub fn parse(json: &str) -> Option<Self> {
        let wire: TrayStateWire = serde_json::from_str(json).ok()?;
        Some(Self {
            paused: wire.paused,
            phone_name: wire.phone.map(|phone| phone.name),
            profiles: wire.profiles,
            active_profile_id: wire.active_profile_id,
            host_reachable: true,
        })
    }
}

pub struct Labels {
    pub header: String,
    pub no_phone: String,
    pub host_unreachable: String,
    pub phone_connected: Box<dyn Fn(&str) -> String>,
    pub open_editor: String,
    pub pair_phone: String,
    pub active_profile: String,
    pub pause: String,
    pub check_updates: String,
    pub quit: String,
    pub update_to: Box<dyn Fn(&str) -> String>,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum MenuEntry {
    Separator,
    /// Disabled, informational line.
    Label { text: String },
    Action { id: String, text: String, enabled: bool },
    Update { id: String, text: String },
    Check { id: String, text: String, checked: bool, enabled: bool },
    Submenu { text: String, enabled: bool, items: Vec<ProfileEntry> },
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ProfileEntry {
    pub id: String,
    pub text: String,
    pub checked: bool,
}

pub fn build_menu(
    state: &TrayState,
    labels: &Labels,
    update_version: Option<&str>,
) -> Vec<MenuEntry> {
    // Pairing, profiles and pause are host calls: with the host down they would only fail.
    let host = state.host_reachable;
    let phone = match &state.phone_name {
        _ if !host => labels.host_unreachable.clone(),
        Some(name) => (labels.phone_connected)(name),
        None => labels.no_phone.clone(),
    };
    let items = state
        .profiles
        .iter()
        .map(|profile| ProfileEntry {
            id: format!("{ID_PROFILE_PREFIX}{}", profile.id),
            text: profile.name.clone(),
            checked: state.active_profile_id.as_deref() == Some(profile.id.as_str()),
        })
        .collect::<Vec<_>>();
    let action = |id: &str, text: &str, enabled: bool| MenuEntry::Action {
        id: id.to_string(),
        text: text.to_string(),
        enabled,
    };

    let mut menu = vec![
        MenuEntry::Label {
            text: labels.header.clone(),
        },
        MenuEntry::Label { text: phone },
        MenuEntry::Separator,
        action(ID_OPEN_EDITOR, &labels.open_editor, true),
        action(ID_PAIR, &labels.pair_phone, host),
        MenuEntry::Submenu {
            text: labels.active_profile.clone(),
            // Switching profiles only matters with a phone showing the deck.
            enabled: host && state.phone_name.is_some() && !items.is_empty(),
            items,
        },
        MenuEntry::Check {
            id: ID_PAUSE.to_string(),
            text: labels.pause.clone(),
            checked: state.paused,
            enabled: host,
        },
        MenuEntry::Separator,
    ];
    if let Some(version) = update_version {
        menu.push(MenuEntry::Update {
            id: ID_UPDATE.to_string(),
            text: (labels.update_to)(version),
        });
    }
    menu.push(action(ID_CHECK_UPDATES, &labels.check_updates, true));
    menu.push(action(ID_QUIT, &labels.quit, true));
    menu
}

pub fn profile_id_from_menu_id(menu_id: &str) -> Option<&str> {
    menu_id.strip_prefix(ID_PROFILE_PREFIX)
}

#[derive(Debug, Default)]
pub struct RefreshGate {
    last_ms: Option<u64>,
}

impl RefreshGate {
    pub fn allow(&mut self, now_ms: u64) -> bool {
        let open = self
            .last_ms
            .is_none_or(|last| now_ms.saturating_sub(last) >= REFRESH_THROTTLE_MS);
        if open {
            self.last_ms = Some(now_ms);
        }
        open
    }

    /// An explicit refresh (after a menu action) always runs and restarts the throttle window.
    pub fn force(&mut self, now_ms: u64) {
        self.last_ms = Some(now_ms);
    }
}

/// Numbers each host refresh so a slow, older answer never overwrites a newer one.
#[derive(Debug, Default)]
pub struct RefreshGeneration {
    started: u64,
    applied: u64,
}

impl RefreshGeneration {
    pub fn begin(&mut self) -> u64 {
        self.started += 1;
        self.started
    }

    /// True when this answer is newer than the last one applied; it then becomes the applied one.
    pub fn accept(&mut self, generation: u64) -> bool {
        if generation <= self.applied {
            return false;
        }
        self.applied = generation;
        true
    }
}

/// Holds menu swaps while the tray menu is open: replacing it under the user's pointer closes it
/// or loses the click. The swap runs once the menu closes.
#[derive(Debug, Default)]
pub struct MenuGate {
    open: bool,
    pending: bool,
}

impl MenuGate {
    /// True when the new menu can be set now; false when it has to wait for `closed`.
    pub fn offer(&mut self) -> bool {
        if self.open {
            self.pending = true;
        }
        !self.open
    }

    pub fn opened(&mut self) {
        self.open = true;
    }

    /// True when a swap was held while the menu was open and has to run now.
    pub fn closed(&mut self) -> bool {
        self.open = false;
        std::mem::take(&mut self.pending)
    }
}

/// What "Pausar el deck" asks for. The click already toggled the check item, so its state is the
/// user's choice; the cached host state can be older than what the open menu shows.
pub fn pause_target(item_checked: Option<bool>, cached_paused: bool) -> bool {
    item_checked.unwrap_or(!cached_paused)
}

/// `WM_SETTINGCHANGE`, kept here so the decision below is tested on every platform.
pub const WM_SETTINGCHANGE: u32 = 0x001A;

/// Windows broadcasts `WM_SETTINGCHANGE` with "ImmersiveColorSet" when the light or dark mode
/// changes: that is when the tray icon has to follow the taskbar.
pub fn is_theme_change(message: u32, setting: Option<&str>) -> bool {
    message == WM_SETTINGCHANGE && setting == Some("ImmersiveColorSet")
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TrayTheme {
    /// Icon for a dark taskbar (light glyph): `tray-dark.ico`.
    Dark,
    /// Icon for a light taskbar (dark glyph): `tray-light.ico`.
    Light,
    /// Registry value missing or unreadable: the opaque `icon.ico`.
    Default,
}

pub fn theme_from_registry(system_uses_light_theme: Option<u32>) -> TrayTheme {
    match system_uses_light_theme {
        Some(0) => TrayTheme::Dark,
        Some(_) => TrayTheme::Light,
        None => TrayTheme::Default,
    }
}

/// `SystemUsesLightTheme` of the current user: 1 for a light taskbar, 0 for a dark one. `None` when
/// the value is missing, which is how Windows builds before 1903 report their always dark taskbar.
#[cfg(windows)]
pub fn read_system_uses_light_theme() -> Option<u32> {
    use windows::core::w;
    use windows::Win32::System::Registry::{RegGetValueW, HKEY_CURRENT_USER, RRF_RT_REG_DWORD};

    let mut data = 0u32;
    let mut size = std::mem::size_of::<u32>() as u32;
    // SAFETY: `data` and `size` outlive the call and `size` is the byte length of `data`, which
    // is what RegGetValueW writes into for a REG_DWORD.
    let status = unsafe {
        RegGetValueW(
            HKEY_CURRENT_USER,
            w!(r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"),
            w!("SystemUsesLightTheme"),
            RRF_RT_REG_DWORD,
            None,
            Some(std::ptr::addr_of_mut!(data).cast()),
            Some(&mut size),
        )
    };
    status.is_ok().then_some(data)
}

/// What "Emparejar teléfono" runs in the open editor: Devices with the pairing dialog open. The
/// editor routes by hash (`withHashLocation`), so the route goes after `#`; pushing it and firing
/// `popstate` lets the router move there without reloading the app.
pub const PAIR_SCRIPT: &str = "(function () { var target = window.location.pathname + window.location.search + '#/devices?pair=1'; window.history.pushState(null, '', target); window.dispatchEvent(new PopStateEvent('popstate', { state: null }));})();";

const PNG_SIGNATURE: [u8; 4] = [0x89, b'P', b'N', b'G'];

/// The PNG frame of the given size embedded in an ICO file.
pub fn png_frame(ico: &[u8], size: u32) -> Option<&[u8]> {
    let word = |at: usize| Some(u16::from_le_bytes(ico.get(at..at + 2)?.try_into().ok()?));
    let dword = |at: usize| Some(u32::from_le_bytes(ico.get(at..at + 4)?.try_into().ok()?));
    if word(0)? != 0 || word(2)? != 1 {
        return None;
    }
    (0..usize::from(word(4)?)).find_map(|index| {
        let entry = 6 + index * 16;
        let side = match *ico.get(entry)? {
            0 => 256,
            width => u32::from(width),
        };
        let length = usize::try_from(dword(entry + 8)?).ok()?;
        let offset = usize::try_from(dword(entry + 12)?).ok()?;
        let data = ico.get(offset..offset.checked_add(length)?)?;
        (side == size && data.starts_with(&PNG_SIGNATURE)).then_some(data)
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn labels() -> Labels {
        Labels {
            header: "LunaticDeck".into(),
            no_phone: "Sin teléfono".into(),
            host_unreachable: "El servicio de LunaticDeck no responde".into(),
            phone_connected: Box::new(|name| format!("{name} conectado")),
            open_editor: "Abrir editor".into(),
            pair_phone: "Emparejar teléfono".into(),
            active_profile: "Perfil activo".into(),
            pause: "Pausar el deck".into(),
            check_updates: "Buscar actualizaciones".into(),
            quit: "Salir".into(),
            update_to: Box::new(|version| format!("Actualizar a {version}")),
        }
    }

    fn online() -> TrayState {
        TrayState::parse(
            r#"{"paused":true,"phone":{"name":"Galaxy A12"},
                "profiles":[{"id":"a","name":"Streaming"},{"id":"b","name":"Trabajo"}],
                "activeProfileId":"b"}"#,
        )
        .expect("valid state")
    }

    fn texts(entries: &[MenuEntry]) -> Vec<String> {
        entries
            .iter()
            .map(|entry| match entry {
                MenuEntry::Separator => "-".into(),
                MenuEntry::Label { text }
                | MenuEntry::Action { text, .. }
                | MenuEntry::Update { text, .. }
                | MenuEntry::Check { text, .. }
                | MenuEntry::Submenu { text, .. } => text.clone(),
            })
            .collect()
    }

    #[test]
    fn parses_the_host_contract() {
        let state = online();
        assert!(state.paused);
        assert_eq!(state.phone_name.as_deref(), Some("Galaxy A12"));
        assert_eq!(state.profiles.len(), 2);
        assert_eq!(state.active_profile_id.as_deref(), Some("b"));
    }

    #[test]
    fn a_null_phone_and_active_profile_parse() {
        let state = TrayState::parse(
            r#"{"paused":false,"phone":null,"profiles":[],"activeProfileId":null}"#,
        )
        .expect("valid state");
        assert_eq!(state.phone_name, None);
        assert_eq!(state.active_profile_id, None);
    }

    #[test]
    fn garbage_does_not_parse() {
        assert_eq!(TrayState::parse("not json"), None);
        assert_eq!(TrayState::parse(r#"{"paused":true}"#), None);
    }

    #[test]
    fn the_menu_follows_the_windows_doc_order() {
        let menu = build_menu(&online(), &labels(), None);
        assert_eq!(
            texts(&menu),
            [
                "LunaticDeck",
                "Galaxy A12 conectado",
                "-",
                "Abrir editor",
                "Emparejar teléfono",
                "Perfil activo",
                "Pausar el deck",
                "-",
                "Buscar actualizaciones",
                "Salir",
            ]
        );
    }

    #[test]
    fn the_header_and_phone_status_are_plain_labels() {
        let menu = build_menu(&online(), &labels(), None);
        assert!(matches!(&menu[0], MenuEntry::Label { text } if text == "LunaticDeck"));
        assert!(matches!(&menu[1], MenuEntry::Label { text } if text == "Galaxy A12 conectado"));
    }

    #[test]
    fn the_active_profile_is_checked_and_ids_are_prefixed() {
        let menu = build_menu(&online(), &labels(), None);
        let Some(MenuEntry::Submenu { enabled, items, .. }) = menu
            .iter()
            .find(|entry| matches!(entry, MenuEntry::Submenu { .. }))
        else {
            panic!("no profile submenu");
        };
        assert!(*enabled);
        assert_eq!(items.len(), 2);
        assert_eq!(items[0].id, "profile:a");
        assert!(!items[0].checked);
        assert_eq!(items[1].id, "profile:b");
        assert!(items[1].checked);
        assert_eq!(profile_id_from_menu_id("profile:b"), Some("b"));
        assert_eq!(profile_id_from_menu_id("quit"), None);
    }

    #[test]
    fn pause_is_a_check_item_that_mirrors_the_host() {
        let paused = build_menu(&online(), &labels(), None);
        let running = build_menu(&TrayState::offline(), &labels(), None);
        let check = |menu: &[MenuEntry]| {
            menu.iter()
                .find_map(|entry| match entry {
                    MenuEntry::Check { id, checked, .. } if id == ID_PAUSE => Some(*checked),
                    _ => None,
                })
                .expect("pause item")
        };
        assert!(check(&paused));
        assert!(!check(&running));
    }

    #[test]
    fn host_down_still_builds_the_menu() {
        let menu = build_menu(&TrayState::offline(), &labels(), None);
        let Some(MenuEntry::Submenu { enabled, items, .. }) = menu
            .iter()
            .find(|entry| matches!(entry, MenuEntry::Submenu { .. }))
        else {
            panic!("no profile submenu");
        };
        assert!(!*enabled);
        assert!(items.is_empty());
        assert_eq!(menu.len(), 10);
    }

    #[test]
    fn an_available_update_sits_above_the_search_item() {
        let menu = build_menu(&online(), &labels(), Some("0.2.0"));
        let all = texts(&menu);
        let update = all
            .iter()
            .position(|t| t == "Actualizar a 0.2.0")
            .expect("update");
        let search = all
            .iter()
            .position(|t| t == "Buscar actualizaciones")
            .expect("search");
        assert_eq!(update + 1, search);
        assert!(matches!(&menu[update], MenuEntry::Update { id, .. } if id == ID_UPDATE));
    }

    #[test]
    fn the_throttle_lets_the_first_refresh_through_then_waits_five_seconds() {
        let mut gate = RefreshGate::default();
        assert!(gate.allow(1_000));
        assert!(!gate.allow(1_000 + REFRESH_THROTTLE_MS - 1));
        assert!(gate.allow(1_000 + REFRESH_THROTTLE_MS));
    }

    #[test]
    fn a_forced_refresh_restarts_the_window() {
        let mut gate = RefreshGate::default();
        assert!(gate.allow(0));
        gate.force(3_000);
        assert!(!gate.allow(3_000 + REFRESH_THROTTLE_MS - 1));
        assert!(gate.allow(3_000 + REFRESH_THROTTLE_MS));
    }

    #[test]
    fn pairing_switches_the_hash_route_without_reloading_the_editor() {
        assert!(PAIR_SCRIPT.contains(
            "window.location.pathname + window.location.search + '#/devices?pair=1'"
        ));
        assert!(PAIR_SCRIPT.contains("window.history.pushState("));
        assert!(PAIR_SCRIPT.contains("new PopStateEvent('popstate'"));
        for reload in ["location.href =", "location.assign", "location.replace", "reload("] {
            assert!(!PAIR_SCRIPT.contains(reload), "the script reloads the editor: {reload}");
        }
    }

    fn enabled_of(menu: &[MenuEntry], wanted: &str) -> bool {
        menu.iter()
            .find_map(|entry| match entry {
                MenuEntry::Action { id, enabled, .. } | MenuEntry::Check { id, enabled, .. }
                    if id == wanted =>
                {
                    Some(*enabled)
                }
                _ => None,
            })
            .unwrap_or_else(|| panic!("no {wanted} item"))
    }

    fn submenu_enabled(menu: &[MenuEntry]) -> bool {
        menu.iter()
            .find_map(|entry| match entry {
                MenuEntry::Submenu { enabled, .. } => Some(*enabled),
                _ => None,
            })
            .expect("profile submenu")
    }

    #[test]
    fn only_a_parsed_host_answer_counts_as_reachable() {
        assert!(online().host_reachable);
        assert!(!TrayState::offline().host_reachable);
    }

    #[test]
    fn host_down_says_the_service_is_not_responding_and_disables_what_needs_it() {
        let menu = build_menu(&TrayState::offline(), &labels(), None);
        assert!(matches!(
            &menu[1],
            MenuEntry::Label { text } if text == "El servicio de LunaticDeck no responde"
        ));
        assert!(!enabled_of(&menu, ID_PAIR));
        assert!(!enabled_of(&menu, ID_PAUSE));
        assert!(!submenu_enabled(&menu));
        assert!(enabled_of(&menu, ID_OPEN_EDITOR));
        assert!(enabled_of(&menu, ID_CHECK_UPDATES));
        assert!(enabled_of(&menu, ID_QUIT));
    }

    #[test]
    fn a_reachable_host_enables_every_action() {
        let menu = build_menu(&online(), &labels(), None);
        for id in [ID_OPEN_EDITOR, ID_PAIR, ID_PAUSE, ID_CHECK_UPDATES, ID_QUIT] {
            assert!(enabled_of(&menu, id), "{id} is disabled");
        }
        assert!(submenu_enabled(&menu));
    }

    #[test]
    fn without_a_phone_the_profile_submenu_is_disabled() {
        let state = TrayState::parse(
            r#"{"paused":false,"phone":null,
                "profiles":[{"id":"a","name":"Streaming"}],"activeProfileId":"a"}"#,
        )
        .expect("valid state");
        let menu = build_menu(&state, &labels(), None);
        assert!(matches!(&menu[1], MenuEntry::Label { text } if text == "Sin teléfono"));
        assert!(!submenu_enabled(&menu));
        assert!(enabled_of(&menu, ID_PAIR), "pairing is how a phone arrives");
    }

    #[test]
    fn a_stale_refresh_never_overwrites_a_newer_one() {
        let mut generation = RefreshGeneration::default();
        let older = generation.begin();
        let newer = generation.begin();
        assert!(generation.accept(newer));
        assert!(!generation.accept(older));
    }

    #[test]
    fn refreshes_that_finish_in_order_all_apply() {
        let mut generation = RefreshGeneration::default();
        let first = generation.begin();
        let second = generation.begin();
        assert!(generation.accept(first));
        assert!(generation.accept(second));
    }

    #[test]
    fn a_menu_change_waits_until_the_open_menu_closes() {
        let mut gate = MenuGate::default();
        assert!(gate.offer(), "a closed menu takes the change now");
        gate.opened();
        assert!(!gate.offer(), "an open menu defers the change");
        assert!(!gate.offer());
        assert!(gate.closed(), "closing applies the deferred change");
        assert!(!gate.closed(), "only once");
        gate.opened();
        assert!(!gate.closed(), "nothing was deferred");
        assert!(gate.offer());
    }

    #[test]
    fn pause_follows_the_item_the_user_clicked_not_the_cache() {
        // The click already toggled the item: its state is what the user asked for.
        assert!(pause_target(Some(true), true));
        assert!(!pause_target(Some(false), false));
        // No item to read: fall back to flipping the cached state.
        assert!(!pause_target(None, true));
        assert!(pause_target(None, false));
    }

    #[test]
    fn only_a_colour_setting_change_resyncs_the_icon() {
        assert!(is_theme_change(WM_SETTINGCHANGE, Some("ImmersiveColorSet")));
        assert!(!is_theme_change(WM_SETTINGCHANGE, Some("intl")));
        assert!(!is_theme_change(WM_SETTINGCHANGE, None));
        assert!(!is_theme_change(WM_SETTINGCHANGE + 1, Some("ImmersiveColorSet")));
    }

    #[test]
    fn the_icon_follows_the_system_theme() {
        assert_eq!(theme_from_registry(Some(1)), TrayTheme::Light);
        assert_eq!(theme_from_registry(Some(0)), TrayTheme::Dark);
        assert_eq!(theme_from_registry(None), TrayTheme::Default);
    }

    #[test]
    fn the_shipped_tray_icons_carry_a_32_pixel_png_frame() {
        for ico in [
            include_bytes!("../icons/tray-dark.ico").as_slice(),
            include_bytes!("../icons/tray-light.ico").as_slice(),
        ] {
            let png = png_frame(ico, 32).expect("a 32 px frame");
            assert_eq!(&png[..4], b"\x89PNG");
        }
        assert_eq!(png_frame(b"nope", 32), None);
    }

    fn ticked(menu: &[MenuEntry]) -> Vec<String> {
        let Some(MenuEntry::Submenu { items, .. }) = menu
            .iter()
            .find(|entry| matches!(entry, MenuEntry::Submenu { .. }))
        else {
            panic!("no profile submenu");
        };
        items
            .iter()
            .filter(|item| item.checked)
            .map(|item| item.id.clone())
            .collect()
    }

    #[test]
    fn picking_another_profile_ticks_only_that_one() {
        let picked = online().with_active_profile("a");
        assert_eq!(ticked(&build_menu(&picked, &labels(), None)), ["profile:a"]);
    }

    #[test]
    fn picking_the_active_profile_keeps_it_ticked() {
        let picked = online().with_active_profile("b");
        assert_eq!(ticked(&build_menu(&picked, &labels(), None)), ["profile:b"]);
    }

    #[test]
    fn picking_a_profile_changes_nothing_else_in_the_state() {
        let before = online();
        let picked = before.with_active_profile("a");
        assert_eq!(picked.paused, before.paused);
        assert_eq!(picked.phone_name, before.phone_name);
        assert_eq!(picked.profiles, before.profiles);
        assert_eq!(picked.host_reachable, before.host_reachable);
    }
}
