import { afterEach, test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { JSDOM, VirtualConsole } from 'jsdom';

const html = readFileSync(new URL('./update-window.html', import.meta.url), 'utf8');
const script = readFileSync(new URL('./update-window.js', import.meta.url), 'utf8');
const pageCss = readFileSync(new URL('./update-window.css', import.meta.url), 'utf8');
const lunaticTokens = readFileSync(new URL('../../../lunatic/design/tokens/lunatic-console.tokens.css', import.meta.url), 'utf8');
const appTokens = readFileSync(new URL('../../runtime/styles/tokens.css', import.meta.url), 'utf8');

const NOTES = [
  "## What's Changed",
  '### Fixes',
  '* Reconnect plugins by @suchbyte in https://github.com/Lunatico0/LunaticDeck/pull/951',
  '* Fix a crash in https://github.com/other/repo/issues/12',
  '',
  '**Full Changelog**: https://github.com/Lunatico0/LunaticDeck/compare/v3.0.0...v3.1.0',
].join('\n');

const windows = [];

afterEach(() => {
  while (windows.length > 0) {
    windows.pop().close();
  }
});

function baseView(overrides = {}) {
  return {
    lang: 'de',
    title: 'Update available',
    heading: 'Macro Deck 3.1.0',
    currentVersion: 'You currently have 3.0.0',
    changelogHeading: "What's new",
    notes: NOTES,
    noChangelog: 'No release notes were published for this version.',
    status: null,
    progressVisible: false,
    progressPercent: null,
    detail: null,
    actions: [
      { id: 'later', label: 'Later', primary: false },
      { id: 'install', label: 'Download & install', primary: true },
    ],
    ...overrides,
  };
}

async function load(view) {
  const dom = new JSDOM(html, {
    url: 'macrodeck-update://localhost/',
    runScripts: 'outside-only',
    virtualConsole: new VirtualConsole(),
  });
  const { window } = dom;
  windows.push(window);
  const posts = [];
  const state = { view };
  window.fetch = async (url, options = {}) => {
    if (options.method === 'POST') {
      posts.push(url);
      return { ok: true, status: 204 };
    }
    return { ok: true, status: 200, json: async () => state.view };
  };
  window.eval(script);
  await settle(window);
  return { window, document: window.document, posts, state };
}

function settle(window) {
  return new Promise(resolve => window.setTimeout(resolve, 20));
}

test('shows the version, the changelog and the offered actions', async () => {
  const { document } = await load(baseView());

  assert.equal(document.title, 'Update available');
  assert.equal(document.getElementById('heading').textContent, 'Macro Deck 3.1.0');
  const changelog = document.getElementById('changelog');
  assert.equal(changelog.querySelector('h3').textContent, 'Fixes');
  assert.ok(!changelog.textContent.includes("What's Changed"), 'the redundant top heading is dropped');
  assert.equal(changelog.querySelectorAll('li').length, 2);
  const buttons = [...document.querySelectorAll('#actions button')].map(button => button.textContent);
  assert.deepEqual(buttons, ['Later', 'Download & install']);
});

test('shortens GitHub references and links mentions', async () => {
  const { document } = await load(baseView());
  const links = [...document.querySelectorAll('#changelog a')].map(a => [a.textContent, a.href]);

  assert.deepEqual(links, [
    ['@suchbyte', 'https://github.com/suchbyte'],
    ['#951', 'https://github.com/Lunatico0/LunaticDeck/pull/951'],
    ['other/repo#12', 'https://github.com/other/repo/issues/12'],
    ['v3.0.0...v3.1.0', 'https://github.com/Lunatico0/LunaticDeck/compare/v3.0.0...v3.1.0'],
  ]);
});

test('release notes are shown as text, never as markup', async () => {
  const notes = '* <img src=x onerror="window.pwned = 1"> [click](javascript:alert(1))';
  const { window, document } = await load(baseView({ notes }));

  assert.equal(document.querySelector('#changelog img'), null);
  assert.equal(document.querySelector('#changelog a'), null, 'only https links become links');
  assert.ok(document.getElementById('changelog').textContent.includes('<img src=x'));
  assert.equal(window.pwned, undefined);
});

test('a version without release notes says so', async () => {
  const { document } = await load(baseView({ notes: null }));

  assert.equal(
    document.getElementById('changelog').textContent,
    'No release notes were published for this version.',
  );
});

test('notes that could not be loaded leave a link to the release instead', async () => {
  const url = 'https://github.com/Lunatico0/LunaticDeck/releases/tag/v3.1.0';
  const { document } = await load(baseView({
    notes: null,
    notesUrl: url,
    notesLink: 'Read the release notes on GitHub',
  }));

  const anchor = document.querySelector('#changelog a');
  assert.equal(anchor.href, url);
  assert.equal(anchor.textContent, 'Read the release notes on GitHub');
  assert.ok(!document.getElementById('changelog').textContent.includes('No release notes were published'));
});

test('the generated comment at the top of GitHub release notes is not shown', async () => {
  const { document } = await load(baseView({
    notes: '<!-- Release notes generated using configuration in .github/release.yml at abc -->\r\n\r\n## Fixes\r\n* One',
  }));

  const text = document.getElementById('changelog').textContent;
  assert.ok(!text.includes('Release notes generated'));
  assert.ok(text.includes('One'));
});

test('a button runs its action', async () => {
  const { window, document, posts } = await load(baseView());

  document.querySelector('[data-action="install"]').click();
  await settle(window);

  assert.deepEqual(posts, ['actions/install']);
});

test('a running download shows its progress and an error is marked as one', async () => {
  const { window, document, state } = await load(baseView({
    progressVisible: true,
    progressPercent: 42,
    status: { kind: 'info', text: 'Downloading… 42%' },
    actions: [{ id: 'cancel', label: 'Cancel download', primary: false }],
  }));

  assert.equal(document.getElementById('progress').hidden, false);
  assert.equal(document.getElementById('bar').value, 42);
  assert.equal(document.getElementById('status').textContent, 'Downloading… 42%');

  state.view = baseView({ status: { kind: 'error', text: 'Could not download the update' } });
  await new Promise(resolve => window.setTimeout(resolve, 1200));

  const status = document.getElementById('status');
  assert.equal(document.getElementById('progress').hidden, true);
  assert.ok(status.classList.contains('update__status--error'));
});

test('the backup before an install shows its progress and the time left', async () => {
  const { document } = await load(baseView({
    progressVisible: true,
    progressPercent: 37,
    status: { kind: 'info', text: 'Creating a backup before the update… 37%' },
    detail: 'about 2 min left',
    actions: [],
  }));

  assert.equal(document.getElementById('progress').hidden, false);
  assert.equal(document.getElementById('bar').value, 37);
  assert.equal(document.getElementById('detail').hidden, false);
  assert.equal(document.getElementById('detail').textContent, 'about 2 min left');
});

test('the time left is hidden while none is known', async () => {
  const { document } = await load(baseView());

  assert.equal(document.getElementById('detail').hidden, true);
});

test('no action has focus, so a stray keystroke cannot install', async () => {
  const { document } = await load(baseView());

  assert.equal(document.activeElement?.tagName, 'BODY');
});

test('the page is marked with the language of its texts', async () => {
  const { document } = await load(baseView());

  assert.equal(document.documentElement.lang, 'de');
});

test('download progress is not announced on every percent', async () => {
  const { document } = await load(baseView({
    progressVisible: true,
    progressPercent: 10,
    status: { kind: 'info', text: 'Downloading… 10%' },
    actions: [{ id: 'cancel', label: 'Cancel download', primary: false }],
  }));

  assert.equal(document.getElementById('status').getAttribute('aria-live'), 'off');
  assert.equal(document.getElementById('bar').getAttribute('aria-valuetext'), 'Downloading… 10%');
});

test('the page takes the theme and accent chosen in Macro Deck', async () => {
  const { document } = await load(baseView({ theme: 'light', accent: '#ff5722' }));
  const root = document.documentElement;

  assert.ok(root.classList.contains('light'));
  assert.equal(root.style.getPropertyValue('--color-accent'), '#ff5722');
});

test('an accent that is not a plain colour is ignored', async () => {
  const { document } = await load(baseView({ accent: 'red;background:url(x)' }));

  assert.equal(document.documentElement.style.getPropertyValue('--color-accent'), '');
});

function tokenValue(name) {
  const found = lunaticTokens.match(new RegExp(`${name}:\\s*([^;]+);`));
  assert.ok(found, `${name} is not a Lunatic token`);
  return found[1].trim();
}

function block(css, selector) {
  const start = css.indexOf(`${selector} {`);
  assert.ok(start >= 0, `no ${selector} block`);
  return css.slice(start, css.indexOf('}', start));
}

function colours(css, selector) {
  return Object.fromEntries([...block(css, selector).matchAll(/(--color-[\w-]+):\s*(#[0-9a-f]{3,8})/gi)]
    .map(([, name, value]) => [name, value.toLowerCase()]));
}

// The light blocks name Lunatic tokens; this reads each --color-* through them to a hex value.
function lightColours(selector) {
  return Object.fromEntries([...block(pageCss, selector).matchAll(/(--color-[\w-]+):\s*var\((--[\w-]+-light)\)/g)]
    .map(([, name, token]) => [name, tokenValue(token).toLowerCase()]));
}

const lightSelectors = [':root.light', ':root:not(.dark)'];

test('the light window uses the same colours as the Macro Deck app', () => {
  for (const [page, app] of [[':root.light', '.light'], [':root:not(.dark)', '.light']]) {
    const own = lightColours(page);
    const tokens = colours(appTokens, app);
    assert.ok(Object.keys(own).length >= 6, `${page} resolves its light colours from tokens`);
    for (const [name, value] of Object.entries(own)) {
      if (name in tokens) {
        assert.equal(value, tokens[name], `${page} ${name}`);
      }
    }
  }
});

test('the light blocks take every colour from the Lunatic tokens', () => {
  for (const selector of lightSelectors) {
    const light = block(pageCss, selector);
    assert.doesNotMatch(light, /#[0-9a-f]{3,8}|rgba?\(/i, `${selector} has a loose colour`);
    const used = [...light.matchAll(/var\((--[\w-]+)\)/g)].map(([, name]) => name);
    assert.ok(used.length >= 8, `${selector} uses tokens`);
    for (const name of used) {
      assert.match(lunaticTokens, new RegExp(`${name}:`), `${name} is not a Lunatic token`);
    }
  }
});

function luminance(hex) {
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrast(a, b) {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

test('the progress bar fill reaches 3:1 against its track in the light theme', () => {
  const fill = block(pageCss, '.update__bar::-webkit-progress-value');
  assert.match(fill, /var\(--color-accent-ink,/, 'the fill reads the accent ink, which the light theme darkens');
  const ink = lightColours(':root.light')['--color-accent-ink'] ?? tokenValue('--brand-ink-light');
  const track = lightColours(':root.light')['--color-bg-tertiary'];
  assert.ok(contrast(ink, track) >= 3, `fill ${ink} on ${track}: ${contrast(ink, track).toFixed(2)}:1`);
});

test('the dark window takes every colour from the Lunatic tokens', () => {
  const start = pageCss.indexOf(':root {');
  const dark = pageCss.slice(start, pageCss.indexOf('}', start));
  assert.doesNotMatch(dark, /#[0-9a-f]{3,8}|rgba?\(/i, 'a loose colour in the dark block');
  const used = [...dark.matchAll(/var\((--[\w-]+)\)/g)].map(([, name]) => name);
  assert.ok(used.length >= 8);
  for (const name of used) {
    assert.match(lunaticTokens, new RegExp(`${name}:`), `${name} is not a Lunatic token`);
  }
  assert.doesNotMatch(pageCss.replace(dark, ''), /#03201c/i);
});

test('the window shows the phone reconnect note under the changelog', async () => {
  const note = 'The phone reconnects on its own when LunaticDeck opens again.';
  const { document } = await load(baseView({ phoneNote: note }));

  const element = document.getElementById('phone-note');
  assert.ok(element, 'the page has a phone note element');
  assert.equal(element.textContent, note);
  assert.equal(element.hidden, false);
});

test('the phone note stays hidden when the view carries none', async () => {
  const { document } = await load(baseView());

  assert.equal(document.getElementById('phone-note').hidden, true);
});
