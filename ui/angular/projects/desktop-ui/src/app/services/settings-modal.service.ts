import { Injectable, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, map } from 'rxjs';

export type SettingsCategory =
  | 'account'
  | 'appearance'
  | 'startup'
  | 'language'
  | 'security'
  | 'network'
  | 'devices'
  | 'license'
  | 'ai-clients'
  | 'adb'
  | 'usb'
  | 'backups'
  | 'migration'
  | 'http'
  | 'logging'
  | 'developer'
  | 'experiments'
  | 'about';

const DEFAULT_CATEGORY: SettingsCategory = 'appearance';

const SETTINGS_ROOT = '/settings';
const DEVICES_ROUTE = '/devices';
const HOME_ROUTE = '/deck';

/** The categories that live at `/settings/:category`. Devices has its own page and is not one of them. */
export const SETTINGS_CATEGORIES: readonly SettingsCategory[] = [
  'account',
  'appearance',
  'startup',
  'language',
  'security',
  'network',
  'license',
  'ai-clients',
  'adb',
  'usb',
  'backups',
  'migration',
  'http',
  'logging',
  'developer',
  'experiments',
  'about',
];

export function isSettingsCategory(value: string | null | undefined): value is SettingsCategory {
  return SETTINGS_CATEGORIES.includes(value as SettingsCategory);
}

function pathOf(url: string): string {
  return url.split(/[?#]/)[0];
}

function isSettingsPath(url: string): boolean {
  const path = pathOf(url);
  return path === SETTINGS_ROOT || path.startsWith(`${SETTINGS_ROOT}/`);
}

function categoryOf(url: string): SettingsCategory {
  const segment = pathOf(url).split('/')[2];
  return isSettingsCategory(segment) ? segment : DEFAULT_CATEGORY;
}

function detailCategoryOf(url: string): SettingsCategory | null {
  const segment = pathOf(url).split('/')[2];
  return isSettingsCategory(segment) ? segment : null;
}

/**
 * Settings used to be a modal this service opened and closed. It is now a page, so the service is a
 * thin facade over the router that keeps the same API: callers still say `open('adb')`, and the URL
 * is the only state there is.
 */
@Injectable({
  providedIn: 'root',
})
export class SettingsModalService {
  private readonly router = inject(Router);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(event => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /** True while the current page is Settings, whichever category it shows. */
  readonly isSettingsRoute = computed(() => isSettingsPath(this.url()));

  /** The category of the current Settings URL, or the default one outside Settings or on an unknown category. */
  readonly activeCategory = computed<SettingsCategory>(() => categoryOf(this.url()));

  /**
   * The category a detail page shows, or null on the overview (`/settings`) and on an unknown category.
   * `activeCategory` keeps answering the default category for those two, for callers that always need one.
   */
  readonly detailCategory = computed<SettingsCategory | null>(() => detailCategoryOf(this.url()));

  /** Without a category it opens the overview page. */
  open(category?: SettingsCategory): void {
    void this.router.navigateByUrl(category ? this.urlFor(category) : SETTINGS_ROOT);
  }

  /** Leaves Settings for the deck. It does nothing on any other page, so it cannot pull the user away. */
  close(): void {
    if (this.isSettingsRoute()) {
      void this.router.navigateByUrl(HOME_ROUTE);
    }
  }

  setCategory(category: SettingsCategory): void {
    this.open(category);
  }

  private urlFor(category: SettingsCategory): string {
    return category === 'devices' ? DEVICES_ROUTE : `${SETTINGS_ROOT}/${category}`;
  }
}
