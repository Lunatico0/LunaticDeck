// The app identifier moved from io.github.lunatico0.lunaticdeck to com.codebypittana.LunaticDeck.
// Tauri derives the config folder (%APPDATA%\<id>) and the local data folder (%LOCALAPPDATA%\<id>,
// where WebView2 keeps its profile) from it, so without this the first launch after the update
// would start with empty settings. The old folders are copied once and never deleted or changed.
use std::fs;
use std::io;
use std::path::{Path, PathBuf};

use tauri::{AppHandle, Manager, Runtime};

const LEGACY_PRODUCTION_IDENTIFIER: &str = "io.github.lunatico0.lunaticdeck";
const LEGACY_DEVELOPMENT_IDENTIFIER: &str = "io.github.lunatico0.lunaticdeck.development";

// Per-run state that must be recreated by the running instance: a copied pid or secret could
// point the new shell at a host that is not its own.
const CONFIG_SKIP: &[&str] = &[
    "host-process",
    "host-runtime",
    "loopback-port",
    "loopback-secret",
];
// A cache keyed to the install location that the app rebuilds on its own.
const LOCAL_SKIP_PREFIX: &str = "install-integrity-";

pub fn legacy_identifier(build_channel: &str) -> &'static str {
    match build_channel {
        "Development" => LEGACY_DEVELOPMENT_IDENTIFIER,
        _ => LEGACY_PRODUCTION_IDENTIFIER,
    }
}

fn marker_name(legacy_identifier: &str) -> String {
    format!(".migrated-from-{legacy_identifier}")
}

#[derive(Debug, PartialEq, Eq)]
pub enum Outcome {
    NoLegacyFolder,
    AlreadyDone,
    Migrated(usize),
}

fn skipped(name: &str, skip_names: &[&str], skip_prefix: Option<&str>) -> bool {
    skip_names.contains(&name) || skip_prefix.is_some_and(|prefix| name.starts_with(prefix))
}

// Copies what the new folder does not have yet; an existing file always wins, so running after
// the new version already wrote its own settings never reverts them.
fn copy_missing(
    from: &Path,
    to: &Path,
    skip_names: &[&str],
    skip_prefix: Option<&str>,
    top_level: bool,
) -> io::Result<usize> {
    fs::create_dir_all(to)?;
    let mut copied = 0;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let name = entry.file_name();
        let name_text = name.to_string_lossy();
        if top_level && skipped(&name_text, skip_names, skip_prefix) {
            continue;
        }
        let source = entry.path();
        let target = to.join(&name);
        if entry.file_type()?.is_dir() {
            copied += copy_missing(&source, &target, skip_names, skip_prefix, false)?;
        } else if !target.exists() {
            fs::copy(&source, &target)?;
            copied += 1;
        }
    }
    Ok(copied)
}

pub fn migrate_folder(
    legacy: &Path,
    current: &Path,
    legacy_identifier: &str,
    skip_names: &[&str],
    skip_prefix: Option<&str>,
) -> io::Result<Outcome> {
    if !legacy.is_dir() {
        return Ok(Outcome::NoLegacyFolder);
    }
    let marker = current.join(marker_name(legacy_identifier));
    if marker.exists() {
        return Ok(Outcome::AlreadyDone);
    }
    let copied = copy_missing(legacy, current, skip_names, skip_prefix, true)?;
    fs::write(&marker, b"")?;
    Ok(Outcome::Migrated(copied))
}

fn sibling(current: &Path, identifier: &str) -> Option<PathBuf> {
    Some(current.parent()?.join(identifier))
}

// Best effort: a failure is logged and the app starts with fresh settings, as before.
pub fn run<R: Runtime>(app: &AppHandle<R>, build_channel: &str) {
    if crate::portable::data_dir().is_some() {
        return;
    }
    let legacy_id = legacy_identifier(build_channel);
    if let Ok(current) = app.path().app_config_dir() {
        if let Some(legacy) = sibling(&current, legacy_id) {
            report(
                "settings",
                migrate_folder(&legacy, &current, legacy_id, CONFIG_SKIP, None),
            );
        }
    }
    if let Ok(current) = app.path().app_local_data_dir() {
        if let Some(legacy) = sibling(&current, legacy_id) {
            report(
                "web view data",
                migrate_folder(&legacy, &current, legacy_id, &[], Some(LOCAL_SKIP_PREFIX)),
            );
        }
    }
}

