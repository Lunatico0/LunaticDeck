// Guard for rule 1 of CLAUDE.md: no text the user can see may carry the Macro Deck name. The
// resource values, page titles, manifests, bundle metadata and widget schemas say LunaticDeck.
// The one exception is the product Macro Deck 2, the program users migrate from: its name stays
// in the keys listed in MACRO_DECK_2_KEYS. Code comments and internal names are not checked.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const NEEDLE = 'Macro Deck';

// Resource keys whose value names Macro Deck 2, the external program migrated from: key -> why.
const MD2_REASON = 'names Macro Deck 2, the external program this text migrates from';
const MACRO_DECK_2_KEYS = new Map(
  [
    'Integrations.AutoHotkey.Migration.TemplatePlaceholders',
    'Integrations.WebNowPlaying.Issues.PortInUseDescription',
    'Migration.Offer.Heading',
    'Migration.Settings.Description',
    'Migration.Warning.ApplicationFocusNotMigrated',
    'Migration.Warning.Discord.RichPresenceTimingNotMigrated',
    'Migration.Warning.Discord.WebhookUrlNotMigrated',
    'Migration.Warning.IconPackMissing',
    'Migration.Warning.IntegrationAlreadyConfigured',
    'Migration.Warning.Obs.DefaultConnectionNotMigrated',
    'Migration.Warning.Obs.NamedConnectionNotMigrated',
    'Migration.Warning.SinusBot.ButtonStateSyncAutomatic',
    'Migration.Warning.SinusBot.PlaybackVolumeNotMigrated',
    'Migration.Warning.Spotify.PlaylistStartPositionIgnored',
    'Migration.Warning.Streamerbot.ArgumentsNotParsed',
    'Migration.Warning.Streamerbot.ProfileIgnored',
    'Migration.Warning.Twitch.CommercialLengthRounded',
    'Migration.Warning.VolumeStepFixed',
  ].map((key) => [key, MD2_REASON])
);

// Files checked line by line, whole file: any Macro Deck is an offender.
const PLAIN_SCOPES = [
  ':(glob)host/src/**/Widgets/Schemas/*.json',
  ':(glob)ui/bootstrapper/*.json',
  ':(glob)ui/bootstrapper/packaging/macos/Info.plist',
  ':(glob)ui/bootstrapper/packaging/macos/*.lproj/InfoPlist.strings',
  'Directory.Build.props',
  'ui/angular/projects/desktop-ui/src/index.html',
  'ui/web-client/index.html',
  'ui/web-client/public/manifest.webmanifest',
  'ui/bootstrapper/src/update-window.html',
  'ui/bootstrapper/ui-stub/index.html',
];

const RESX_SCOPES = [':(glob)host/src/**/*.resx', ':(glob)sdk/src/**/*.resx'];

// Files that cannot be cleaned for a real reason: path -> why.
const ALLOWLIST = new Map([]);

function tracked(scopes) {
  const out = execFileSync('git', ['ls-files', '-z', '--', ...scopes], {
    cwd: repoRoot,
    encoding: 'utf8',
    maxBuffer: 256 * 1024 * 1024,
  });
  return out.split('\0').filter(Boolean);
}

function read(file) {
  return readFileSync(path.join(repoRoot, file), 'utf8');
}

// Macro Deck 2 is allowed only in the listed keys; any other Macro Deck is an offender.
function offendingMentions(value, allowMacroDeck2) {
  const rest = allowMacroDeck2 ? value.replaceAll('Macro Deck 2', '') : value;
  return rest.includes(NEEDLE);
}

test('resource values do not carry the Macro Deck name', () => {
  const offenders = [];
  const seenMd2Keys = new Set();
  for (const file of tracked(RESX_SCOPES)) {
    if (ALLOWLIST.has(file)) continue;
    const text = read(file);
    for (const m of text.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)) {
      const [, key, value] = m;
      const allow = MACRO_DECK_2_KEYS.has(key);
      if (allow && value.includes('Macro Deck 2')) seenMd2Keys.add(key);
      if (offendingMentions(value, allow)) offenders.push(`${file} [${key}]`);
    }
  }
  assert.deepEqual(offenders, [], `Found the Macro Deck name in resource values:\n${offenders.join('\n')}`);
  for (const key of MACRO_DECK_2_KEYS.keys()) {
    assert.ok(seenMd2Keys.has(key), `MACRO_DECK_2_KEYS lists ${key} but no resource value needs the exception: remove it`);
  }
});

test('titles, manifests, bundle metadata and widget schemas do not carry the Macro Deck name', () => {
  const offenders = [];
  for (const file of tracked(PLAIN_SCOPES)) {
    if (ALLOWLIST.has(file)) continue;
    read(file)
      .split(/\r?\n/)
      .forEach((line, i) => {
        if (line.includes(NEEDLE)) offenders.push(`${file}:${i + 1}`);
      });
  }
  assert.deepEqual(offenders, [], `Found the Macro Deck name in:\n${offenders.join('\n')}`);
});
