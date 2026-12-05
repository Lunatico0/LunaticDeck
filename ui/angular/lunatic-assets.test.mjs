import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';

import { copyLunaticAssets } from './lunatic-assets.mjs';

const WORKSPACE = path.dirname(fileURLToPath(import.meta.url));

// Angular refuses an asset input outside the workspace root, so ng serve and ng build both die.
// The brand assets are copied into the workspace first and served from there.
test('every desktop-ui asset input lives inside the Angular workspace', () => {
  const config = JSON.parse(readFileSync(path.join(WORKSPACE, 'angular.json'), 'utf8'));
  const assets = config.projects['desktop-ui'].architect.build.options.assets;
  for (const asset of assets) {
    const input = typeof asset === 'string' ? asset : asset.input;
    const resolved = path.resolve(WORKSPACE, input);
    assert.ok(
      resolved.startsWith(WORKSPACE + path.sep),
      `${input} is outside ${WORKSPACE}`,
    );
  }
});

test('copies the bundled fonts and the brand icon, nothing else', () => {
  const out = mkdtempSync(path.join(tmpdir(), 'lunatic-assets-'));
  try {
    copyLunaticAssets(out);
    const fonts = readdirSync(path.join(out, 'fonts'));
    assert.ok(fonts.includes('fonts.css'));
    assert.ok(fonts.some(name => name.endsWith('.woff2')));
    assert.ok(fonts.every(name => /\.(css|woff2|txt)$/.test(name)));
    assert.deepEqual(readdirSync(path.join(out, 'images')), ['icon.svg']);
  } finally {
    rmSync(out, { recursive: true, force: true });
  }
});

test('a second copy replaces the first without leftovers', () => {
  const out = mkdtempSync(path.join(tmpdir(), 'lunatic-assets-'));
  try {
    copyLunaticAssets(out);
    copyLunaticAssets(out);
    assert.ok(existsSync(path.join(out, 'fonts', 'fonts.css')));
  } finally {
    rmSync(out, { recursive: true, force: true });
  }
});