fn report(what: &str, result: io::Result<Outcome>) {
    match result {
        Ok(Outcome::Migrated(files)) => crate::logging::info(&format!(
            "[migration] copied {files} {what} files from the previous app identifier"
        )),
        Ok(_) => {}
        Err(error) => crate::logging::info(&format!(
            "[migration] could not copy the {what} from the previous app identifier: {error}"
        )),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scratch(label: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!(
            "lunaticdeck-identifier-migration-{}-{}",
            std::process::id(),
            label
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }

    fn write(path: &Path, text: &str) {
        fs::create_dir_all(path.parent().unwrap()).unwrap();
        fs::write(path, text).unwrap();
    }

    #[test]
    fn legacy_identifiers_match_each_channel() {
        assert_eq!(
            legacy_identifier("Production"),
            "io.github.lunatico0.lunaticdeck"
        );
        assert_eq!(
            legacy_identifier("Development"),
            "io.github.lunatico0.lunaticdeck.development"
        );
    }

    #[test]
    fn missing_legacy_folder_is_not_an_error() {
        let root = scratch("none");
        let outcome = migrate_folder(&root.join("old"), &root.join("new"), "old", &[], None);
        assert_eq!(outcome.unwrap(), Outcome::NoLegacyFolder);
        assert!(!root.join("new").exists());
    }

    #[test]
    fn copies_settings_and_leaves_the_legacy_folder_untouched() {
        let root = scratch("copy");
        let (old, new) = (root.join("old"), root.join("new"));
        write(&old.join("appearance.json"), "dark");
        write(&old.join("window-geometry.json"), "geo");
        write(&old.join("EBWebView/Default/Local Storage/leveldb/1.ldb"), "db");

        let outcome = migrate_folder(&old, &new, "old", &[], None).unwrap();

        assert_eq!(outcome, Outcome::Migrated(3));
        assert_eq!(fs::read_to_string(new.join("appearance.json")).unwrap(), "dark");
        assert!(new.join("EBWebView/Default/Local Storage/leveldb/1.ldb").is_file());
        assert!(old.join("appearance.json").is_file());
        assert!(old.join("EBWebView/Default/Local Storage/leveldb/1.ldb").is_file());
    }

    #[test]
    fn skips_per_run_state_and_the_integrity_cache() {
        let root = scratch("skip");
        let (old, new) = (root.join("old"), root.join("new"));
        write(&old.join("update-mode"), "auto");
        write(&old.join("host-process"), "1234");
        write(&old.join("loopback-secret"), "s");
        write(&old.join("loopback-port"), "5");
        write(&old.join("host-runtime/dotnet.dll"), "x");
        write(&old.join("install-integrity-abc.json"), "{}");

        migrate_folder(&old, &new, "old", CONFIG_SKIP, Some(LOCAL_SKIP_PREFIX)).unwrap();

        assert!(new.join("update-mode").is_file());
        for name in CONFIG_SKIP {
            assert!(!new.join(name).exists(), "{name} must not be copied");
        }
        assert!(!new.join("install-integrity-abc.json").exists());
    }

    #[test]
    fn never_overwrites_what_the_new_folder_already_has() {
        let root = scratch("keep");
        let (old, new) = (root.join("old"), root.join("new"));
        write(&old.join("appearance.json"), "old");
        write(&new.join("appearance.json"), "new");

        migrate_folder(&old, &new, "old", &[], None).unwrap();

        assert_eq!(fs::read_to_string(new.join("appearance.json")).unwrap(), "new");
    }

    #[test]
    fn runs_only_once() {
        let root = scratch("once");
        let (old, new) = (root.join("old"), root.join("new"));
        write(&old.join("update-mode"), "auto");

        assert_eq!(
            migrate_folder(&old, &new, "old", &[], None).unwrap(),
            Outcome::Migrated(1)
        );
        fs::remove_file(new.join("update-mode")).unwrap();
        assert_eq!(
            migrate_folder(&old, &new, "old", &[], None).unwrap(),
            Outcome::AlreadyDone
        );
        assert!(!new.join("update-mode").exists());
    }
}
