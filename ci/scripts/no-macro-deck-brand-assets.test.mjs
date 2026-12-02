// Guard for rule 1 and 3 of CLAUDE.md: the Macro Deck logo and branding assets are licensed
// exclusively to the original project, so a fork must not ship them. The brand comes from
// lunatic/brand/. This test fails if the exclusive-license attribution comes back or if any of the
// files that carried the original logo is still in the repository.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');

const REMOVED_FILES = [
  'ci/scripts/generate-brand-assets.sh',
  'ui/bootstrapper/installer/header.svg',
  'ui/bootstrapper/installer/sidebar.svg',
  'ui/bootstrapper/installer/header.bmp',
  'ui/bootstrapper/installer/sidebar.bmp',
  'ui/bootstrapper/packaging/macos/Assets.car',
  'ui/bootstrapper/packaging/macos/Macro Deck.icon',
];

test('third-party/attributions.yml does not carry the Macro Deck branding license', () => {
  const attributions = readFileSync(path.join(repoRoot, 'third-party/attributions.yml'), 'utf8');
  assert.ok(
    !attributions.includes('LicenseRef-MacroDeck-Branding'),
    'the exclusive Macro Deck branding license must not be attributed: the assets are not shipped'
  );
});

for (const file of REMOVED_FILES) {
  test(`${file} is not in the repository`, () => {
    assert.ok(!existsSync(path.join(repoRoot, file)), `${file} still carries the Macro Deck logo`);
  });
}
