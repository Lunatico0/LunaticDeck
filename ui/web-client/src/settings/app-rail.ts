import { ClientAppStrings } from '@macro-deck/runtime';
import { gearIcon } from './client-settings';

export interface AppRailOptions {
  // The shell root: the rail lives in it, and it is told to make room while the rail shows.
  root: HTMLElement;
  translate(qualifiedKey: string): string;
  openSettings(): void;
}

export interface AppRailHandle {
  readonly element: HTMLElement;
  setShown(shown: boolean): void;
  isShown(): boolean;
  repaint(): void;
}

export const RAIL_ROOT_CLASS = 'wc-root-railed';

// A permanent column on the left edge for the app's own buttons (today only the settings gear),
// kept apart from the configurable deck so nothing is drawn over a tile.
export function createAppRail(options: AppRailOptions): AppRailHandle {
  const rail = document.createElement('aside');
  rail.className = 'wc-app-rail';
  rail.setAttribute('hidden', '');

  const gear = document.createElement('button');
  gear.type = 'button';
  gear.className = 'wc-app-rail-button';
  gear.appendChild(gearIcon());
  gear.addEventListener('click', () => options.openSettings());
  rail.appendChild(gear);

  const paint = (): void => {
    rail.setAttribute('aria-label', options.translate(ClientAppStrings.WebClient.Settings.Sidebar));
    gear.setAttribute('aria-label', options.translate(ClientAppStrings.WebClient.Settings.OpenSettings));
  };
  paint();

  options.root.appendChild(rail);

  return {
    element: rail,
    setShown: shown => {
      if (shown) rail.removeAttribute('hidden');
      else rail.setAttribute('hidden', '');
      if (shown) options.root.classList.add(RAIL_ROOT_CLASS);
      else options.root.classList.remove(RAIL_ROOT_CLASS);
    },
    isShown: () => !rail.hasAttribute('hidden'),
    repaint: paint,
  };
}
