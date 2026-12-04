// Guard for rule 15 of CLAUDE.md: no code or config may call or link to the
// original Macro Deck servers or to the original GitHub repository. Markdown is
// documentation and is ignored.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const SELF = 'ci/scripts/no-macro-deck-servers.test.mjs';
const NEEDLES = ['macro-deck.app', 'Macro-Deck-App/Macro-Deck'];

const SCOPES = [
  'host/src',
  'sdk/src',
  'ui/angular/projects',
  'ui/runtime/src',
  'ui/web-client/src',
  'ui/bootstrapper/src',
  'ui/bootstrapper/tests',
  'ui/bootstrapper/installer',
  'ui/bootstrapper/packaging',
  'ui/bootstrapper/*.json',
  '.github',
  'ci/scripts',
];

const IGNORED_EXTENSIONS = new Set([
  '.md', '.png', '.ico', '.icns', '.bmp', '.jpg', '.jpeg', '.gif', '.webp',
  '.ttf', '.otf', '.woff', '.woff2', '.eot', '.exe', '.dll', '.zip', '.gz',
  '.pdf', '.mp3', '.wav', '.ogg', '.mp4', '.webm', '.wasm', '.bin',
]);

// Files that cannot be cleaned for a real reason: path -> why.
const ALLOWLIST = new Map([]);

// The upstream publish workflows stay in the fork so merges do not conflict, gated to run only in
// the original repository. That condition names the repository but never calls or links to it.
const UPSTREAM_ONLY_CONDITION = "github.repository == 'Macro-Deck-App/Macro-Deck'";

function trackedFiles() {
  const out = execFileSync('git', ['ls-files', '-z', '--', ...SCOPES], {
    cwd: repoRoot,
    encoding: 'utf8',
    maxBuffer: 256 * 1024 * 1024,
  });
  return out.split('\0').filter(Boolean);
}

test('no file calls or links to macro-deck.app servers or the original repository', () => {
  const offenders = [];
  for (const file of trackedFiles()) {
    if (file === SELF || ALLOWLIST.has(file)) continue;
    if (IGNORED_EXTENSIONS.has(path.extname(file).toLowerCase())) continue;
    let text;
    try {
      text = readFileSync(path.join(repoRoot, file), 'utf8');
    } catch {
      continue;
    }
    if (!NEEDLES.some((needle) => text.includes(needle))) continue;
    text.split(/\r?\n/).forEach((line, i) => {
      const checked = line.replaceAll(UPSTREAM_ONLY_CONDITION, '');
      const found = NEEDLES.filter((needle) => checked.includes(needle));
      if (found.length > 0) offenders.push(`${file}:${i + 1} (${found.join(', ')})`);
    });
  }
  assert.deepEqual(offenders, [], `Found a forbidden reference in:\n${offenders.join('\n')}`);
});
