// Copies the brand assets the desktop UI serves (bundled fonts and the app icon) from lunatic/ into
// the Angular workspace. Angular refuses an asset input outside its workspace root, so angular.json
// reads them from the copy. Runs before every ng serve and ng build through the npm scripts.
import { copyFileSync, mkdirSync, readdirSync, rmSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const WORKSPACE = path.dirname(fileURLToPath(import.meta.url));
const LUNATIC = path.resolve(WORKSPACE, '../../lunatic');
export const DEFAULT_OUT = path.join(WORKSPACE, 'projects/desktop-ui/lunatic-assets');

export function copyLunaticAssets(out = DEFAULT_OUT) {
  rmSync(out, { recursive: true, force: true });

  const fontsIn = path.join(LUNATIC, 'design/fonts');
  const fontsOut = path.join(out, 'fonts');
  mkdirSync(fontsOut, { recursive: true });
  for (const name of readdirSync(fontsIn)) {
    if (/\.(css|woff2|txt)$/.test(name)) {
      copyFileSync(path.join(fontsIn, name), path.join(fontsOut, name));
    }
  }

  const imagesOut = path.join(out, 'images');
  mkdirSync(imagesOut, { recursive: true });
  copyFileSync(path.join(LUNATIC, 'brand/web/icon.svg'), path.join(imagesOut, 'icon.svg'));
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  copyLunaticAssets();
}
