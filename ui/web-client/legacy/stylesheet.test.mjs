// The stylesheet and the bundled design fonts: what the Lunatic Console foundation adds to the build.
import assert from 'node:assert/strict';
import { mkdtemp, readdir, readFile, rm } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';

import { assembleStylesheet, copyDesignFonts } from '../stylesheet.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const fontsSource = path.resolve(here, '..', '..', '..', 'lunatic', 'design', 'fonts');

test('the stylesheet carries the Lunatic tokens and the console sheet, after the runtime sheets', async () => {
  const css = await assembleStylesheet();

  assert.ok(css.includes('--ground:'), 'the Lunatic tokens are bundled');
  assert.ok(css.includes('/* lunatic-console.css */'), 'the console sheet is bundled');
  const runtimeTokens = css.indexOf('/* tokens.css */');
  const lunaticTokens = css.indexOf('/* lunatic-console.tokens.css */');
  const consoleSheet = css.indexOf('/* lunatic-console.css */');
  const clientSheet = css.indexOf('/* client */');
  assert.ok(runtimeTokens < lunaticTokens, 'the Lunatic tokens come after the runtime tokens');
  assert.ok(lunaticTokens < consoleSheet, 'the console sheet reads the Lunatic tokens');
  assert.ok(consoleSheet < clientSheet, 'the console sheet precedes the client chrome');
});

test('the console sheet holds no loose color, only var() of a Lunatic token', async () => {
  const sheet = await readFile(path.join(here, '..', 'src', 'lunatic-console.css'), 'utf8');
  const withoutComments = sheet.replace(/\/\*[\s\S]*?\*\//g, '');

  assert.ok(!/#[0-9a-fA-F]{3,8}\b/.test(withoutComments), 'no hex');
  assert.ok(!/rgba?\(/.test(withoutComments), 'no rgb()');
});

test('the design fonts are copied from their single source into the output', async () => {
  const out = await mkdtemp(path.join(os.tmpdir(), 'lunatic-fonts-'));
  try {
    const copied = await copyDesignFonts(out);

    const files = await readdir(path.join(out, 'fonts'));
    assert.ok(files.includes('fonts.css'));
    assert.ok(files.includes('LICENSE-BricolageGrotesque-OFL.txt'));
    assert.ok(files.includes('LICENSE-GeistMono-OFL.txt'));
    const fontsCss = await readFile(path.join(fontsSource, 'fonts.css'), 'utf8');
    for (const [, name] of fontsCss.matchAll(/url\(\.\/([^)]+\.woff2)\)/g)) {
      assert.ok(files.includes(name), `${name} is copied`);
    }
    assert.deepEqual(copied.slice().sort(), files.slice().sort());
  } finally {
    await rm(out, { recursive: true, force: true });
  }
});

// The bodies of every rule whose selector list contains `selector`, joined, or null.
function ruleBody(css, selector) {
  const stripped = css.replace(/\/\*[\s\S]*?\*\//g, '');
  const bodies = [];
  for (const match of stripped.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    if (match[1].split(',').some(part => part.trim() === selector)) bodies.push(match[2]);
  }
  return bodies.length === 0 ? null : bodies.join(' ');
}

async function consoleSheet() {
  return readFile(path.join(here, '..', 'src', 'lunatic-console.css'), 'utf8');
}

test('a danger key is filled with the danger colour and reads in the on-danger ink', async () => {
  const body = ruleBody(await consoleSheet(), '.deck-grid-tile[data-tone="danger"]');

  assert.ok(body, 'the danger rule exists');
  assert.match(body, /--md-tone-bg:\s*var\(--danger\)/);
  assert.match(body, /--color-text-primary:\s*var\(--on-danger\)/);
});

test('an active key takes the soft brand fill, the brand ink and the brand edge', async () => {
  const body = ruleBody(await consoleSheet(), '.deck-grid-tile[data-tone="active"]');

  assert.ok(body, 'the active rule exists');
  assert.match(body, /--md-tone-bg:\s*var\(--brand-soft\)/);
  assert.match(body, /--color-text-primary:\s*var\(--brand-ink\)/);
  const edge = ruleBody(await consoleSheet(), '.deck-grid-tile[data-tone="active"]::before');
  assert.match(edge, /box-shadow:\s*inset 0 0 0 1px var\(--brand-edge\)/);
});

test('a running key shows a still brand bar along its bottom, with no animation', async () => {
  const body = ruleBody(await consoleSheet(), '.deck-grid-tile[data-running]::before');

  assert.ok(body, 'the running rule exists');
  assert.match(body, /box-shadow:\s*inset 0 calc\(var\(--running-bar\) \* -1\) 0 var\(--brand\)/);
  assert.ok(!/animation|transition/.test(body), 'nothing animates at rest');
});

test('an unavailable key is dimmed with the disabled opacity', async () => {
  const body = ruleBody(await consoleSheet(), '.deck-grid-tile[data-unavailable]');

  assert.ok(body, 'the unavailable rule exists');
  assert.match(body, /opacity:\s*var\(--disabled-opacity\)/);
});

test('every token the console sheet leans on for sizes and fills is declared by the Lunatic tokens', async () => {
  const tokens = await readFile(path.join(fontsSource, '..', 'tokens', 'lunatic-console.tokens.css'), 'utf8');
  const sheet = await consoleSheet();

  for (const name of ['--brand-edge', '--brand-ring', '--running-bar', '--scrim', '--fill-subtle', '--edge-strong',
    '--ground-rest', '--size-control', '--pair-cell-width', '--pair-cell-height', '--pair-column-width',
    '--dialog-width', '--screen-width', '--text-mono-code', '--text-mono-key']) {
    assert.ok(new RegExp(`${name}:`).test(tokens), `${name} is declared`);
    assert.ok(sheet.includes(`var(${name}`), `${name} is used`);
  }
  assert.ok(!/calc\(var\(--space-\d\) \* \d+/.test(sheet), 'no size composed from the space scale');
  assert.ok(!/opacity:\s*0\.\d/.test(sheet), 'no loose opacity standing in for a colour');
});
