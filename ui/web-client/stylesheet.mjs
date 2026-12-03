// The client's stylesheet, assembled from the runtime package's sheets plus the client's own.
//
// The order is written out rather than globbed: `tokens` has to precede everything that reads a
// token, and a glob would order them alphabetically. Shared with the tests so the compatibility
// checks run against the sheet the build actually ships rather than a copy of the list.
import { copyFile, mkdir, readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const runtimeStyles = path.resolve(here, '..', 'runtime', 'styles');

const RUNTIME_SHEETS = [
  'tokens.css', 'reset.css', 'animations.css', 'icons.css',
  'widget-metrics.css', 'renderer.css', 'widget-border.css', 'grid.css',
];

// The design system lives once, under lunatic/design, and is bundled from there rather than copied
// into this package: the tokens are the source of truth for every color, font, radius and space.
const designDirectory = path.resolve(here, '..', '..', 'lunatic', 'design');
const fontsDirectory = path.join(designDirectory, 'fonts');

// After the runtime sheets, which declare the variables these remap; before the client's own chrome,
// which reads the remapped values. The Lunatic tokens share a few names with the runtime tokens
// (--space-N, --font-mono), and coming later is how the Lunatic value wins.
const LUNATIC_SHEETS = [
  ['lunatic-console.tokens.css', path.join(designDirectory, 'tokens', 'lunatic-console.tokens.css')],
  ['lunatic-console.css', path.join(here, 'src', 'lunatic-console.css')],
];

const CLIENT_SHEETS = [
  ['client', path.join(here, 'src', 'styles.css')],
  ['setup', path.join(here, 'src', 'setup', 'setup.css')],
  ['settings', path.join(here, 'src', 'settings', 'settings.css')],
];

/** The client's chrome is meant to override the shared defaults, so it is concatenated last. */
export async function assembleStylesheet() {
  const parts = [];
  for (const sheet of RUNTIME_SHEETS) {
    parts.push(`/* ${sheet} */`, await readFile(path.join(runtimeStyles, sheet), 'utf8'));
  }
  for (const [label, file] of [...LUNATIC_SHEETS, ...CLIENT_SHEETS]) {
    parts.push(`/* ${label} */`, await readFile(file, 'utf8'));
  }
  return parts.join('\n');
}

/**
 * Copies the bundled design fonts into `<out>/fonts/`: `fonts.css`, the licenses, and the woff2 files
 * `fonts.css` actually points at (an unreferenced face would only be precached and never drawn).
 * Resolves with the names copied. The phone may have no internet, so the faces ship with the client.
 */
export async function copyDesignFonts(out) {
  const fontsCss = await readFile(path.join(fontsDirectory, 'fonts.css'), 'utf8');
  const faces = new Set(Array.from(fontsCss.matchAll(/url\(\.\/([^)]+\.woff2)\)/g)).map(match => match[1]));
  const names = ['fonts.css', 'LICENSE-BricolageGrotesque-OFL.txt', 'LICENSE-GeistMono-OFL.txt', ...faces];

  await mkdir(path.join(out, 'fonts'), { recursive: true });
  for (const name of names) {
    await copyFile(path.join(fontsDirectory, name), path.join(out, 'fonts', name));
  }
  return names;
}
